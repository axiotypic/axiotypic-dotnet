// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// Merges the session token that a request carries with the progress that its client has already seen.
/// </summary>
/// <remarks>
/// <para>
/// When a request has a session token of its own, the Cosmos SDK uses that token instead of the client's session.
/// A token from another process can then let a read return data older than this client has already seen. This
/// handler watches the client's responses, and adds what it saw to the token before the SDK uses it. A request
/// without a token still uses the SDK's session.
/// </para>
/// <para>
/// Give each client a handler of its own. The SDK throws an exception if two clients share one.
/// <see cref="CosmosSessionTokenExtensions.AddSessionTokenMerging"/> adds it to a client's options. With a
/// <c>CosmosClientBuilder</c>, pass a new handler to <c>AddCustomHandlers</c>.
/// </para>
/// <para>
/// A carried token needs the ID of the container that it came from. Once the client has seen a container's ID, the
/// handler drops a token that has another ID or none, and the SDK uses its own session for that request. See
/// <see cref="CosmosSessionTokenExtensions.SetSessionTokenOwner"/>.
/// </para>
/// </remarks>
public sealed class CosmosSessionTokenHandler : RequestHandler
{
    // The tests compare these names with the SDK's internal ones. The first header has the ID of the parent of the
    // resource in the request: the container of an item, or the database of a container.
    internal const string OwnerHeader = "x-ms-content-path";
    internal const string SessionHeader = "x-ms-session-token";
    internal const string SubstatusHeader = "x-ms-substatus";
    internal const string OwnerPropertyName = "Axiotypic.Cosmos.SessionTokenOwner";

    // The range of a token that counts changes to databases and containers, and not to items.
    private const string MetadataTokenPrefix = "M:";

    // The replica has not caught up with the session.
    private const string ReadSessionNotAvailable = "1002";

    private readonly ConcurrentDictionary<string, ContainerSession> _sessions = new(StringComparer.Ordinal);

    // Tests check that requests for containers that do not exist leave nothing behind.
    internal int ContainerCount => _sessions.Count;

    /// <inheritdoc />
    public override async Task<ResponseMessage> SendAsync(RequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (GetContainerPath(request.RequestUri, out var isContainer) is not { } path)
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        var carried = new SessionProgress(
            request.Headers.Session,
            request.Properties.GetValueOrDefault(OwnerPropertyName) as string);

        // An empty session gives the right answer for a container with none. Do not store it, because the
        // container may not exist.
        var prepared = (_sessions.GetValueOrDefault(path) ?? new ContainerSession()).Prepare(carried);

        if (!string.IsNullOrEmpty(carried.Token))
        {
            if (prepared.Token is null)
            {
                // The SDK uses its own session for a request with no token.
                request.Headers.Remove(SessionHeader);
            }
            else
            {
                request.Headers[SessionHeader] = prepared.Token;
            }
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var received = new SessionProgress(response.Headers.Session, response.Headers.GetSessionTokenOwner());

        if (isContainer && request.Method == HttpMethod.Delete)
        {
            if (response.IsSuccessStatusCode && _sessions.TryGetValue(path, out var deleted))
            {
                deleted.Retire(prepared, received.OwnerId);
            }
        }
        else if (HasItemProgress(response))
        {
            var session = string.IsNullOrEmpty(received.Token) && received.OwnerId is null
                ? _sessions.GetValueOrDefault(path) ?? new ContainerSession()
                : _sessions.GetOrAdd(path, static _ => new ContainerSession());

            Return(session.Record(prepared, received, carried), response);
        }

        return response;
    }

    private static void Return(SessionProgress progress, ResponseMessage response)
    {
        if (progress.OwnerId is not null)
        {
            response.Headers[OwnerHeader] = progress.OwnerId;
        }

        if (string.IsNullOrEmpty(progress.Token))
        {
            response.Headers.Remove(SessionHeader);
        }
        else
        {
            response.Headers[SessionHeader] = progress.Token;
        }
    }

    private static bool HasItemProgress(ResponseMessage response)
    {
        // An item that was not changed or not found, or a condition that failed, still says how far the replica
        // that answered had got. The SDK records the same ones.
        var hasAnswer = response.IsSuccessStatusCode
            || response.StatusCode is HttpStatusCode.NotModified
                or HttpStatusCode.NotFound
                or HttpStatusCode.Conflict
                or HttpStatusCode.PreconditionFailed;

        return hasAnswer
            && response.Headers[SubstatusHeader] != ReadSessionNotAvailable
            && !IsAboutContainer(response.Headers);
    }

    // The request does not tell. A read of a container and a read of its change feed have the same method and path,
    // and so do creating a stored procedure and creating an item.
    private static bool IsAboutContainer(Headers headers)
    {
        return headers.Session?.StartsWith(MetadataTokenPrefix, StringComparison.Ordinal) == true
            || (!string.IsNullOrEmpty(headers[OwnerHeader]) && headers.GetSessionTokenOwner() is null);
    }

    private static string? GetContainerPath(Uri uri, out bool isContainer)
    {
        var path = uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString;
        var parts = path.Trim('/').Split('/');

        isContainer = parts.Length == 4;

        return parts.Length >= 4 && parts[0] == "dbs" && parts[2] == "colls"
            ? string.Join('/', parts, 0, 4)
            : null;
    }
}
