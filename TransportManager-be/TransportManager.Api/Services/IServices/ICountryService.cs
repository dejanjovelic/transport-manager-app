using TransportManager.Api.Services.Dtos.Countries;

namespace TransportManager.Api.Services.IServices;

public interface ICountryService
{
    /// <summary>Reads every country, sorted by name in the Serbian alphabet.</summary>
    Task<List<CountryDto>> GetCountriesAsync(CancellationToken cancellationToken = default);
}
