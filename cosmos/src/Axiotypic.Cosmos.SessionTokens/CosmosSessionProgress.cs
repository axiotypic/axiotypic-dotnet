// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// How far a reader has got in one container: a session token, together with the ID of the container that it came from.
/// It carries both between requests, clients or processes.
/// </summary>
/// <remarks>
/// <para>
/// A token does not say which container it came from. Only the ID does, so save and restore the two together. Cosmos
/// gives a container a new ID each time it is created, even under the same name.
/// </para>
/// <para>
/// Either part can be missing. The <see langword="default"/> value has neither, and means that nothing has been seen. A
/// token with no owner is allowed, because Cosmos sends one when an item is not found. Once a client has seen the
/// container's ID, its <see cref="CosmosSessionTokenHandler"/> drops such a token. An owner with no token says which
/// container answered, and asks for no progress in it.
/// </para>
/// <para>
/// Two values are equal if their tokens and their owners have the same text. Two tokens can have the same progress and
/// different text, for example if their ranges are in another order.
/// </para>
/// </remarks>
public readonly record struct CosmosSessionProgress
{
    /// <summary>
    /// Restores progress from values that you saved.
    /// </summary>
    /// <remarks>
    /// It does not check the format of either value. The <see cref="CosmosSessionTokenHandler"/> drops a token that it
    /// cannot read.
    /// </remarks>
    /// <param name="token">The <see cref="Token"/> that you saved. Empty is the same as null.</param>
    /// <param name="ownerId">The <see cref="OwnerId"/> that you saved with it. Empty is the same as null.</param>
    [JsonConstructor] // Without it, System.Text.Json creates the default value and ignores both properties.
    public CosmosSessionProgress(string? token, string? ownerId)
    {
        Token = token;
        OwnerId = ownerId;
    }

    /// <summary>
    /// Gets the session token, or null if there is none. It is never empty.
    /// </summary>
    // Without a fixed name, a reader with another naming policy than the writer finds neither part, and gets the default
    // value with no error. Newtonsoft.Json, which the Cosmos SDK uses by default, writes the same names.
    // Without JsonIgnoreCondition.Never, a writer that ignores read-only properties leaves out both parts, and one that
    // ignores nulls leaves out a part that a strict reader requires.
    // Without JsonInclude and the init accessor, a reader that prefers JsonObjectCreationHandling.Populate leaves a
    // property of this type as it was. It sets the parts of the value that is there, and does not call the constructor.
    [JsonInclude]
    [JsonPropertyName("Token")]
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Token { get; private init => field = string.IsNullOrEmpty(value) ? null : value; }

    /// <summary>
    /// Gets the resource ID of the container that the token came from, or null if it is not known. It is never empty.
    /// </summary>
    [JsonInclude]
    [JsonPropertyName("OwnerId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OwnerId { get; private init => field = string.IsNullOrEmpty(value) ? null : value; }

    /// <summary>
    /// Captures the progress in one response.
    /// </summary>
    /// <remarks>
    /// A response can have no token, for example because Cosmos limited the rate of requests. The result then has none
    /// either. To keep progress that you already have, call <see cref="Advance"/> on it instead.
    /// </remarks>
    /// <param name="responseHeaders">The headers of a response to a request for items.</param>
    /// <returns>The response's token and the ID of its container. Either can be null.</returns>
    public static CosmosSessionProgress FromHeaders(Headers responseHeaders)
    {
        ArgumentNullException.ThrowIfNull(responseHeaders);

        return Create(SessionProgress.FromHeaders(responseHeaders));
    }

    /// <summary>
    /// Adds the progress in a later response. This value does not change, so use the one that it returns.
    /// </summary>
    /// <remarks>
    /// <para>
    /// If the response has an owner, and <see cref="OwnerId"/> is null or different, the result is the response's own
    /// progress. The old token is dropped even if the response has no token, because nothing shows that it belongs to the
    /// container that answered.
    /// </para>
    /// <para>
    /// Otherwise, including when neither has an owner, the owner stays the same. If the response has no token, the token
    /// stays the same too. If it has one, the two are merged as <see cref="CosmosSessionTokens.TryMerge"/> does, or the
    /// response's token replaces the old one if they cannot be merged.
    /// </para>
    /// <para>
    /// A response with no owner does not show that the container was deleted and created again. If you know that it was,
    /// start again from the <see langword="default"/> value.
    /// </para>
    /// <para>
    /// These are the rules of <see cref="CosmosSessionTokenExtensions.MergeSessionToken"/>.
    /// </para>
    /// </remarks>
    /// <param name="responseHeaders">The headers of a response to a request for items.</param>
    /// <returns>The progress to carry to the next request.</returns>
    public CosmosSessionProgress Advance(Headers responseHeaders)
    {
        ArgumentNullException.ThrowIfNull(responseHeaders);

        return Create(new SessionProgress(Token, OwnerId).Advance(SessionProgress.FromHeaders(responseHeaders)));
    }

    /// <summary>
    /// Says which of the two parts are present. It leaves out their contents, so that a log message does not repeat the
    /// token.
    /// </summary>
    /// <returns>Text for diagnostics, which cannot be read back.</returns>
    public override string ToString()
    {
        return $"{nameof(CosmosSessionProgress)} {{ HasToken = {Token is not null}, HasOwnerId = {OwnerId is not null} }}";
    }

    private static CosmosSessionProgress Create(SessionProgress progress)
    {
        return new CosmosSessionProgress(progress.Token, progress.OwnerId);
    }
}
