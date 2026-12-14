using System.Text.Json.Serialization;

namespace TransportManager.Api.Services.Dtos.Vehicles;

/// <summary>
/// The warning state of a vehicle's registration expiration or next inspection date, calculated
/// by the server. The converter and member names give the OpenAPI document, and so the generated
/// frontend types, the contract's string names instead of numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ExpiryWarning>))]
public enum ExpiryWarning
{
    [JsonStringEnumMemberName("none")] None,
    [JsonStringEnumMemberName("expiringSoon")] ExpiringSoon,
    [JsonStringEnumMemberName("expired")] Expired
}
