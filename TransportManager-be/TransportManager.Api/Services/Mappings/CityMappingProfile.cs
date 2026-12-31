using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Cities;
using TransportManager.Api.Services.Dtos.Countries;

namespace TransportManager.Api.Services.Mappings;

public sealed class CityMappingProfile : Profile
{
    public CityMappingProfile()
    {
        CreateMap<Country, CountryDto>();
        CreateMap<City, CityDto>();
    }
}
