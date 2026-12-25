// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Turns the values of one axis into positions on the page. Get one from <see cref="PanelLayout"/>.</summary>
/// <remarks>A scale never changes, and threads can share one.</remarks>
public sealed class PlotScale
{
    private readonly PreparedDomain _domain;
    private readonly ExactNumber _width;
    private readonly double _start;
    private readonly double _end;

    // The same limits in each short form that both have. They find the same shares, but far faster.
    private readonly Limits<double>? _doubles;
    private readonly Limits<Int128>? _counts;

    /// <summary>Makes a scale that is linear.</summary>
    /// <param name="domain">The limits.</param>
    /// <param name="start">The position of the start of the domain.</param>
    /// <param name="end">The position of the end. It is the smaller one for an axis that points up or to the left.</param>
    internal PlotScale(PreparedDomain domain, double start, double end)
    {
        _domain = domain;
        _width = domain.End - domain.Start;
        _start = start;
        _end = end;

        var (first, last) = (domain.Start.ToShort(), domain.End.ToShort());
        _doubles = first.Double is { } firstDouble && last.Double is { } lastDouble
            ? new(firstDouble, lastDouble, DoublePair.Subtract(lastDouble, firstDouble))
            : null;
        _counts = first.Trillionths is { } firstCount && last.Trillionths is { } lastCount
            ? new(firstCount, lastCount, DoublePair.FromInteger(lastCount - firstCount))
            : null;
    }

    /// <summary>
    /// Returns the position of a value, in the units of the page. It is a distance from the left edge for the horizontal axis
    /// and from the top edge for the vertical one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The value can have another number type than the axis or the data. How far it is along the axis is calculated without
    /// rounding, then rounded to a double, and so is the position. Two values that are very close can therefore share a
    /// position. If two rows of a layer do, <see cref="PlotLayout.Diagnostics"/> says so. It does not check rows outside the
    /// limits. The two limits are exactly at the two ends of <see cref="PanelLayout.PlotArea"/>.
    /// </para>
    /// <para>
    /// A value outside the limits has a position outside the plot area, or on its edge when it is so close to the limit that the
    /// position rounds to it. A position therefore does not tell whether a point is drawn. Compare the value with the limits.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">A number type that a linear axis takes.</typeparam>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is missing or infinite, or a linear axis does not take its type.
    /// </exception>
    /// <exception cref="OverflowException">The value is so far outside the limits that no double can hold its position.</exception>
    public double ToPosition<T>(T value)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(value);
        if (NumberReader.Find<T>() is not { } reader)
        {
            throw new ArgumentException($"A linear axis takes no {typeof(T).Name} values.", nameof(value));
        }

        if (!T.IsFinite(value))
        {
            throw new ArgumentException("A missing or infinite value has no position.", nameof(value));
        }

