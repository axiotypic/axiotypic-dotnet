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
/// It checks the exception and then its inner exceptions. A <see cref="ChangeFeedItemException"/> is
/// classified as it says. A <see cref="CosmosException"/> with status 400, 413 or 415 is permanent.
/// Everything else is transient.
/// </para>
/// <para>
/// That includes a <see cref="System.Text.Json.JsonException"/>, which can come from the response of a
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

        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case ChangeFeedItemException classified:
                    return classified.Kind;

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
