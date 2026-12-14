using Microsoft.AspNetCore.Identity;
using TransportManager.Api.Domain;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Infrastructure;

/// <summary>
/// The idempotent production seed. It runs after the migrate-with-backup step on a normal
/// start, in <c>--bootstrap-admin</c>, and in <c>--recover-admin</c>. It creates each required
/// role that is missing, looked up by name, and each vehicle status that is missing, looked up by
/// code; it never changes or removes an existing role or status.
/// It logs no failure itself: the caller logs the exception once with its consequence.
/// </summary>
public sealed class ProductionSeed(
    IUnitOfWork unitOfWork,
    RoleManager<IdentityRole> roleManager,
    IVehicleStatusRepository vehicleStatusRepository,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    ILogger<ProductionSeed> logger)
{
    private static readonly string[] RequiredRoles =
        [UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var (createdRoles, createdStatuses) = await sqliteBusyRetryPolicy.ExecuteWhenFailureGuaranteesNoCommitAsync(
            "ProductionSeedTransaction",
            SeedOnceAsync,
            unitOfWork.DiscardFailedAttempt,
            cancellationToken);

        // No SQLite operation follows the successful commit inside the retried attempt.
        if (createdRoles.Count > 0)
        {
            logger.LogInformation("Production seed created roles {Roles}", createdRoles);
        }

        if (createdStatuses.Count > 0)
        {
            logger.LogInformation("Production seed created vehicle statuses {VehicleStatuses}", createdStatuses);
        }
    }

    private async Task<(IReadOnlyList<string> Roles, IReadOnlyList<string> VehicleStatuses)> SeedOnceAsync(CancellationToken cancellationToken)
    {
        await unitOfWork.BeginTransactionAsync(cancellationToken);

        try
        {
            var createdRoles = new List<string>();
            foreach (var roleName in RequiredRoles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (await roleManager.FindByNameAsync(roleName) is not null)
                {
                    continue;
                }

                var result = await roleManager.CreateAsync(new IdentityRole(roleName));
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Production seed could not create role {roleName}; Identity error codes: "
                        + string.Join(", ", result.Errors.Select(error => error.Code)) + ".");
                }

                createdRoles.Add(roleName);
            }

            var existingStatuses = await vehicleStatusRepository.ListCodesAsync(cancellationToken);
            var createdStatuses = VehicleStatusCodes.All
                .Where(code => !existingStatuses.Contains(code, StringComparer.Ordinal))
                .ToList();
            foreach (var code in createdStatuses)
            {
                vehicleStatusRepository.Add(new VehicleStatus { Code = code });
            }

            if (createdStatuses.Count > 0)
            {
                await unitOfWork.SaveAsync(cancellationToken);
            }

            await unitOfWork.CommitAsync(cancellationToken);
            return (createdRoles, createdStatuses);
        }
        catch
        {
            unitOfWork.DiscardFailedAttempt();
            throw;
        }
    }
}
