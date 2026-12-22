// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// The default <see cref="IChangeFeedFailureClassifier"/>. It treats a failure as transient unless it
/// knows otherwise.
/// </summary>
/// <remarks>
/// <para>
/// It checks the exception and then its inner exceptions. A <see cref="ChangeFeedItemException"/> is
/// classified as it says. A <see cref="JsonException"/> is permanent, and so is a
/// <see cref="CosmosException"/> with status 400, 413 or 415. Everything else is transient.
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

        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case ChangeFeedItemException classified:
                    return classified.Kind;

                // The document is not the shape the processor expects. Delivering it again cannot change that.
                case JsonException:
                    return ChangeFeedItemFailureKind.Permanent;

                case CosmosException cosmosException when IsPermanentCosmosStatus(cosmosException.StatusCode):
                    return ChangeFeedItemFailureKind.Permanent;

                default:
                    break;
            }
        }

        return ChangeFeedItemFailureKind.Transient;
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
