// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// Sets up a client to merge session tokens, and carries a token together with its container's ID.
/// </summary>
public static class CosmosSessionTokenExtensions
{
    /// <summary>
    /// Adds a <see cref="CosmosSessionTokenHandler"/> to the options, unless they already have one.
    /// </summary>
    /// <remarks>
    /// Call it before you create the client, and create only one client from these options. The SDK throws an
    /// exception if a second client gets the same handler.
    /// </remarks>
    /// <param name="options">The options of one client.</param>
    /// <returns>The same options.</returns>
    public static CosmosClientOptions AddSessionTokenMerging(this CosmosClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.CustomHandlers.OfType<CosmosSessionTokenHandler>().Any())
        {
            options.CustomHandlers.Add(new CosmosSessionTokenHandler());
        }

        return options;
    }

    /// <summary>
    /// Gets the ID of the container that a response's session token belongs to.
    /// </summary>
    /// <remarks>
    /// Cosmos gives a container a new ID each time it is created. If a container is deleted and created again
    /// with the same name, tokens from the old one do not apply to the new one, and only this ID tells them apart.
    /// </remarks>
    /// <param name="headers">The headers of a response to a request for items.</param>
    /// <returns>The container's resource ID, or null if the response does not have it.</returns>
    public static string? GetSessionTokenOwner(this Headers headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        return ContainerId.FromResourceId(headers[CosmosSessionTokenHandler.OwnerHeader]);
    }

    /// <summary>
    /// Says which container a request's session token came from.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Call it whenever you set <c>SessionToken</c>. Once the client has seen the container's ID, the
    /// <see cref="CosmosSessionTokenHandler"/> drops a token that has another ID or none.
    /// </para>
    /// <para>
    /// It replaces <see cref="RequestOptions.Properties"/> with a copy that has the ID. The ID stays in this
    /// process and is not sent to Cosmos.
    /// </para>
    /// <para>
    /// Removing an ID replaces the properties with a copy that does not have it, or with null if nothing else is left.
    /// The SDK refuses options with properties for bulk operations, even if there are none in the dictionary. If there
    /// is no ID to remove, the options do not change.
    /// </para>
    /// </remarks>
    /// <param name="options">The options that have the session token.</param>
    /// <param name="ownerId">The ID that <see cref="GetSessionTokenOwner"/> returned with the token. Null or empty
    /// removes an earlier one.</param>
    public static void SetSessionTokenOwner(this RequestOptions options, string? ownerId)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Properties is null && string.IsNullOrEmpty(ownerId))
        {
            return;
        }

        var properties = options.Properties is null
            ? new Dictionary<string, object>(StringComparer.Ordinal)
            : new Dictionary<string, object>(options.Properties);

        if (!string.IsNullOrEmpty(ownerId))
        {
            properties[CosmosSessionTokenHandler.OwnerPropertyName] = ownerId;
            options.Properties = properties;
        }
        else if (properties.Remove(CosmosSessionTokenHandler.OwnerPropertyName))
        {
            // The SDK refuses a bulk operation whose options have a dictionary, even an empty one.
            options.Properties = properties.Count == 0 ? null : properties;
        }
    }

    /// <summary>
    /// Sets the session token of a request for an item and the container that it came from.
    /// </summary>
    /// <remarks>
    /// It replaces both earlier values, so progress with no token or no owner clears that one. Other properties stay as
    /// they are. See <see cref="SetSessionTokenOwner"/> for what happens to <see cref="RequestOptions.Properties"/>.
    /// </remarks>
    /// <param name="options">The options of the request.</param>
    /// <param name="progress">The progress to carry.</param>
    public static void SetSessionProgress(this ItemRequestOptions options, CosmosSessionProgress progress)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.SetSessionTokenOwner(progress.OwnerId);
        options.SessionToken = progress.Token;
    }

    /// <summary>
    /// Sets the session token of a query and the container that it came from.
    /// </summary>
    /// <remarks>
    /// It replaces both earlier values, so progress with no token or no owner clears that one. Other properties stay as
    /// they are. See <see cref="SetSessionTokenOwner"/> for what happens to <see cref="RequestOptions.Properties"/>.
    /// </remarks>
    /// <param name="options">The options of the request.</param>
    /// <param name="progress">The progress to carry.</param>
    public static void SetSessionProgress(this QueryRequestOptions options, CosmosSessionProgress progress)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.SetSessionTokenOwner(progress.OwnerId);
        options.SessionToken = progress.Token;
    }

    /// <summary>
    /// Merges the session token of a response into the token of options that you use for several requests, such as
    /// the pages of a query.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It returns the token to use next, because each type of options has a <c>SessionToken</c> property of its own:
    /// <c>options.SessionToken = options.MergeSessionToken(options.SessionToken, response.Headers);</c>
    /// </para>
    /// <para>
    /// If the response came from another container than the one that the options name, or the options name none,
    /// its token replaces the old one, and the options get the new container's ID. Its token also replaces the
    /// old one if the two cannot be merged.
    /// </para>
    /// </remarks>
    /// <param name="options">The options for the requests.</param>
    /// <param name="token">The options' session token.</param>
    /// <param name="responseHeaders">The headers of a response to a request with those options.</param>
    /// <returns>The session token for the next request, or null if there is none.</returns>
    public static string? MergeSessionToken(this RequestOptions options, string? token, Headers responseHeaders)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(responseHeaders);

        var current = new SessionProgress(token, GetOwner(options.Properties));
        var next = current.Advance(SessionProgress.FromHeaders(responseHeaders));

        if (next.OwnerId != current.OwnerId)
        {
            options.SetSessionTokenOwner(next.OwnerId);
        }

        return next.Token;
    }

    // A caller's dictionary can ignore case. The handler does not, and neither does SetSessionTokenOwner.
    private static string? GetOwner(IReadOnlyDictionary<string, object>? properties)
    {
        const string Name = CosmosSessionTokenHandler.OwnerPropertyName;

        return properties is not null
            && properties.TryGetValue(Name, out var owner)
            && properties.Keys.Contains(Name, StringComparer.Ordinal)
                ? owner as string
                : null;
    }
}
