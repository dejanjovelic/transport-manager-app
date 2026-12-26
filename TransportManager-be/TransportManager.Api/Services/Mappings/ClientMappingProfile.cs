using AutoMapper;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Clients;

namespace TransportManager.Api.Services.Mappings;

public sealed class ClientMappingProfile : Profile
{
    public ClientMappingProfile()
    {
        CreateMap<Client, ClientDto>();
    }
}
