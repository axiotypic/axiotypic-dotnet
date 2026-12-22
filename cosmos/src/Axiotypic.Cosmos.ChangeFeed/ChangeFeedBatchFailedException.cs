// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Thrown when an item still fails after its retries, so that the Cosmos SDK does not checkpoint the
/// batch and delivers it again.
/// </summary>
/// <remarks>
/// Processing resumes from the last checkpoint when the failure clears. The source items must still
/// exist then: the latest-version change feed no longer returns an item that has been deleted or has
/// reached its time to live.
/// </remarks>
public sealed class ChangeFeedBatchFailedException : Exception
{
    /// <summary>
    /// Initializes a new instance with a default message.
    /// </summary>
    public ChangeFeedBatchFailedException()
        : base("Processing a change feed batch failed and the batch was not checkpointed.")
    {
    }

    /// <summary>
    /// Initializes a new instance with the specified message.
    /// </summary>
    /// <param name="message">The message.</param>
    public ChangeFeedBatchFailedException(string? message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance with the specified message and inner exception.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The failure that exhausted its retries.</param>
    public ChangeFeedBatchFailedException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
