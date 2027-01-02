// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Thrown by an <see cref="IChangeFeedItemProcessor"/> to say whether its failure is transient or
/// permanent, rather than leave the <see cref="IChangeFeedFailureClassifier"/> to infer it.
/// </summary>
/// <remarks>
/// Throw it with <see cref="ChangeFeedItemFailureKind.Permanent"/> for an item that can never be
/// processed, such as one with an unknown type or version. The item is then quarantined instead of
/// delivered forever. The default classifier treats an exception it does not recognize as
/// <see cref="ChangeFeedItemFailureKind.Transient"/>, which stalls the feed rather than skip an item.
/// </remarks>
public sealed class ChangeFeedItemException : Exception
{
    /// <summary>
    /// Initializes a new transient instance with a default message.
    /// </summary>
    public ChangeFeedItemException()
        : this(ChangeFeedItemFailureKind.Transient, "Processing a change feed item failed.")
    {
    }

    /// <summary>
    /// Initializes a new transient instance with the specified message.
    /// </summary>
    /// <param name="message">The message.</param>
    public ChangeFeedItemException(string? message)
        : this(ChangeFeedItemFailureKind.Transient, message)
    {
    }

    /// <summary>
    /// Initializes a new transient instance with the specified message and inner exception.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ChangeFeedItemException(string? message, Exception? innerException)
        : this(ChangeFeedItemFailureKind.Transient, message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance with the specified classification.
    /// </summary>
    /// <param name="kind">Whether the failure is transient or permanent.</param>
    /// <param name="message">The message. For a permanent failure, it becomes the quarantine record's reason.</param>
    /// <param name="innerException">The inner exception, if any.</param>
    public ChangeFeedItemException(
        ChangeFeedItemFailureKind kind,
        string? message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    /// <summary>
    /// Gets whether the failure is transient or permanent.
    /// </summary>
    public ChangeFeedItemFailureKind Kind { get; }

    /// <summary>
    /// Creates a permanent failure. The item is quarantined and skipped.
    /// </summary>
    /// <param name="reason">Why the item can never be processed. The quarantine record keeps it.</param>
    /// <param name="innerException">The inner exception, if any.</param>
    /// <returns>The exception to throw.</returns>
    public static ChangeFeedItemException CreatePermanent(string reason, Exception? innerException = null)
    {
        return new ChangeFeedItemException(ChangeFeedItemFailureKind.Permanent, reason, innerException);
    }

    /// <summary>
    /// Creates a transient failure. The item is retried, and the batch is delivered again if the
    /// retries do not clear the failure.
    /// </summary>
    /// <param name="reason">Why the attempt failed.</param>
    /// <param name="innerException">The inner exception, if any.</param>
    /// <returns>The exception to throw.</returns>
    public static ChangeFeedItemException CreateTransient(string reason, Exception? innerException = null)
    {
        return new ChangeFeedItemException(ChangeFeedItemFailureKind.Transient, reason, innerException);
    }
}
