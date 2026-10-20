namespace TransportManager.Api.Services.Models;

/// <param name="AnyAdministratorExists">
/// Whether any account holds the Administrator role, eligible or not. When none does,
/// the first administrator can still be created with --bootstrap-admin.
/// </param>
/// <param name="Eligible">Recoverable administrators, ordered by username (ordinal).</param>
public sealed record AdministratorRecoveryCandidates(
    bool AnyAdministratorExists,
    IReadOnlyList<RecoverableAdministrator> Eligible);
