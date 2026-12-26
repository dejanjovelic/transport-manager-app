using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using AutoMapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Clients;
using TransportManager.Api.Services.Exceptions;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services;

public sealed class ClientService(
    IClientRepository clientRepository,
    IAuditEntryRepository auditEntryRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper,
    TimeProvider timeProvider,
    ILogger<ClientService> logger)
    : IClientService
{
    // SQLite compares case-insensitively only for ASCII, so ordering happens in memory with
    // the Serbian alphabet (dž, lj and nj are letters of their own).
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<ClientListDto> GetClientsAsync(int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var clients = await ExecuteWithBusyRetryAsync("ClientListRead", clientRepository.ListAllAsync, cancellationToken);
        var matching = clients
            .Where(client => client.IsActive)
            .OrderBy(client => client.Name, SerbianComparer)
            .ThenBy(client => client.Id)
            .ToList();

        var (pageClients, totalPages) = ListPaging.TakePage(matching, page);
        var items = mapper.Map<List<ClientDto>>(pageClients);
        return new ClientListDto(items, page, ListPaging.PageSize, matching.Count, totalPages);
    }

    public async Task<ClientDto> GetClientAsync(int id, CancellationToken cancellationToken = default)
    {
        var client = await ExecuteWithBusyRetryAsync(
            "ClientRead",
            retryCancellationToken => clientRepository.FindAsync(id, retryCancellationToken),
            cancellationToken);

        return client is null
            ? throw new NotFoundException("CLIENT_NOT_FOUND", "Klijent nije pronađen.")
            : mapper.Map<ClientDto>(client);
    }

    public async Task<ClientDto> CreateClientAsync(
        ClaimsPrincipal actor,
        CreateClientRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);

        var (actorUserId, actorName) = ReadActor(actor);

        // The request attributes have already validated the format; the values are normalized
        // here so that what is stored never depends on how the client formatted them.
        var name = UnicodeText.Compose(UserFieldNormalization.NormalizeWhitespace(request.Name)
            ?? throw new ArgumentException("The name was not validated before the service ran.", nameof(request)));
        var taxNumber = UserFieldNormalization.TrimToNull(request.TaxNumber)
            ?? throw new ArgumentException("The tax number was not validated before the service ran.", nameof(request));
        var city = UnicodeText.Compose(UserFieldNormalization.NormalizeWhitespace(request.City)
            ?? throw new ArgumentException("The city was not validated before the service ran.", nameof(request)));

        var created = await ExecuteWithBusyRetryAsync(
            "ClientCreateTransaction",
            // A new entity for every attempt: a failed one may have given it an identifier.
            retryCancellationToken => CreateOnceAsync(
                actorUserId,
                actorName,
                new Client { Name = name, TaxNumber = taxNumber, City = city, IsActive = true, Version = 1 },
                retryCancellationToken),
            cancellationToken);

        logger.LogInformation("Client {ClientId} created by user {ActorUserId}", created.Id, actorUserId);
        return created;
    }

    private async Task<ClientDto> CreateOnceAsync(
        string actorUserId,
        string actorName,
        Client client,
        CancellationToken cancellationToken)
    {
        // Checked before the transaction, like the plate on vehicle creation. Two creates that pass
        // this check at the same moment are stopped by the unique indexes.
        await ThrowIfTakenAsync(client, cancellationToken);

        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            // The client is saved first, so that the audit entry can name its new identifier;
            // both saves commit together or not at all.
            clientRepository.Add(client);
            await unitOfWork.SaveAsync(cancellationToken);

            auditEntryRepository.Add(new AuditEntry
            {
                OccurredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                ActorType = AuditActorTypes.SignedInUser,
                ActorUserId = actorUserId,
                ActorName = actorName,
                Operation = AuditOperations.ClientCreated,
                EntityType = AuditEntityTypes.Client,
                EntityId = client.Id.ToString(CultureInfo.InvariantCulture),
                EntityKey = client.Name,
                Changes = JsonSerializer.Serialize(new
                {
                    Name = Created(client.Name),
                    TaxNumber = Created(client.TaxNumber),
                    City = Created(client.City),
                    IsActive = Created(client.IsActive)
                })
            });
            await unitOfWork.SaveAsync(cancellationToken);

            // Built before commit: no database operation follows a successful commit.
            var created = mapper.Map<ClientDto>(client);
            await unitOfWork.CommitAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException exception) when (IsComparisonKeyUniqueViolation(exception))
        {
            // Another create committed the same name or tax number between the check above and this
            // insert; nothing of this attempt was committed. SQLite reports only one of the two
            // indexes, so both are read again, to keep the agreed check order.
            unitOfWork.DiscardFailedAttempt();
            await ThrowIfTakenAsync(client, cancellationToken);
            throw new InvalidOperationException(
                "A unique index rejected the insert, but no client holds the name or the tax number.", exception);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }

    /// <summary>
    /// The tax number comes first: when both are taken, also by two different clients, only its
    /// error is returned (docs/DESIGN.md, "Client and city pages"). The messages show the existing
    /// client's data as it was stored.
    /// </summary>
    private async Task ThrowIfTakenAsync(Client client, CancellationToken cancellationToken)
    {
        var taxNumberHolder = await clientRepository.FindByTaxNumberKeyAsync(client.TaxNumberKey, cancellationToken);
        if (taxNumberHolder is not null)
        {
            throw new BadRequestException(
                "CLIENT_TAX_NUMBER_TAKEN",
                $"Klijent sa PIB-om {taxNumberHolder.TaxNumber} već postoji: {taxNumberHolder.Name}.");
        }

        var nameHolder = await clientRepository.FindByNameKeyAsync(client.NameKey, cancellationToken);
        if (nameHolder is not null)
        {
            throw new BadRequestException("CLIENT_NAME_TAKEN", $"Klijent {nameHolder.Name} već postoji.");
        }
    }

    private static bool IsComparisonKeyUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 } sqliteException
        && (sqliteException.Message.Contains("Clients.TaxNumberKey", StringComparison.Ordinal)
            || sqliteException.Message.Contains("Clients.NameKey", StringComparison.Ordinal));

    /// <summary>
    /// The acting user's identifier and username. The authorization policy has already checked the
    /// role on claims that the security stamp validator rebuilt for this request.
    /// </summary>
    private static (string UserId, string Name) ReadActor(ClaimsPrincipal actor)
    {
        var actorUserId = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorName = actor.Identity?.Name;
        return actorUserId is null || actorName is null
            ? throw new UnauthorizedException()
            : (actorUserId, actorName);
    }

    private static object Created<T>(T value) => new { Old = (object?)null, New = value };

    private async Task<T> ExecuteWithBusyRetryAsync<T>(
        string operationName,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
                operationName,
                operation,
                unitOfWork.DiscardFailedAttempt,
                cancellationToken);
        }
        catch (Exception exception) when (SqliteBusyRetryPolicy.IsBusy(exception))
        {
            throw new ServiceUnavailableException(
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }
    }
}
