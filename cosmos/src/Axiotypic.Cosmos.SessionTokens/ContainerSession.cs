// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// The progress that one client has seen in one container. The container can be deleted and created again with
/// the same name while requests are in progress, so progress belongs to the container's ID, its owner.
/// </summary>
internal sealed class ContainerSession
{
    private readonly Lock _lock = new();
    private readonly HashSet<string> _retiredOwners = new(StringComparer.Ordinal);

    private string? _token;
    private string? _ownerId;

    // Set when the SDK's session may hold progress that this one cannot represent. A token would replace the
    // SDK's session, so none is sent until the container has a new owner.
    private bool _sdkSessionOnly;

    private int _ownerChanges;

    /// <summary>
    /// Decides what to send for a request.
    /// </summary>
    public PreparedRequest Prepare(SessionProgress carried)
    {
        lock (_lock)
        {
            var token = !string.IsNullOrEmpty(carried.Token)
                && !_sdkSessionOnly
                && IsCurrent(carried.OwnerId)
                && CosmosSessionTokens.TryMerge(_token, carried.Token, out var merged)
                    ? merged
                    : null;

            return new PreparedRequest(token, _ownerId, _ownerChanges);
        }
    }

    /// <summary>
    /// Records a response. Returns the progress to give to the caller, which includes the ranges that the request
    /// carried.
    /// </summary>
    public SessionProgress Record(PreparedRequest request, SessionProgress received, SessionProgress carried)
    {
        lock (_lock)
        {
            // If the SDK's session is in charge, the response has the only token there is.
            var token = TryAdvance(request, received) ? _token ?? received.Token : _token;

            if (string.IsNullOrEmpty(carried.Token)
                || !IsCurrent(carried.OwnerId)
                || !CosmosSessionTokens.TryMerge(token, carried.Token, out var merged))
            {
                return new SessionProgress(token, _ownerId);
            }

            // A token that is only the carried one still belongs to the container that it was carried from.
            return new SessionProgress(merged, _ownerId ?? (string.IsNullOrEmpty(token) ? carried.OwnerId : null));
        }
    }

    /// <summary>
    /// Forgets the progress of a container that was deleted.
    /// </summary>
    /// <param name="request">The deletion. The container whose ID was known when it began no longer exists, whether
    /// or not it is the one that this request deleted.</param>
    /// <param name="ownerId">The ID in the response, if it has one.</param>
    public void Retire(PreparedRequest request, string? ownerId)
    {
        lock (_lock)
        {
            // A response to a deletion can arrive after the first response from the container's replacement.
            var isCurrent = _ownerId == request.OwnerId || (ownerId is not null && _ownerId == ownerId);

            foreach (var retired in new[] { request.OwnerId, ownerId })
            {
                if (retired is not null)
                {
                    _ = _retiredOwners.Add(retired);
                }
            }

            if (isCurrent)
            {
                _ownerId = null;
                _ownerChanges++;
                _token = null;
                _sdkSessionOnly = false;
            }
        }
    }

    /// <summary>
    /// Adds a response's progress. Returns false if the response came from another container than the current one, or
    /// from one that cannot be identified.
    /// </summary>
    private bool TryAdvance(PreparedRequest request, SessionProgress received)
    {
        var ownerId = received.OwnerId ?? request.OwnerId;

        if (ownerId is null)
        {
            if (_ownerId is not null && !string.IsNullOrEmpty(received.Token))
            {
                // The request began before any owner was known. The SDK can tell which container answered, and
                // this class cannot.
                LeaveToSdk();
                return false;
            }
        }
        else if (_retiredOwners.Contains(ownerId))
        {
            return false;
        }
        else if (_ownerId != ownerId)
        {
            if (_ownerChanges != request.OwnerChanges)
            {
                // Two containers answered requests that ran at the same time, and either can be the newer one. The
                // next request to begin settles it.
                return false;
            }

            ChangeOwner(ownerId);
        }

        if (_sdkSessionOnly || string.IsNullOrEmpty(received.Token))
        {
            return true;
        }

        if (CosmosSessionTokens.TryMerge(_token, received.Token, out var merged))
        {
            _token = merged;
        }
        else
        {
            // The SDK may know a format that this library does not.
            LeaveToSdk();
        }

        return true;
    }

    private void ChangeOwner(string ownerId)
    {
        if (_ownerId is null)
        {
            // Progress without an owner may belong to this one. The SDK's session may hold it, so do not replace
            // that session with a token that lacks it.
            _sdkSessionOnly |= _token is not null;
        }
        else
        {
            _ = _retiredOwners.Add(_ownerId);
            _sdkSessionOnly = false;
        }

        _ownerId = ownerId;
        _ownerChanges++;
        _token = null;
    }

    private void LeaveToSdk()
    {
        _sdkSessionOnly = true;
        _token = null;
    }

    private bool IsCurrent(string? ownerId)
    {
        if (_ownerId is not null)
        {
            return _ownerId == ownerId;
        }

        // After a deletion, a token without an ID may be from the container that was deleted.
        return ownerId is null ? _ownerChanges == 0 : !_retiredOwners.Contains(ownerId);
    }
}
