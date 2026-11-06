using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TransportManager.Api.Controllers.ModelBinding;

/// <summary>
/// Binds an enum query value by its defined name only, ignoring case. The framework's enum
/// binding also accepts numbers ("1") and comma-separated names ("active,inactive"); this binder
/// rejects them, and a repeated parameter, as model errors, so they become the automatic
/// <c>400</c> <c>ValidationProblemDetails</c>. An empty value is treated as an absent parameter.
/// </summary>
public sealed class EnumNameModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var values = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (values == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        var value = values.FirstValue;
        if (values.Length == 1 && string.IsNullOrEmpty(value))
        {
            // No result and no model-state entry: the parameter keeps its default, as if it were
            // absent. (An entry without a result would stay unvalidated and fail the request.)
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, values);
        if (values.Length > 1)
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName, "Parametar može biti naveden samo jednom.");
            return Task.CompletedTask;
        }

        var enumType = Nullable.GetUnderlyingType(bindingContext.ModelType) ?? bindingContext.ModelType;
        var name = Enum.GetNames(enumType)
            .FirstOrDefault(candidate => string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName, $"Vrednost '{value}' nije podržana.");
            return Task.CompletedTask;
        }

        bindingContext.Result = ModelBindingResult.Success(Enum.Parse(enumType, name));
        return Task.CompletedTask;
    }
}
