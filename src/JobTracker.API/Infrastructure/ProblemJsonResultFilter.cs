using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace JobTracker.API.Infrastructure;

/// <summary>
/// Sends problem details produced by MVC itself (invalid model state such as malformed JSON, 415, and other client
/// errors) as <c>application/problem+json</c>, like those from <see cref="GlobalExceptionHandler"/>. Without this,
/// the controllers' <c>[Produces("application/json")]</c> would label them plain JSON.
/// </summary>
public sealed class ProblemJsonResultFilter : IAlwaysRunResultFilter, IOrderedFilter
{
    private const string ProblemJson = "application/problem+json";

    /// <summary>Runs after every other result filter, including <c>[Produces]</c> (itself a result filter on the controller).</summary>
    public int Order => int.MaxValue;

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ProblemDetails } result)
        {
            result.ContentTypes.Clear();
            result.ContentTypes.Add(ProblemJson);
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
