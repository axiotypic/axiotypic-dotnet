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
    internal const string OwnerHeader = "x-ms-owner-id";
    internal const string OwnerPropertyName = "Axiotypic.Cosmos.SessionTokenOwner";

    private const string SessionHeader = "x-ms-session-token";
    private const string SubstatusHeader = "x-ms-substatus";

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
        var responseOwner = response.Headers[OwnerHeader];
        var received = new SessionProgress(
            response.Headers.Session,
            string.IsNullOrEmpty(responseOwner) ? prepared.OwnerId : responseOwner);

        var session = string.IsNullOrEmpty(received.Token) && received.OwnerId is null
            ? _sessions.GetValueOrDefault(path)
            : _sessions.GetOrAdd(path, static _ => new ContainerSession());

        if (isContainer && request.Method == HttpMethod.Delete && response.IsSuccessStatusCode)
        {
            session?.Retire(received.OwnerId);
        }
        else if (session is not null && HasProgress(response))
        {
            Record(session, response, received, carried);
        }

        return response;
    }

    private static void Record(
        ContainerSession session,
        ResponseMessage response,
        SessionProgress received,
        SessionProgress carried)
    {
        var (progress, isStale) = session.Record(received, carried);

        if (progress.OwnerId is not null)
        {
            response.Headers[OwnerHeader] = progress.OwnerId;
        }

        if (progress.Token is not null)
        {
            // Return every range, so that the caller can carry them all to the next process.
            response.Headers[SessionHeader] = progress.Token;
        }
        else if (isStale)
        {
            response.Headers.Remove(SessionHeader);
        }
    }

    // A failed read or a failed condition still says how far the replica that answered had got.
    private static bool HasProgress(ResponseMessage response)
    {
        return (response.IsSuccessStatusCode
                || response.StatusCode is HttpStatusCode.NotFound
                    or HttpStatusCode.Conflict
                    or HttpStatusCode.PreconditionFailed)
            && response.Headers[SubstatusHeader] != ReadSessionNotAvailable;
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
