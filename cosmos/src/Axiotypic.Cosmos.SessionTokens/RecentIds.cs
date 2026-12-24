// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// A set of IDs that drops the oldest when it is full.
/// </summary>
internal sealed class RecentIds(int capacity)
{
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();

    public int Count => _ids.Count;

    public void Add(string id)
    {
        if (!_ids.Add(id))
        {
            return;
        }

        _order.Enqueue(id);

        if (_order.Count > capacity)
        {
            _ = _ids.Remove(_order.Dequeue());
        }
    }

    public bool Contains(string id)
    {
        return _ids.Contains(id);
    }
}
