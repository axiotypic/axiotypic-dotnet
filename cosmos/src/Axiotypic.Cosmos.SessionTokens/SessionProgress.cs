// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// A session token, and the ID of the container that it came from if that is known. Unlike
/// <see cref="CosmosSessionProgress"/>, it keeps an empty string as it is.
/// </summary>
internal readonly record struct SessionProgress(string? Token, string? OwnerId)
{
    public static SessionProgress FromHeaders(Headers headers)
    {
        return new SessionProgress(headers.Session, headers.GetSessionTokenOwner());
    }

    /// <summary>
    /// Adds the progress of a later response. Its token replaces this one if it came from another container, if this
    /// one's container is not known but the response's is, or if the two cannot be merged.
    /// </summary>
    public SessionProgress Advance(SessionProgress received)
    {
        if (received.OwnerId is not null && received.OwnerId != OwnerId)
        {
            return received;
        }

        if (string.IsNullOrEmpty(received.Token))
        {
            return this;
        }

        return CosmosSessionTokens.TryMerge(Token, received.Token, out var merged)
            ? this with { Token = merged }
            : this with { Token = received.Token };
    }
}
