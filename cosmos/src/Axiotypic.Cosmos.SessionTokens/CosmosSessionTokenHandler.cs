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

    // Sessions of deleted containers, oldest first. They stay for a while, because they recognize late responses and
    // old tokens.
    private readonly ConcurrentQueue<KeyValuePair<string, ContainerSession>> _deleted = new();

    // Tests check that containers that are gone, or never existed, do not build up.
    internal int ContainerCount => _sessions.Count;

    internal int MaxDeletedContainers { get; init; } = 1_000;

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

        if (!_sessions.TryGetValue(path, out var session) || !session.TryBegin(carried, out var prepared))
        {
            // An empty session gives the right answer for a container that this client has not seen. Do not store
            // it, because the container may not exist.
            session = null;
            _ = new ContainerSession().TryBegin(carried, out prepared);
        }

        try
        {
            return await SendAsync(path, isContainer, request, session, prepared, carried, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            session?.End();
        }
    }

    private async Task<ResponseMessage> SendAsync(
        string path,
        bool isContainer,
        RequestMessage request,
        ContainerSession? session,
        PreparedRequest prepared,
        SessionProgress carried,
        CancellationToken cancellationToken)
    {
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
            session ??= _sessions.GetValueOrDefault(path);

            if (response.IsSuccessStatusCode && session?.Retire(prepared, received.OwnerId) == true)
            {
                _deleted.Enqueue(new(path, session));
                RemoveOldestDeleted();
            }
        }
        else if (HasItemProgress(response))
        {
            Return(Record(path, session, prepared, received, carried), response);
        }

        return response;
    }

    private SessionProgress Record(
        string path,
        ContainerSession? session,
        PreparedRequest prepared,
        SessionProgress received,
        SessionProgress carried)
    {
        var isEmpty = string.IsNullOrEmpty(received.Token) && received.OwnerId is null;

        while (true)
        {
            var current = session
                ?? (isEmpty
                    ? _sessions.GetValueOrDefault(path) ?? new ContainerSession()
                    : _sessions.GetOrAdd(path, static _ => new ContainerSession()));

            if (current.TryRecord(prepared, received, carried, out var progress))
            {
                return progress;
            }

            // Another thread has marked the session as removed. A session that a request began with never is.
            _ = _sessions.TryRemove(new(path, current));
        }
    }

    private void RemoveOldestDeleted()
    {
        for (var excess = _deleted.Count - MaxDeletedContainers; excess > 0; excess--)
        {
            if (!_deleted.TryDequeue(out var oldest))
            {
                return;
            }

            switch (oldest.Value.TryRemove())
            {
                case true:
                    _ = _sessions.TryRemove(oldest);
                    break;
                case null:
                    _deleted.Enqueue(oldest);
                    break;
            }
        }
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
