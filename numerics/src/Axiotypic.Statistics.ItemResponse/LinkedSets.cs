// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Sorts a number of things into sets, where two things that are linked belong to the same set.</summary>
internal sealed class LinkedSets
{
    // Each thing points to another in its set, or to itself.
    private readonly int[] _next;

    internal LinkedSets(int count)
    {
        _next = new int[count];
        for (var i = 0; i < count; i++)
        {
            _next[i] = i;
        }

        Count = count;
    }

    /// <summary>The number of sets.</summary>
    internal int Count { get; private set; }

    internal void Link(int left, int right)
    {
        var (first, last) = (Find(left), Find(right));
        if (first != last)
        {
            _next[last] = first;
            Count--;
        }
    }

    internal void LinkAll()
    {
        for (var i = 1; i < _next.Length; i++)
        {
            Link(0, i);
        }
    }

    /// <summary>Gets one member of a set, which is the same for every member until the next link.</summary>
    internal int Find(int member)
    {
        while (_next[member] != member)
        {
            _next[member] = _next[_next[member]];
            member = _next[member];
        }

        return member;
    }
}
