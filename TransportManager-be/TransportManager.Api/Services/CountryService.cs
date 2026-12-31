using System.Globalization;
using AutoMapper;
using TransportManager.Api.Domain.IRepositories;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Countries;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Services;

public sealed class CountryService(
    ICountryRepository countryRepository,
    IUnitOfWork unitOfWork,
    SqliteBusyRetryPolicy sqliteBusyRetryPolicy,
    IMapper mapper)
    : ICountryService
{
    private static readonly StringComparer SerbianComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), ignoreCase: false);

    public async Task<List<CountryDto>> GetCountriesAsync(CancellationToken cancellationToken = default)
    {
        var countries = await sqliteBusyRetryPolicy.ExecuteOrThrowBusyAsync(
            unitOfWork,
            "CountryListRead",
            countryRepository.ListAllAsync,
            cancellationToken);

        return mapper.Map<List<CountryDto>>(
            countries.OrderBy(country => country.Name, SerbianComparer).ThenBy(country => country.Id));
    }
}
