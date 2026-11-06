using TransportManager.Api.Services.Dtos.Users;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services.IServices;

public interface IUserManagementService
{
    /// <summary>
    /// Reads one page of the user list after the query's status, role, and search filters, in
    /// the query's order. The active-account count ignores the filters.
    /// </summary>
    Task<UserListDto> GetUsersAsync(UserListQuery query, CancellationToken cancellationToken = default);
}
