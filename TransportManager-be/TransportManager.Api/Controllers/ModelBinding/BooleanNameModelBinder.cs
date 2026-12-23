using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TransportManager.Api.Controllers.ModelBinding;

/// <summary>
/// Binds a boolean query value as <c>true</c> or <c>false</c> only, ignoring case, with the same
/// rules as <see cref="EnumNameModelBinder"/>: a number, any other value, or a repeated parameter
/// is a model error, and an empty value is treated as an absent parameter. (The framework's
/// binding uses the first of repeated values and rejects an empty value for a non-nullable bool.)
/// </summary>
public sealed class BooleanNameModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var value = SingleQueryValue.Read(bindingContext);
        if (value is null)
        {
            return Task.CompletedTask;
        }

        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
        {
            bindingContext.Result = ModelBindingResult.Success(true);
        }
        else if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
        {
            bindingContext.Result = ModelBindingResult.Success(false);
        }
        else
        {
            SingleQueryValue.RejectUnsupported(bindingContext, value);
        }

        return Task.CompletedTask;
    }
}
