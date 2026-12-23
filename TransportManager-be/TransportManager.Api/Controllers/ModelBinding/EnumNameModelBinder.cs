using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TransportManager.Api.Controllers.ModelBinding;

/// <summary>
/// Binds an enum query value by its contract name only, ignoring case. The contract name is the
/// member's <see cref="JsonStringEnumMemberNameAttribute"/> when it declares one (so
/// <c>IN_SERVICE</c> is accepted and <c>InService</c> is not), otherwise the member's own name.
/// The framework's enum binding also accepts numbers ("1") and comma-separated names
/// ("active,inactive"); this binder rejects them, and a repeated parameter, as model errors, so
/// they become the automatic <c>400</c> <c>ValidationProblemDetails</c>. An empty value is treated
/// as an absent parameter.
/// </summary>
public sealed class EnumNameModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var value = SingleQueryValue.Read(bindingContext);
        if (value is null)
        {
            return Task.CompletedTask;
        }

        var enumType = Nullable.GetUnderlyingType(bindingContext.ModelType) ?? bindingContext.ModelType;
        var member = enumType.GetFields(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(field => string.Equals(ContractName(field), value, StringComparison.OrdinalIgnoreCase));
        if (member is null)
        {
            SingleQueryValue.RejectUnsupported(bindingContext, value);
            return Task.CompletedTask;
        }

        bindingContext.Result = ModelBindingResult.Success(member.GetValue(null));
        return Task.CompletedTask;
    }

    private static string ContractName(FieldInfo member) =>
        member.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? member.Name;
}
