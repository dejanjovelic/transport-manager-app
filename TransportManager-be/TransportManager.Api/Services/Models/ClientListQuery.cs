using System.Text.Json.Serialization;

namespace TransportManager.Api.Services.Models;

/// <summary>The filter, search, sort, and page of one client-list read.</summary>
/// <param name="Search">A substring of the name, city, or tax number as stored; blank means no search.</param>
public sealed record ClientListQuery(
    int Page = 1,
    ClientStatusFilter Status = ClientStatusFilter.Active,
    string? Search = null,
    ClientSort Sort = ClientSort.Name);

// The converters and member names give the OpenAPI document, and so the generated frontend
// types, the contract's string names instead of numbers. The query binder accepts only these
// names (docs/DESIGN.md, "Vehicle and driver API").
[JsonConverter(typeof(JsonStringEnumConverter<ClientStatusFilter>))]
public enum ClientStatusFilter
{
    [JsonStringEnumMemberName("active")] Active,
    [JsonStringEnumMemberName("inactive")] Inactive,
    [JsonStringEnumMemberName("all")] All
}

[JsonConverter(typeof(JsonStringEnumConverter<ClientSort>))]
public enum ClientSort
{
    [JsonStringEnumMemberName("name")] Name,
    [JsonStringEnumMemberName("city")] City
}
