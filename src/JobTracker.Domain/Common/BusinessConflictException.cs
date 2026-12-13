namespace JobTracker.Domain.Common;

/// <summary>
/// A request that is valid on its own but conflicts with the current state of the aggregate, e.g. an invalid status
/// transition, editing a closed application, or two interviews at the same time. Retrying it unchanged would fail again;
/// the caller has to reload and decide what to do. Other <see cref="DomainException"/>s are invalid input.
/// </summary>
public class BusinessConflictException(string message) : DomainException(message);
