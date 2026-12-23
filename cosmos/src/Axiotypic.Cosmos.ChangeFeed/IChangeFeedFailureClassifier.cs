// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Decides whether a failure to process an item is worth retrying.
/// </summary>
/// <remarks>
/// It is not asked about a <see cref="ChangeFeedItemException"/>, which already says.
/// Register an implementation to use what you know about the systems your processor writes to, such as
/// a database's error numbers. A keyed singleton whose key is the processor name applies to that
/// processor. An unkeyed singleton applies to every processor without one. Otherwise the host uses
/// <see cref="ChangeFeedFailureClassifier"/>, which an implementation can also derive from.
/// </remarks>
public interface IChangeFeedFailureClassifier
{
    /// <summary>
    /// Classifies <paramref name="exception"/>.
    /// </summary>
    /// <param name="exception">The exception that an <see cref="IChangeFeedItemProcessor"/> threw, which is
    /// never a <see cref="ChangeFeedItemException"/>. An inner exception can be one.</param>
    /// <returns>Whether the failure is transient or permanent.</returns>
    ChangeFeedItemFailureKind Classify(Exception exception);
}