        var position = TryToShare(reader.ToShort(value), out var share, out _)
            ? PositionAt(share)
            : ToPosition(reader.ToExact(value));
        return double.IsFinite(position)
            ? position
            : throw new OverflowException("The value is too far outside the limits of the axis to have a position.");
    }

    /// <summary>Returns the value at a position, rounded to the nearest one that the type has.</summary>
    /// <remarks>
    /// <para>
    /// It undoes <see cref="ToPosition{T}"/>, and it rounds only the result. A type such as <see cref="long"/> or
    /// <see cref="decimal"/> can hold a value between two neighboring doubles. A position outside the plot area gives a value
    /// outside the limits.
    /// </para>
    /// <para>
    /// Inside the plot area of a page of up to 100,000 units, the position of the result is within 0.000000001 units of
    /// <paramref name="position"/>. If the values that the type has are further apart than that on the page, it is within half of
    /// the distance between two of them.
    /// </para>
    /// <para>
    /// This is where a position points, and not an observation. Several rows can be close to it, or none.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">A number type that a linear axis takes.</typeparam>
    /// <param name="position">
    /// A distance from the left edge of the page for the horizontal axis, and from the top edge for the vertical one.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not finite.</exception>
    /// <exception cref="ArgumentException">A linear axis does not take the type.</exception>
    /// <exception cref="OverflowException">The value is outside the range of the type.</exception>
    public T ToValue<T>(double position)
        where T : INumber<T>
    {
        if (!double.IsFinite(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "Use a finite position.");
        }

        if (NumberReader.Find<T>() is not { } reader)
        {
            throw new ArgumentException($"A linear axis takes no {typeof(T).Name} values.", nameof(T));
        }

        var start = ExactNumber.FromDouble(_start);
        var share = (ExactNumber.FromDouble(position) - start) / (ExactNumber.FromDouble(_end) - start);
        return reader.Round(_domain.Start + (share * _width));
    }

    /// <summary>
    /// Returns the position, which is infinite or NaN for a value that is too far outside the domain. The marks, the ticks and the
    /// labels all use this.
    /// </summary>
    internal double ToPosition(ExactNumber value)
    {
        return PositionAt(value.ToShare(_domain.Start, _width));
    }

    /// <summary>Returns the position of a share of the domain, counted from its start.</summary>
    internal double PositionAt(double share)
    {
        // Measure from the nearer end. Both ends are then exact, however long the axis is.
        var length = _end - _start;
        return share <= 0.5 ? _start + (share * length) : _end - ((1 - share) * length);
    }

    /// <summary>Finds the position of a row whose value is inside the domain. One on a limit is inside.</summary>
    /// <returns>
    /// Zero when the value is inside, -1 when it is before the start and 1 when it is after the end. Only a value that is inside
    /// has a position.
    /// </returns>
    internal int Place(PreparedColumn column, int row, out double position)
    {
        if (TryToShare(column.ReadShort(row), out var share, out var side))
        {
            position = PositionAt(share);
            return side;
        }

        var value = column.ReadExact(row);
        side = SideOf(value);
        position = side == 0 ? ToPosition(value) : 0;
        return side;
    }

    /// <summary>
    /// Finds the same share as <see cref="ExactNumber.ToShare"/>, and the side as <see cref="Place"/> does, without exact
    /// arithmetic. It returns false when it cannot.
    /// </summary>
    internal bool TryToShare(ShortNumber value, out double share, out int side)
    {
        if (_doubles is { } doubles && value.Double is { } number)
        {
            side = doubles.SideOf(number);
            return DoublePair.Subtract(number, doubles.Start).TryDivide(doubles.Width, out share);
        }

        if (_counts is { } counts && value.Trillionths is { } count)
        {
            side = counts.SideOf(count);
            return DoublePair.FromInteger(count - counts.Start).TryDivide(counts.Width, out share);
        }

        (share, side) = (0, 0);
        return false;
    }

    /// <summary>Narrows the part of a line that is inside the domain.</summary>
    /// <param name="from">The value at the start of the line.</param>
    /// <param name="to">The value at the end of the line.</param>
    /// <param name="start">Where the part starts, as a share of the line. It can only grow.</param>
    /// <param name="end">Where the part ends. It can only shrink.</param>
    /// <returns>False when nothing is left.</returns>
    internal bool TryNarrow(ExactNumber from, ExactNumber to, ref ExactNumber start, ref ExactNumber end)
    {
        var change = to - from;
        if (change.IsZero)
        {
            return SideOf(from) == 0;
        }

        var (enter, leave) = ((_domain.Start - from) / change, (_domain.End - from) / change);
        if (change.Sign < 0)
        {
            (enter, leave) = (leave, enter);
        }

        start = enter.CompareTo(start) > 0 ? enter : start;
        end = leave.CompareTo(end) < 0 ? leave : end;
        return start.CompareTo(end) <= 0;
    }

    private int SideOf(ExactNumber value)
    {
        return value.CompareTo(_domain.Start) < 0 ? -1 : value.CompareTo(_domain.End) > 0 ? 1 : 0;
    }

    private readonly record struct Limits<T>(T Start, T End, DoublePair Width)
        where T : INumber<T>
    {
        public int SideOf(T value)
        {
            return value < Start ? -1 : value > End ? 1 : 0;
        }
    }
}
