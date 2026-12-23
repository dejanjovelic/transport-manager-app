using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TransportManager.Api.Controllers.ModelBinding;

/// <summary>
/// The value rules that every list filter and sort parameter shares: an absent or empty value
/// leaves the parameter at its default, and a parameter given more than once is a model error.
/// </summary>
internal static class SingleQueryValue
{
    /// <returns>
    /// The one non-empty value, with its model-state entry set; null when the parameter keeps its
    /// default or was rejected as repeated.
    /// </returns>
    public static string? Read(ModelBindingContext bindingContext)
    {
        var values = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (values == ValueProviderResult.None)
        {
            return null;
        }

        var value = values.FirstValue;
        if (values.Length == 1 && string.IsNullOrEmpty(value))
        {
            // No result and no model-state entry: the parameter keeps its default, as if it were
            // absent. (An entry without a result would stay unvalidated and fail the request.)
            return null;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, values);
        if (values.Length > 1)
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName, "Parametar može biti naveden samo jednom.");
            return null;
        }

        return value;
    }

    public static void RejectUnsupported(ModelBindingContext bindingContext, string value) =>
        bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Vrednost '{value}' nije podržana.");
}
