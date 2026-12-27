// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the arrays and draws a horizontal interval per complete row, with optional end caps.</summary>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer RangeX<TPosition, T>(TPosition[] positions, T[] lower, T[] upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return RangeX(Column.Copy(positions), Column.Copy(lower), Column.Copy(upper), caps);
    }

    /// <summary>Draws a horizontal interval per complete row. Caps mark the visible endpoints. Reversed intervals fail preparation.</summary>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer RangeX<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.RangeX, positions, lower, upper, caps);
    }

    /// <summary>Copies the arrays and draws a vertical interval per complete row, with optional end caps.</summary>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer RangeY<TPosition, T>(TPosition[] positions, T[] lower, T[] upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return RangeY(Column.Copy(positions), Column.Copy(lower), Column.Copy(upper), caps);
    }

    /// <summary>Draws a vertical interval per complete row. Caps mark the visible endpoints. Reversed intervals fail preparation.</summary>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer RangeY<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.RangeY, positions, lower, upper, caps);
    }

    private static Layer Ranges<TPosition, T>(MarkKind kind, Column<TPosition> positions, Column<T> lower, Column<T> upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(upper);
        if (positions.Values.Length != lower.Values.Length || positions.Values.Length != upper.Values.Length)
        {
            throw new ArgumentException("Supply a position and two endpoints for each interval.");
        }

        return new(new RangeData<TPosition, T>(kind, positions, lower, upper, caps));
    }
}

internal sealed record RangeData<TPosition, T>(
    MarkKind Kind, Column<TPosition> Positions, Column<T> Lower, Column<T> Upper, bool Caps) : MarkData
    where TPosition : notnull
    where T : notnull
{
    public override bool SupportsLineWidth => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Ranges(layer, this);
}
