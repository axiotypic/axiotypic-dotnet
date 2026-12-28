// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>One sort key, created by Ascending or Descending on a column reference.</summary>
public sealed class RowSort
{
    internal RowSort(ColumnRef column, MissingPlacement missing, bool descending)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (!Enum.IsDefined(missing))
        {
            throw new ArgumentOutOfRangeException(nameof(missing));
        }

        Column = column;
        _direction = descending ? -1 : 1;
        _missing = missing == MissingPlacement.First ? -1 : 1;
    }

    private readonly int _direction;
    private readonly int _missing;

    internal ColumnRef Column { get; }

    internal int Compare(int left, int right)
    {
        if (left == right)
        {
            return 0;
        }

        if (left < 0 || right < 0)
        {
            return left < 0 ? _missing : -_missing;
        }

        return left < right ? -_direction : _direction;
    }
}
