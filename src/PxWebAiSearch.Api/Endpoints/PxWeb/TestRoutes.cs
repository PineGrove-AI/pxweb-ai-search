namespace PxWebAiSearch.Api.Endpoints.PxWeb;

/// <summary>
/// PxWeb's address passes /search-api/search and /search-api/health on to this service, for the search eval
/// harness, and marks them with <see cref="Header"/>. They are refused unless SEARCH_TEST_ROUTES is true: they skip
/// PxWebApi's limit on AI searches per visitor, and /health shows the model and settings. Calls inside the stack
/// don't have the header, and always get through.
/// </summary>
public sealed class TestRoutes(RequestDelegate next, bool enabled)
{
    public const string Header = "X-PxWeb-Test-Route";

    public Task InvokeAsync(HttpContext context)
    {
        if (!enabled && context.Request.Headers.ContainsKey(Header))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }
        return next(context);
    }
}
