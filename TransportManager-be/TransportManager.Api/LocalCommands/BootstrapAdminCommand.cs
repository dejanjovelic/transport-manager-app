using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.LocalCommands;

public sealed class BootstrapAdminCommand(
    IAdministratorBootstrapService bootstrapService,
    ILocalConsole console,
    ILogger<BootstrapAdminCommand> logger)
{
    public async Task<int> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (!await bootstrapService.CanBootstrapAsync(cancellationToken))
        {
            console.WriteLine("Administrator već postoji. Kreiranje prvog administratora nije dozvoljeno.");
            return 2;
        }

        console.Write("Korisničko ime: ");
        var username = console.ReadLine() ?? string.Empty;

        console.Write("Ime: ");
        var firstName = console.ReadLine() ?? string.Empty;

        console.Write("Prezime: ");
        var lastName = console.ReadLine() ?? string.Empty;

        console.Write("Privremena lozinka: ");
        var password = console.ReadSecret();

        console.Write("Potvrdite privremenu lozinku: ");
        var confirmation = console.ReadSecret();

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Administrator bootstrap rejected with reason {Reason}",
                "PasswordConfirmationMismatch");
            console.WriteLine("Lozinka i potvrda lozinke se ne podudaraju.");
            return 2;
        }

        var result = await bootstrapService.BootstrapAsync(
            new AdministratorBootstrapRequest(
                username,
                firstName,
                lastName,
                password),
            cancellationToken);

        console.WriteLine(GetMessage(result));
        return result == AdministratorBootstrapResult.Succeeded ? 0 : 2;
    }

    private static string GetMessage(AdministratorBootstrapResult result) => result switch
    {
        AdministratorBootstrapResult.Succeeded =>
            "Prvi administrator je uspešno kreiran. Privremena lozinka mora biti promenjena pri prvom prijavljivanju.",
        AdministratorBootstrapResult.AdministratorAlreadyExists =>
            "Administrator već postoji. Kreiranje prvog administratora nije dozvoljeno.",
        AdministratorBootstrapResult.InvalidProfile =>
            "Korisničko ime, ime i prezime su obavezni.",
        AdministratorBootstrapResult.PasswordPolicyRejected =>
            "Privremena lozinka mora imati najmanje 8 znakova, veliko slovo, malo slovo, cifru i poseban znak.",
        AdministratorBootstrapResult.UsernameRejected =>
            "Korisničko ime nije prihvaćeno. Proverite unos i pokušajte ponovo.",
        _ => "Administrator nije kreiran zbog greške pri čuvanju podataka."
    };
}
