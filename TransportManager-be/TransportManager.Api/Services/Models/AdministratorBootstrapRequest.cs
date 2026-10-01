namespace TransportManager.Api.Services.Models;

public sealed record AdministratorBootstrapRequest(
    string Username,
    string FirstName,
    string LastName,
    string TemporaryPassword);
