// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// The progress that one client has seen in one container. The container can be deleted and created again with
/// the same name while requests are in progress, so progress belongs to the container's ID, its owner.
/// </summary>
internal sealed class ContainerSession
{
    // A container is rarely created again with the same name, and only late responses need the older IDs.
    private const int MaxRetiredOwners = 100;

    private readonly Lock _lock = new();
    private readonly RecentIds _retiredOwners = new(MaxRetiredOwners);

    private string? _token;
    private string? _ownerId;

    // Progress from responses that had no ID, and whose requests began before any ID was known. Cosmos sends no ID
    // when an item is not found. The progress may belong to this container or to an earlier one with the same name.
    // The SDK's session may hold it, so no token is sent until this container's own progress includes it.
    private string? _unattributedToken;

    // Set when the SDK's session may hold progress that this one cannot represent. A token would replace the
    // SDK's session, so none is sent until the container has a new owner.
    private bool _sdkSessionOnly;

    private int _ownerChanges;

    // Requests that began with this session and have not ended.
    private int _requests;

    private bool _isQueuedForRemoval;
    private bool _isRemoved;

    /// <summary>
    /// Decides what to send for a request. Call <see cref="End"/> when the request ends. Returns false if the session
    /// was removed.
    /// </summary>
    public bool TryBegin(SessionProgress carried, out PreparedRequest request)
    {
        lock (_lock)
        {
            if (_isRemoved)
            {
                request = default;
                return false;
            }

            _requests++;

            var token = !string.IsNullOrEmpty(carried.Token)
                && !_sdkSessionOnly
                && _unattributedToken is null
                && IsCurrent(carried.OwnerId)
                && CosmosSessionTokens.TryMerge(_token, carried.Token, out var merged)
                    ? merged
                    : null;

            request = new PreparedRequest(token, _ownerId, _ownerChanges);
            return true;
        }
    }

    public void End()
    {
        lock (_lock)
        {
            _requests--;
        }
    }

    /// <summary>
    /// Records a response, and gets the progress to give to the caller, which includes the ranges that the request
    /// carried. Returns false if the session was removed.
    /// </summary>
    public bool TryRecord(
        PreparedRequest request,
        SessionProgress received,
        SessionProgress carried,
        out SessionProgress progress)
    {
        lock (_lock)
        {
            if (_isRemoved)
            {
                progress = default;
                return false;
            }

            // If the SDK's session is in charge, the response has the only token there is.
            var token = TryAdvance(request, received) ? _token ?? received.Token : _token;

            if (string.IsNullOrEmpty(carried.Token)
                || !IsCurrent(carried.OwnerId)
                || !CosmosSessionTokens.TryMerge(token, carried.Token, out var merged))
            {
                progress = new SessionProgress(token, _ownerId);
                return true;
            }

            // A token that is only the carried one still belongs to the container that it was carried from.
            progress = new SessionProgress(merged, _ownerId ?? (string.IsNullOrEmpty(token) ? carried.OwnerId : null));
            return true;
        }
    }

    /// <summary>
    /// Forgets the progress of a container that was deleted.
    /// </summary>
    /// <param name="request">The deletion. The container whose ID was known when it began no longer exists, whether
    /// or not it is the one that this request deleted.</param>
    /// <param name="ownerId">The ID in the response, if it has one.</param>
    /// <returns>True if the caller has to queue this session for removal.</returns>
    public bool Retire(PreparedRequest request, string? ownerId)
    {
        lock (_lock)
        {
            // A response to a deletion can arrive after the first response from the container's replacement.
            var isCurrent = _ownerId == request.OwnerId || (ownerId is not null && _ownerId == ownerId);

            foreach (var retired in new[] { request.OwnerId, ownerId })
            {
                if (retired is not null)
                {
                    _retiredOwners.Add(retired);
                }
            }

            if (!isCurrent)
            {
                return false;
            }

            _ownerId = null;
            _ownerChanges++;
            _token = null;
            _unattributedToken = null;
            _sdkSessionOnly = false;

            var isNew = !_isQueuedForRemoval && !_isRemoved;
            _isQueuedForRemoval = true;
            return isNew;
        }
    }

    /// <summary>
    /// Removes the session if its container is still deleted and no request is using it.
    /// </summary>
    /// <returns>True if it was removed, false if it is in use again, or null to try again later.</returns>
    public bool? TryRemove()
    {
        lock (_lock)
        {
            var isDeleted = _ownerId is null && _token is null && !_sdkSessionOnly;

            if (isDeleted && _requests > 0)
            {
                return null;
            }

            _isQueuedForRemoval = false;
            _isRemoved = isDeleted;
            return isDeleted;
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
                AddUnattributed(received.Token);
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
            ForgetUnattributedIfIncluded();
        }
        else
        {
            // The SDK may know a format that this library does not.
            LeaveToSdk();
        }

        return true;
    }

    private void AddUnattributed(string token)
    {
        if (_sdkSessionOnly)
        {
            return;
        }

        if (CosmosSessionTokens.TryMerge(_unattributedToken, token, out var merged))
        {
            _unattributedToken = merged;
            ForgetUnattributedIfIncluded();
        }
        else
        {
            LeaveToSdk();
        }
    }

    private void ForgetUnattributedIfIncluded()
    {
        // Both tokens are results of a merge, so they have the same form, and a merge that adds nothing gives an
        // equal string.
        if (_unattributedToken is not null
            && CosmosSessionTokens.TryMerge(_token, _unattributedToken, out var merged)
            && merged == _token)
        {
            _unattributedToken = null;
        }
    }

    private void ChangeOwner(string ownerId)
    {
        if (_ownerId is null)
        {
            // Progress without an owner may belong to this one.
            _unattributedToken = _token;
        }
        else
        {
            _retiredOwners.Add(_ownerId);
            _unattributedToken = null;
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
        _unattributedToken = null;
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
