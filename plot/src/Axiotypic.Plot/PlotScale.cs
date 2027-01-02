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
    private readonly NonlinearScale? _nonlinear;
    private readonly bool _utc;
    private readonly ScaleKind _kind;

    // The same limits in each short form that both have. They find the same shares, but far faster.
    private readonly Limits<double>? _doubles;
    private readonly Limits<Int128>? _counts;

    // A margin beside doubles gives limits that no double holds. A pair of doubles still finds nearly every share.
    private readonly NearLimits? _near;

    /// <summary>Makes a scale between two page positions.</summary>
    /// <param name="domain">The limits.</param>
    /// <param name="start">The position of the start of the domain.</param>
    /// <param name="end">The position of the end. It is the smaller one for an axis that points up.</param>
    /// <param name="kind">How to space the values.</param>
    /// <param name="reversed">Whether the axis starts at the right or the top. The positions alone do not show it.</param>
    internal PlotScale(PreparedDomain domain, double start, double end, ScaleKind kind = ScaleKind.Linear, bool reversed = false)
    {
        IsReversed = reversed;
        _domain = domain;
        _width = domain.End - domain.Start;
        _start = start;
        _end = end;
        _kind = kind;
        _utc = kind == ScaleKind.Utc;
        _nonlinear = kind is ScaleKind.Log10 or ScaleKind.SquareRoot ? new(domain, kind) : null;

        var (first, last) = (domain.Start.ToShort(), domain.End.ToShort());
        _doubles = first.Double is { } firstDouble && last.Double is { } lastDouble
            ? new(firstDouble, lastDouble, DoublePair.Subtract(lastDouble, firstDouble))
            : null;
        _counts = first.Trillionths is { } firstCount && last.Trillionths is { } lastCount
            ? new(firstCount, lastCount, DoublePair.FromInteger(lastCount - firstCount))
            : null;
        _near = _nonlinear is null && _doubles is null ? NearLimits.Create(domain, _width) : null;
    }

    /// <summary>Gets the kind of the axis, which says what values it takes.</summary>
    /// <remarks>
    /// An axis that the caller did not choose has the kind that its data gave it. Use <see cref="FromPositionUtc"/> on a UTC axis
    /// and <see cref="FromPosition{T}"/> on every other.
    /// </remarks>
    public AxisKind Kind => _kind switch
    {
        ScaleKind.Log10 => AxisKind.Log10,
        ScaleKind.SquareRoot => AxisKind.SquareRoot,
        ScaleKind.Utc => AxisKind.Utc,
        ScaleKind.Category or ScaleKind.Ordinal => AxisKind.Category,
        _ => AxisKind.Linear,
    };

    /// <summary>Gets whether larger values are further left on the horizontal axis, or further down on the vertical one.</summary>
    /// <remarks>
    /// This is true after <see cref="Axis.Reverse"/>. The exception is the vertical axis of a heat map, which puts its first category
    /// at the top, so there it is true until the axis is reversed. The same holds in every panel that shares that axis, even one
    /// without a heat map.
    /// </remarks>
    public bool IsReversed { get; }

    /// <summary>
    /// Returns the position of a value, in the units of the page. It is a distance from the left edge for the horizontal axis
    /// and from the top edge for the vertical one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The value can have another number type than the axis or the data. A linear scale rounds the fraction of the axis
    /// once to double. Nonlinear scales approximate the logarithm or square root. Two values that are very close can share a
    /// position. The two limits are exactly at the two ends of <see cref="PanelLayout.PlotArea"/>.
    /// </para>
    /// <para>
    /// A value outside the limits has a position outside the plot area, or on its edge when it is so close to the limit that the
    /// position rounds to it. A position therefore does not tell whether a value is inside. Use <see cref="Contains{T}(T)"/>.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">A supported number type, or <see cref="DateTime64"/> on a UTC axis.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="value"/> is missing, infinite or of an unsupported type.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is finite and is either nonpositive on a logarithmic axis or negative on a square-root axis.
    /// </exception>
    /// <exception cref="OverflowException">The value is so far outside the limits that no double can hold its position.</exception>
    public double ToPosition<T>(T value)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_utc)
        {
            return PositionOfInstant(UtcInstant.Ticks(value, nameof(value)));
        }

        var reader = FindReader<T>(nameof(value));
        if (!T.IsFinite(value))
        {
            throw new ArgumentException("A missing or infinite value has no position.", nameof(value));
        }

        double position;
        if (TryToShare(reader.ToShort(value), out var share, out _))
        {
            position = PositionAt(share);
        }
        else
        {
            var exact = reader.ToExact(value);

            // Only this method still has the number that the caller gave.
            position = _nonlinear?.Problem(exact) is { } problem
                ? throw new ArgumentOutOfRangeException(nameof(value), value, problem)
                : ToPosition(exact);
        }

        return double.IsFinite(position)
            ? position
            : throw new OverflowException("The value is too far outside the limits of the axis to have a position.");
    }

    /// <summary>Returns the position of an instant on a UTC axis. Its offset does not change its position.</summary>
    /// <exception cref="InvalidOperationException">The scale is not a UTC axis.</exception>
    public double ToPosition(DateTimeOffset value) => PositionOfInstant(value.UtcTicks);

    /// <summary>Returns the position of a UTC date and time.</summary>
    /// <exception cref="ArgumentException">The date and time has local or unspecified kind.</exception>
    /// <exception cref="InvalidOperationException">The scale is not a UTC axis.</exception>
    public double ToPosition(DateTime value) => PositionOfInstant(UtcInstant.Ticks(value, nameof(value)));

    /// <summary>Says whether a value is within the limits of the axis. A value equal to a limit is inside.</summary>
    /// <remarks>
    /// <para>
    /// The comparison is exact, also where the value shares a page position with one on the other side of a limit. The value can have
    /// another number type than the axis or the data. The limits are those of this layout, so they include any margin, the data of
    /// panels that share the axis and the zoom of a view. The direction of the axis makes no difference.
    /// </para>
    /// <para>
    /// A missing or infinite value is never inside. Nor is a value that the axis could not place, such as zero on a logarithmic
    /// axis. On a category axis the value is a zero-based index in the declared order, or in the order of first appearance when the
    /// data declare none. Each category reaches half a step either side of its index, so the limits of three categories are -0.5
    /// and 2.5.
    /// </para>
    /// <para>
    /// The answer is about this axis alone. It does not say whether a mark is drawn. That can depend on the other axis, on a missing
    /// value in the same row and on the style. A bar or a line can also be partly visible when its own value is outside.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">A supported number type, or <see cref="DateTime64"/> on a UTC axis.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException">The axis takes no values of this type.</exception>
    public bool Contains<T>(T value)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_utc)
        {
            return ContainsInstant(UtcInstant.Ticks(value, nameof(value)));
        }

        var reader = FindReader<T>(nameof(value));
        return T.IsFinite(value) && SideOf(reader, value) == 0;
    }

    /// <summary>Says whether an instant is within the limits of a UTC axis, as <see cref="Contains{T}(T)"/> does for a number.</summary>
    /// <remarks>The offset makes no difference.</remarks>
    /// <exception cref="InvalidOperationException">The scale is not a UTC axis.</exception>
    public bool Contains(DateTimeOffset value) => ContainsInstant(value.UtcTicks);

    /// <summary>Says whether a UTC date and time is within the limits of a UTC axis, as <see cref="Contains{T}(T)"/> does for a number.</summary>
    /// <exception cref="ArgumentException">The date and time has local or unspecified kind.</exception>
    /// <exception cref="InvalidOperationException">The scale is not a UTC axis.</exception>
    public bool Contains(DateTime value) => ContainsInstant(UtcInstant.Ticks(value, nameof(value)));

    /// <summary>Returns the instant at a page position with offset zero, rounded to the nearest 100 ns with ties to even.</summary>
    /// <exception cref="InvalidOperationException">The scale is not a UTC axis.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The position is not finite.</exception>
    /// <exception cref="OverflowException">The position extrapolates outside the supported dates.</exception>
    public DateTimeOffset FromPositionUtc(double position)
    {
        RequireUtc();
        var ticks = (_domain.Start + (PageShare(position) * _width)).RoundToInteger();
        if (ticks.Sign < 0 || ticks > DateTime.MaxValue.Ticks)
        {
            throw new OverflowException("The position maps outside the range of UTC instants.");
        }

        return new((long)ticks, TimeSpan.Zero);
    }

    private static NumberReader<T> FindReader<T>(string parameter)
        where T : INumber<T> =>
        NumberReader.Find<T>() ?? throw new ArgumentException($"A numeric axis takes no {typeof(T).Name} values.", parameter);

    private bool ContainsInstant(long ticks)
    {
        RequireUtc();
        return SideOf(NumberReader.Find<long>()!, ticks) == 0;
    }

    private double PositionOfInstant(long ticks)
    {
        RequireUtc();
        var position = ToPosition(ExactNumber.FromInteger(ticks));
        return double.IsFinite(position)
            ? position
            : throw new OverflowException("The instant is too far outside the limits of the axis to have a position.");
    }

    private void RequireUtc()
    {
        if (!_utc)
        {
            throw new InvalidOperationException("Use a UTC axis for instants.");
        }
    }

    /// <summary>Returns the share of the axis at a position, which is below zero or above one outside the limits.</summary>
    internal double ShareAt(double position) => PageShare(position).ToDouble();

    private ExactNumber PageShare(double position)
    {
        if (!double.IsFinite(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "The position must be a finite number.");
        }

        var origin = ExactNumber.FromDouble(_start);
        return (ExactNumber.FromDouble(position) - origin) / (ExactNumber.FromDouble(_end) - origin);
    }

    /// <summary>Returns the value at a finite page position, extrapolating outside the axis.</summary>
    /// <remarks>
    /// The inverse uses the exact ratio of page distances. Logarithms and square roots use double precision.
    /// Conversion to the requested type rounds to nearest with ties to even. For a linear scale and a double
    /// on a page up to 10,000 units with an axis at least 100 units
    /// long, allow 1e-12 of the domain width plus one rounding of the result for a round trip within the limits.
    /// Category centers have zero-based integer positions in the declared order, or in the order of first appearance.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The position is not finite or would require a negative square root.</exception>
    /// <exception cref="NotSupportedException">There is no conversion to the requested type.</exception>
    /// <exception cref="OverflowException">
    /// The result is out of range or the position is more than 1,024 decades beyond a logarithmic limit.
    /// </exception>
    public T FromPosition<T>(double position)
        where T : INumber<T>
    {
        var share = PageShare(position);
        if (_utc)
        {
            throw new NotSupportedException("Use FromPositionUtc to read an instant.");
        }

        var reader = NumberReader.Find<T>() ?? throw new NotSupportedException($"No scale conversion to {typeof(T).Name}.");
        if (share.Sign < 0 && _nonlinear is { IsSquareRoot: true })
        {
            // Compare in page units. Converting the rounded position of zero back to a fraction can
            // otherwise put it just outside the valid branch of the square root.
            var zero = ToPosition(ExactNumber.FromInteger(0));
            if (position == zero)
            {
                return T.Zero;
            }

            if (_start < _end ? position < zero : position > zero)
            {
                throw new ArgumentOutOfRangeException(nameof(position), position, "This position would require a negative square root.");
            }
        }

        var result = reader.FromExact(_nonlinear?.Invert(share) ?? _domain.Start + (share * _width));
        return T.IsFinite(result) ? result : throw new OverflowException("The position maps outside the requested type.");
    }

    /// <summary>Gets the exact limits, even when the axis is reversed.</summary>
    internal PreparedDomain Domain => _domain;

    /// <summary>Gets the limits as <see cref="ToCut"/> returns them.</summary>
    internal (ExactNumber Start, ExactNumber End) CutLimits =>
        _nonlinear is null ? (_domain.Start, _domain.End) : (ExactNumber.FromInteger(0), ExactNumber.FromInteger(1));

    /// <summary>Gets the position of zero, or null when the limits exclude it.</summary>
    internal double? ZeroPosition =>
        _domain.Start.Sign <= 0 && _domain.End.Sign >= 0 ? ToPosition(ExactNumber.FromInteger(0)) : null;

    /// <summary>Returns the position, which is infinite or NaN for a value that is too far outside the domain.</summary>
    internal double ToPosition(ExactNumber value)
    {
        return PositionAt(_nonlinear?.Share(value) ?? value.ToShare(_domain.Start, _width));
    }

    /// <summary>Returns the coordinate in which to cut a line or the edge of a band at the limits.</summary>
    /// <remarks>
    /// The mark is straight on the page, so the coordinate must be in proportion to the position. On a nonlinear axis it is the
    /// share of the axis. Cutting in data units there would change the slope of the part that is left. On every other axis it is the
    /// value itself, which is not rounded.
    /// </remarks>
    internal ExactNumber ToCut(ExactNumber value) => _nonlinear?.CutShare(value) ?? value;

    /// <summary>Returns the position of a coordinate from <see cref="ToCut"/>.</summary>
    internal double PositionOfCut(ExactNumber coordinate) =>
        PositionAt(_nonlinear is null ? coordinate.ToShare(_domain.Start, _width) : coordinate.ToDouble());

    /// <summary>Returns the position of a share of the axis. The marks, the ticks and the labels all use this.</summary>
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

        return PlaceExact(column.ReadExact(row), out position);
    }

    /// <summary>Finds the position and the side of a finite number, in the same way.</summary>
    internal int PlaceNumber(double value, out double position)
    {
        var reader = NumberReader.Find<double>()!;
        if (TryToShare(reader.ToShort(value), out var share, out var side))
        {
            position = PositionAt(share);
            return side;
        }

        return PlaceExact(reader.ToExact(value), out position);
    }

    private int PlaceExact(ExactNumber value, out double position)
    {
        var side = SideOf(value);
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
            return _nonlinear is null
                ? DoublePair.Subtract(number, doubles.Start).TryDivide(doubles.Width, out share)
                : _nonlinear.TryShare(number, out share);
        }

        if (_nonlinear is null && _counts is { } counts && value.Trillionths is { } count)
        {
            side = counts.SideOf(count);
            return DoublePair.FromInteger(count - counts.Start).TryDivide(counts.Width, out share);
        }

        if (_near is { } near && value.Double is { } real)
        {
            side = near.SideOf(real);
            return DoublePair.SubtractNearest(real, near.Origin, out var uncertainty).TryDivide(near.Width, uncertainty, out share);
        }

        (share, side) = (0, 0);
        return false;
    }

    /// <summary>Narrows the part of a line that is inside the domain.</summary>
    /// <param name="from">The start of the line, as <see cref="ToCut"/> returns it.</param>
    /// <param name="to">The end of the line, in the same form.</param>
    /// <param name="start">Where the part starts, as a share of the line. It can only grow.</param>
    /// <param name="end">Where the part ends. It can only shrink.</param>
    /// <returns>False when nothing is left.</returns>
    internal bool TryNarrow(ExactNumber from, ExactNumber to, ref ExactNumber start, ref ExactNumber end)
    {
        var (first, last) = CutLimits;
        var change = to - from;
        if (change.IsZero)
        {
            return from.CompareTo(first) >= 0 && from.CompareTo(last) <= 0;
        }

        var (enter, leave) = ((first - from) / change, (last - from) / change);
        if (change.Sign < 0)
        {
            (enter, leave) = (leave, enter);
        }

        start = enter.CompareTo(start) > 0 ? enter : start;
        end = leave.CompareTo(end) < 0 ? leave : end;
        return start.CompareTo(end) <= 0;
    }

    internal double Clamped(ExactNumber value)
    {
        return SideOf(value) switch
        {
            -1 => _start,
            1 => _end,
            _ => ToPosition(value),
        };
    }

    /// <summary>Says whether the part of an interval that is inside the limits is long enough to draw.</summary>
    /// <remarks>
    /// The answer does not depend on the page, so the painter and a search without a layout agree. An interval of a billionth of the
    /// axis is far too small to see, and still has two different ends on a page of any usual size. An interval that a limit cuts needs
    /// more. It can end at the float 0.6, which is about 0.60000002, and so reach past a limit of 0.6 that it only touches.
    /// </remarks>
    internal bool HasVisibleLength(ExactNumber from, ExactNumber to)
    {
        var isCut = SideOf(from) != 0 || SideOf(to) != 0;
        return Math.Abs(ClampedShare(to) - ClampedShare(from)) > (isCut ? 1e-5 : 1e-9);

        double ClampedShare(ExactNumber value) => SideOf(value) switch
        {
            -1 => 0,
            1 => 1,
            _ => _nonlinear?.Share(value) ?? value.ToShare(_domain.Start, _width),
        };
    }

    /// <summary>Finds the side of a finite number with the comparisons of <see cref="TryToShare"/>, but without its share.</summary>
    /// <remarks>
    /// The share can need a logarithm, or exact arithmetic when it is hard to round. The side needs neither when the number and the
    /// limits have a short form in common.
    /// </remarks>
    internal int SideOf<T>(NumberReader<T> reader, T value)
        where T : notnull
    {
        var number = reader.ToShort(value);
        if (number.Double is { } real)
        {
            if (_doubles is { } doubles)
            {
                return doubles.SideOf(real);
            }

            if (_near is { } near)
            {
                return near.SideOf(real);
            }
        }

        return _counts is { } counts && number.Trillionths is { } count ? counts.SideOf(count) : SideOf(reader.ToExact(value));
    }

    private int SideOf(ExactNumber value)
    {
        return value.CompareTo(_domain.Start) < 0 ? -1 : value.CompareTo(_domain.End) > 0 ? 1 : 0;
    }

    /// <summary>Limits that are not both doubles.</summary>
    /// <param name="First">The smallest double inside the limits.</param>
    /// <param name="Last">The largest double inside them.</param>
    /// <param name="Origin">The start, rounded to a pair.</param>
    /// <param name="Width">The width, rounded to a pair.</param>
    private readonly record struct NearLimits(double First, double Last, DoublePair Origin, DoublePair Width)
    {
        public static NearLimits? Create(PreparedDomain domain, ExactNumber width)
        {
            var (first, last) = (domain.Start.ToDouble(), domain.End.ToDouble());
            if (!double.IsFinite(first) || !double.IsFinite(last))
            {
                return null;
            }

            first = ExactNumber.FromDouble(first).CompareTo(domain.Start) < 0 ? Math.BitIncrement(first) : first;
            last = ExactNumber.FromDouble(last).CompareTo(domain.End) > 0 ? Math.BitDecrement(last) : last;
            return new(first, last, DoublePair.FromExact(domain.Start), DoublePair.FromExact(width));
        }

        public int SideOf(double value)
        {
            return value < First ? -1 : value > Last ? 1 : 0;
        }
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
