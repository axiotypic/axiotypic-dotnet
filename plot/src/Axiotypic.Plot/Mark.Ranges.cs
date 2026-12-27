// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the arrays and fills the band between lower and upper values at increasing horizontal positions.</summary>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Band<TPosition, T>(TPosition[] positions, T[] lower, T[] upper)
        where TPosition : notnull
        where T : notnull
    {
        return Band(Column.Copy(positions), Column.Copy(lower), Column.Copy(upper));
    }

    /// <summary>Fills between two piecewise linear boundaries. A missing value breaks both boundaries.</summary>
    /// <remarks>
    /// Complete rows must have strictly increasing numeric positions and a lower value at most equal to the upper value.
    /// A single interval contributes to the limits and table but has no area to fill.
    /// </remarks>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Band<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.Band, positions, lower, upper, caps: false);
    }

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
    public override bool SupportsLineWidth => Kind != MarkKind.Band;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Ranges(layer, this);
}
