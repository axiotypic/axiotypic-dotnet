// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the supplied bounds and labels the band with their meaning, level and coverage.</summary>
    /// <exception cref="ArgumentNullException">An array or the interval is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Band<TPosition, T>(TPosition[] positions, T[] lower, T[] upper, BandInterval interval)
        where TPosition : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(interval);
        return Ranges(MarkKind.Band, positions, lower, upper, caps: false, interval);
    }

    /// <summary>Labels a band of supplied bounds. Missing rows break the band and leave its stated level unchanged.</summary>
    /// <exception cref="ArgumentNullException">A column or the interval is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Band<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper, BandInterval interval)
        where TPosition : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(interval);
        return Ranges(MarkKind.Band, positions, lower, upper, caps: false, interval);
    }

    /// <summary>Copies the arrays and fills the band between lower and upper values at increasing horizontal positions.</summary>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Band<TPosition, T>(TPosition[] positions, T[] lower, T[] upper)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.Band, positions, lower, upper, caps: false);
    }

    /// <summary>Fills between two piecewise linear boundaries. A missing value breaks both boundaries.</summary>
    /// <remarks>
    /// Complete rows must have strictly increasing numeric or UTC positions and a lower value at most equal to the upper value.
    /// A single interval contributes to the limits and table but has no area to fill.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Band<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.Band, positions, lower, upper, caps: false);
    }

    /// <summary>Copies the arrays and draws a horizontal interval per complete row, with optional end caps.</summary>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer RangeX<TPosition, T>(TPosition[] positions, T[] lower, T[] upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.RangeX, positions, lower, upper, caps);
    }

    /// <summary>Draws a horizontal interval per complete row. Caps mark the visible endpoints. Reversed intervals fail preparation.</summary>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer RangeX<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.RangeX, positions, lower, upper, caps);
    }

    /// <summary>Copies the arrays and draws a vertical interval per complete row, with optional end caps.</summary>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer RangeY<TPosition, T>(TPosition[] positions, T[] lower, T[] upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.RangeY, positions, lower, upper, caps);
    }

    /// <summary>Draws a vertical interval per complete row. Caps mark the visible endpoints. Reversed intervals fail preparation.</summary>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer RangeY<TPosition, T>(Column<TPosition> positions, Column<T> lower, Column<T> upper, bool caps)
        where TPosition : notnull
        where T : notnull
    {
        return Ranges(MarkKind.RangeY, positions, lower, upper, caps);
    }

    private static Layer Ranges<TPosition, T>(
        MarkKind kind, TPosition[] positions, T[] lower, T[] upper, bool caps, BandInterval? interval = null)
        where TPosition : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(upper);
        CheckLength(positions.Length, lower.Length, nameof(lower));
        CheckLength(positions.Length, upper.Length, nameof(upper));
        return new(new RangeData<TPosition, T>(kind, Column.Copy(positions), Column.Copy(lower), Column.Copy(upper), caps, interval));
    }

    private static Layer Ranges<TPosition, T>(
        MarkKind kind, Column<TPosition> positions, Column<T> lower, Column<T> upper, bool caps, BandInterval? interval = null)
        where TPosition : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(upper);
        CheckLength(positions.Values.Length, lower.Values.Length, nameof(lower));
        CheckLength(positions.Values.Length, upper.Values.Length, nameof(upper));
        return new(new RangeData<TPosition, T>(kind, positions, lower, upper, caps, interval));
    }
}

internal sealed record RangeData<TPosition, T>(
    MarkKind Kind, Column<TPosition> Positions, Column<T> Lower, Column<T> Upper, bool Caps, BandInterval? Interval) : MarkData
    where TPosition : notnull
    where T : notnull
{
    public override LayerKind LayerKind => Kind switch
    {
        MarkKind.Band => LayerKind.Band,
        MarkKind.RangeX => LayerKind.RangeX,
        _ => LayerKind.RangeY,
    };

    public override bool SupportsStroke => Kind != MarkKind.Band;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Ranges(layer, this);
}
