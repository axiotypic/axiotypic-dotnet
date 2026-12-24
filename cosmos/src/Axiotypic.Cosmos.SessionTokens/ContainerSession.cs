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

    /// <summary>
    /// Returns the token to send for a request, or null to leave the request to the SDK's session. Also returns
    /// the container's ID at that moment, for a response that has none.
    /// </summary>
    public SessionProgress Prepare(SessionProgress carried)
    {
        lock (_lock)
        {
            if (string.IsNullOrEmpty(carried.Token))
            {
                return new SessionProgress(null, _ownerId);
            }

            var token = !_sdkSessionOnly
                && IsCurrent(carried.OwnerId)
                && CosmosSessionTokens.TryMerge(_token, carried.Token, out var merged)
                    ? merged
                    : null;

            return new SessionProgress(token, _ownerId);
        }
    }

    /// <summary>
    /// Records a response. Returns the progress to give to the caller, and whether the response's own token
    /// belongs to an earlier container or to one that cannot be identified.
    /// </summary>
    public (SessionProgress Progress, bool IsStale) Record(SessionProgress received, SessionProgress carried)
    {
        lock (_lock)
        {
            var isStale = !TryAdvance(received);
            var token = _token;

            if (token is not null
                && IsCurrent(carried.OwnerId)
                && CosmosSessionTokens.TryMerge(token, carried.Token, out var merged))
            {
                token = merged;
            }

            return (new SessionProgress(token, _ownerId), isStale);
        }
    }

    /// <summary>
    /// Forgets the progress of a container that was deleted.
    /// </summary>
    public void Retire(string? ownerId)
    {
        lock (_lock)
        {
            if (ownerId is not null)
            {
                _ = _retiredOwners.Add(ownerId);
            }

            // A response to a deletion can arrive after the first response from the container's replacement.
            if (_ownerId == ownerId)
            {
                _ownerId = null;
                _token = null;
                _sdkSessionOnly = false;
            }
        }
    }

    private bool TryAdvance(SessionProgress received)
    {
        if (string.IsNullOrEmpty(received.OwnerId))
        {
            if (_ownerId is not null)
            {
                // The request began before any owner was known. The SDK can tell which container answered, and
                // this class cannot.
                LeaveToSdk();
                return false;
            }
        }
        else if (_retiredOwners.Contains(received.OwnerId))
        {
            return false;
        }
        else if (_ownerId != received.OwnerId)
        {
            ChangeOwner(received.OwnerId);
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
        _token = null;
    }

    private void LeaveToSdk()
    {
        _sdkSessionOnly = true;
        _token = null;
    }

    private bool IsCurrent(string? ownerId)
    {
        return _ownerId is null
            ? ownerId is null || !_retiredOwners.Contains(ownerId)
            : _ownerId == ownerId;
    }
}
