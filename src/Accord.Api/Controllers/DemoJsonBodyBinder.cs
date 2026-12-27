using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Accord.Api.Controllers;

// Use the original minimal-API body binding semantics without automatic MVC validation responses.
public class DemoJsonBodyBinder<T> : IModelBinder where T : class
{
    private static readonly object Key = new();
    private static readonly RequestDelegate Bind = CreateBinder(false);
    private static readonly RequestDelegate BindAndThrow = CreateBinder(true);

    public async Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var context = bindingContext.HttpContext;
        var throwOnBadRequest = context.RequestServices.GetRequiredService<IOptions<RouteHandlerOptions>>().Value.ThrowOnBadRequest;
        await (throwOnBadRequest ? BindAndThrow : Bind)(context);
        if (context.Items.Remove(Key, out var value))
            bindingContext.Result = ModelBindingResult.Success(value);
        else
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Invalid request body.");
    }

    private static RequestDelegate CreateBinder(bool throwOnBadRequest) =>
        RequestDelegateFactory.Create((Action<T, HttpContext>)Capture,
            new RequestDelegateFactoryOptions { ThrowOnBadRequest = throwOnBadRequest }).RequestDelegate;

    private static void Capture(T request, HttpContext context) => context.Items[Key] = request;
}

public class DemoJsonBodyBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        if (context.BindingInfo.BindingSource != BindingSource.Body || !context.Metadata.ModelType.IsClass)
            return null;

        return (IModelBinder)Activator.CreateInstance(typeof(DemoJsonBodyBinder<>).MakeGenericType(context.Metadata.ModelType))!;
    }
}
