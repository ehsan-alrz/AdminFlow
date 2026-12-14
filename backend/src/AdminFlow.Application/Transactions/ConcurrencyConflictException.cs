namespace AdminFlow.Application.Transactions;

/// <summary>
/// Raised by the persistence layer when a row changed between the read and the write,
/// so the caller can turn a lost update into a <c>409</c> instead of a <c>500</c>.
/// </summary>
public sealed class ConcurrencyConflictException()
    : Exception("The record was changed by someone else. Reload it and try again.");
