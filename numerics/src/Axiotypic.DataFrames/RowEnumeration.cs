// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames;

/// <summary>The position logic that the row and cell enumerators of both frame types share.</summary>
internal static class RowEnumeration
{
    /// <summary>Moves to the next position. At the end, the position is <paramref name="count"/>.</summary>
    public static bool MoveNext(ref int index, int count)
    {
        var next = index + 1;
        if (next < count)
        {
            index = next;
            return true;
        }

        index = count;
        return false;
    }

    /// <summary>Throws before the first position and after the last.</summary>
    public static void ThrowIfInvalid(int index, int count)
    {
        // As an unsigned number, the position before the first is larger than any count.
        if ((uint)index >= (uint)count)
        {
            ThrowInvalid();
        }
    }

    [DoesNotReturn]
    private static void ThrowInvalid()
    {
        throw new InvalidOperationException("Enumeration has not started or has already finished.");
    }
}
