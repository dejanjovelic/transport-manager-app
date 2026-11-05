using TransportManager.Api.Services.Dtos.Users;

namespace TransportManager.Api.Services.IServices;

public interface IUserManagementService
{
    /// <summary>Reads one page of the default user list: active accounts, sorted by last name.</summary>
    Task<UserListDto> GetUsersAsync(int page, CancellationToken cancellationToken = default);
}
