using System.Text.Json.Serialization;

namespace TransportManager.Api.Services.Models;

/// <summary>The filters, search, sort, and page of one user-list read.</summary>
/// <param name="Role">The only role an account must have; null lists every account, including
/// accounts with no role or several roles.</param>
/// <param name="Search">A substring of the username, first name, or last name; blank means no search.</param>
public sealed record UserListQuery(
    int Page = 1,
    UserStatusFilter Status = UserStatusFilter.Active,
    UserRoleFilter? Role = null,
    string? Search = null,
    UserSort Sort = UserSort.LastName);

// The converters and member names give the OpenAPI document, and so the generated frontend
// types, the contract's string names instead of numbers.
[JsonConverter(typeof(JsonStringEnumConverter<UserStatusFilter>))]
public enum UserStatusFilter
{
    [JsonStringEnumMemberName("active")] Active,
    [JsonStringEnumMemberName("inactive")] Inactive,
    [JsonStringEnumMemberName("all")] All
}

/// <summary>The member names equal the role names in <see cref="Domain.UserRoles"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserRoleFilter>))]
public enum UserRoleFilter
{
    Administrator,
    Operator,
    Viewer
}

[JsonConverter(typeof(JsonStringEnumConverter<UserSort>))]
public enum UserSort
{
    [JsonStringEnumMemberName("lastName")] LastName,
    [JsonStringEnumMemberName("firstName")] FirstName,
    [JsonStringEnumMemberName("username")] Username
}
