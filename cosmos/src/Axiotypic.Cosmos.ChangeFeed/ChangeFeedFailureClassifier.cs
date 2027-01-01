// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// The default <see cref="IChangeFeedFailureClassifier"/>. It treats a failure as transient unless it
/// knows otherwise.
/// </summary>
/// <remarks>
/// <para>
/// It follows ordinary wrappers to their inner exception. A <see cref="ChangeFeedItemException"/> gives
/// the classification even if it wraps another failure. A <see cref="CosmosException"/> with status
/// 400, 413 or 415 is permanent.
/// </para>
/// <para>
/// An <see cref="AggregateException"/> is permanent only if it has at least one cause and every cause
/// is permanent. The same rule applies to wrapped and nested aggregates. An empty aggregate or any
/// transient or unknown cause makes the aggregate transient, regardless of cause order.
/// </para>
/// <para>
/// Other failures are transient. A <see cref="System.Text.Json.JsonException"/> can come from the response of a
/// system that the processor calls as well as from the item. Read the item with
/// <see cref="ChangeFeedItem.Deserialize{T}(System.Text.Json.Serialization.Metadata.JsonTypeInfo{T})"/>, which
/// throws a permanent failure.
/// </para>
/// <para>
/// Treating a permanent failure as transient stalls the feed, which is visible, and leaves the items
/// pending. Treating a transient failure as permanent skips items that a later attempt could process,
/// so an outage could move the whole feed into quarantine.
/// </para>
/// </remarks>
public class ChangeFeedFailureClassifier : IChangeFeedFailureClassifier
{
    /// <summary>
    /// A shared instance.
    /// </summary>
    public static readonly ChangeFeedFailureClassifier Default = new();

    /// <inheritdoc/>
    public virtual ChangeFeedItemFailureKind Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // Keep sibling causes on a stack so that nested aggregates do not consume the call stack.
        Stack<Exception>? pending = null;
        HashSet<AggregateException>? expanded = null;
        var current = exception;
        while (true)
        {
            switch (current)
            {
                case ChangeFeedItemException classified:
                    if (pending is null)
                    {
                        return classified.Kind;
                    }

                    if (classified.Kind != ChangeFeedItemFailureKind.Permanent)
                    {
                        return ChangeFeedItemFailureKind.Transient;
                    }

                    break;

                case CosmosException cosmosException when IsPermanentCosmosStatus(cosmosException.StatusCode):
                    break;

                case AggregateException aggregate:
                    if (aggregate.InnerExceptions.Count == 0)
                    {
                        return ChangeFeedItemFailureKind.Transient;
                    }

                    // Several causes can share an aggregate. Expand it only once, even through wrappers.
                    expanded ??= new HashSet<AggregateException>(ReferenceEqualityComparer.Instance);
                    if (!expanded.Add(aggregate))
                    {
                        break;
                    }

                    pending ??= new Stack<Exception>();
                    foreach (var cause in aggregate.InnerExceptions)
                    {
                        pending.Push(cause);
                    }

                    break;

                case { InnerException: { } inner }:
                    current = inner;
                    continue;

                default:
                    return ChangeFeedItemFailureKind.Transient;
            }

            if (pending is null || !pending.TryPop(out current))
            {
                return ChangeFeedItemFailureKind.Permanent;
            }
        }
    }

    private static bool IsPermanentCosmosStatus(HttpStatusCode statusCode)
    {
        // Not 401 or 403: a missing or expired role assignment presents as one of those. An operator
        // fixes it, and the items that arrived meanwhile should not be quarantined.
        return statusCode is HttpStatusCode.BadRequest
            or HttpStatusCode.RequestEntityTooLarge
            or HttpStatusCode.UnsupportedMediaType;
    }
}
