using TransportManager.Api.Domain;
using TransportManager.Api.LocalCommands.Models;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.LocalCommands;

public sealed class RecoverAdminCommand(
    IProcessElevation processElevation,
    IProcessIdentity processIdentity,
    ILocalDatabase localDatabase,
    IAdministratorRecoveryService recoveryService,
    ILocalConsole console,
    ILogger<RecoverAdminCommand> logger)
{
    private const string NotRecovered = "Oporavak nije izvršen.";

    public async Task<int> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var actorName = processIdentity.GetAccountName();

        // Nothing is read from the console and the database is not touched before this check.
        if (!processElevation.IsElevated())
        {
            return Refuse(
                actorName,
                "NotElevated",
                "Komanda --recover-admin mora biti pokrenuta sa administratorskim pravima "
                + "(Windows: \"Pokreni kao administrator\"; Linux/macOS: root). " + NotRecovered);
        }

        var databaseFile = localDatabase.Locate();
        if (databaseFile.Status == LocalDatabaseFileStatus.Unsupported)
        {
            return Refuse(
                actorName,
                "UnsupportedDataSource",
                "Izvor podataka u konekcionom stringu nije putanja do SQLite datoteke. " + NotRecovered);
        }

        if (databaseFile.Status == LocalDatabaseFileStatus.Missing)
        {
            logger.LogWarning(
                "Administrator recovery refused for operating-system account {OperatingSystemAccount} with reason {Reason} for database {DatabasePath}",
                actorName,
                "DatabaseNotFound",
                databaseFile.FullPath);
            console.WriteErrorLine(
                $"Baza podataka nije pronađena: {databaseFile.FullPath}. {NotRecovered} Nijedna datoteka nije kreirana.");
            return 2;
        }

        console.WriteLine($"Baza podataka: {databaseFile.FullPath}");

        if (!await ApplyPendingMigrationsAsync(actorName, cancellationToken)
            || !await ApplyProductionSeedAsync(actorName, cancellationToken))
        {
            return 1;
        }

        var candidates = await recoveryService.GetCandidatesAsync(cancellationToken);
        if (!candidates.AnyAdministratorExists)
        {
            return Refuse(
                actorName,
                "NoAdministrators",
                "Ne postoji nijedan administrator, pa oporavak nije moguć. Prvog administratora "
                + "kreirajte komandom --bootstrap-admin, sa korisničkim imenom koje još ne postoji.");
        }

        if (candidates.Eligible.Count == 0)
        {
            return Refuse(
                actorName,
                "NoEligibleAdministrators",
                "Nijedan administrator ne može biti oporavljen: oporavak je moguć samo za nalog "
                + "čija je jedina uloga Administrator. " + NotRecovered);
        }

        console.WriteLine("Administratori koji mogu biti oporavljeni:");
        foreach (var candidate in candidates.Eligible)
        {
            console.WriteLine($"  {candidate.Username} ({DescribeStatus(candidate)})");
        }

        console.Write("Korisničko ime administratora: ");
        var username = (console.ReadLine() ?? string.Empty).Trim();

        if (!await recoveryService.IsEligibleAsync(username, cancellationToken))
        {
            return Refuse(
                actorName,
                "NotEligible",
                "Izabrani nalog nije administrator koji može biti oporavljen. " + NotRecovered);
        }

        console.Write("Nova privremena lozinka: ");
        var password = console.ReadSecret();

        console.Write("Potvrdite novu privremenu lozinku: ");
        var confirmation = console.ReadSecret();

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            return Refuse(
                actorName,
                "PasswordConfirmationMismatch",
                "Lozinka i potvrda lozinke se ne podudaraju. " + NotRecovered);
        }

        var outcome = await recoveryService.RecoverAsync(
            new AdministratorRecoveryRequest(username, password, actorName),
            cancellationToken);

        if (outcome.Result == AdministratorRecoveryResult.Succeeded)
        {
            console.WriteLine(
                $"Administrator {username} je oporavljen. Sve postojeće sesije tog naloga su prekinute, "
                + "a privremena lozinka mora biti promenjena pri sledećem prijavljivanju.");

            // Recovery ignores the active-account limit, so it may leave more accounts active.
            if (ActiveAccountLimit.IsExceeded(outcome.ActiveAccountCount))
            {
                console.WriteLine(
                    $"Upozorenje: aktivno je {outcome.ActiveAccountCount} naloga, a dozvoljeno je najviše "
                    + $"{ActiveAccountLimit.Maximum}. Broj aktivnih naloga može se smanjiti samo deaktivacijom "
                    + "naloga u aplikaciji.");
            }

            return 0;
        }

        // The service has already logged the refusal reason.
        console.WriteErrorLine(outcome.Result switch
        {
            AdministratorRecoveryResult.NotEligible =>
                "Izabrani nalog nije administrator koji može biti oporavljen. " + NotRecovered,
            AdministratorRecoveryResult.PasswordPolicyRejected =>
                "Privremena lozinka mora imati najmanje 8 znakova, veliko slovo, malo slovo, cifru i poseban znak. "
                + NotRecovered,
            _ => "Oporavak nije izvršen zbog greške pri čuvanju podataka."
        });
        return 2;
    }

    private async Task<bool> ApplyPendingMigrationsAsync(
        string actorName,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> appliedMigrations;
        try
        {
            appliedMigrations = await localDatabase.ApplyPendingMigrationsAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                exception,
                "Administrator recovery refused for operating-system account {OperatingSystemAccount} with reason {Reason}",
                actorName,
                "MigrationFailed");
            console.WriteErrorLine("Ažuriranje šeme baze podataka nije uspelo. " + NotRecovered);
            return false;
        }

        if (appliedMigrations.Count > 0)
        {
            logger.LogInformation(
                "Applied pending database migrations {Migrations} before administrator recovery",
                appliedMigrations);
        }

        return true;
    }

    private async Task<bool> ApplyProductionSeedAsync(
        string actorName,
        CancellationToken cancellationToken)
    {
        try
        {
            await localDatabase.ApplyProductionSeedAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                exception,
                "Administrator recovery refused for operating-system account {OperatingSystemAccount} with reason {Reason}",
                actorName,
                "SeedFailed");
            console.WriteErrorLine("Upis osnovnih podataka u bazu podataka nije uspeo. " + NotRecovered);
            return false;
        }
    }

    private int Refuse(string actorName, string reason, string message)
    {
        logger.LogWarning(
            "Administrator recovery refused for operating-system account {OperatingSystemAccount} with reason {Reason}",
            actorName,
            reason);
        console.WriteErrorLine(message);
        return 2;
    }

    private static string DescribeStatus(RecoverableAdministrator candidate) =>
        (candidate.IsActive ? "aktivan" : "neaktivan")
        + (candidate.IsLockedOut ? ", zaključan" : string.Empty);
}
