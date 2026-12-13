namespace JobTracker.Application.Common.Exceptions;

/// <summary>The requested resource does not exist. Mapped to HTTP 404.</summary>
public class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.")
{
    public string Resource { get; } = resource;
    public object Key { get; } = key;
}
