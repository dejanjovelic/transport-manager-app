using System.Reflection;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.IServices;

namespace TransportManager.Api.Tests.Services;

public sealed class ServiceDependencyTests
{
    [Fact]
    public void No_service_constructor_depends_on_AppDbContext()
    {
        var serviceTypes = typeof(IUnitOfWork).Assembly
            .GetTypes()
            .Where(type => type.Namespace?.StartsWith("TransportManager.Api.Services", StringComparison.Ordinal) == true)
            .ToList();
        Assert.NotEmpty(serviceTypes);

        var offendingConstructors = serviceTypes
            .SelectMany(type => type.GetConstructors(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            .Where(constructor => constructor.GetParameters()
                .Any(parameter => typeof(AppDbContext).IsAssignableFrom(parameter.ParameterType)))
            .Select(constructor => constructor.DeclaringType!.FullName)
            .ToList();

        Assert.Empty(offendingConstructors);
    }
}
