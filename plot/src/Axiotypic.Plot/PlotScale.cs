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
    private readonly double _origin;
    private readonly double _length;

    /// <summary>Makes a scale that is linear.</summary>
    /// <param name="domain">The limits.</param>
    /// <param name="origin">The position of the start of the domain.</param>
    /// <param name="length">The distance on the page to the end. It is negative for an axis that points up or to the left.</param>
    internal PlotScale(PreparedDomain domain, double origin, double length)
    {
        _domain = domain;
        _width = domain.End - domain.Start;
        _origin = origin;
        _length = length;
    }

    /// <summary>
    /// Returns the position of a value, in the units of the page. It is a distance from the left edge for the horizontal axis
    /// and from the top edge for the vertical one.
    /// </summary>
    /// <remarks>
    /// The value can have another number type than the axis or the data. How far it is along the axis is calculated without
    /// rounding, then rounded to a double, and so is the position. Two values that are very close can therefore share a
    /// position. If two rows of a layer do, <see cref="PlotLayout.Diagnostics"/> says so. A value outside the limits has a position outside the plot area.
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

        var position = ToPosition(reader.ToExact(value));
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

        var share = (ExactNumber.FromDouble(position) - ExactNumber.FromDouble(_origin)) / ExactNumber.FromDouble(_length);
        return reader.Round(_domain.Start + (share * _width));
    }

    /// <summary>Returns the position, which is infinite or NaN for a value that is too far outside the domain.</summary>
    internal double ToPosition(ExactNumber value)
    {
        return _origin + (value.ToShare(_domain.Start, _width) * _length);
    }

    internal bool Contains(ExactNumber value)
    {
        return _domain.Start.CompareTo(value) <= 0 && value.CompareTo(_domain.End) <= 0;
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
            return Contains(from);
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
}
