// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>Intervals that turn a numeric column into ordered categories, such as ages into age bands.</summary>
/// <remarks>
/// <para>The bins hold their edges and names, and no data. Use the same bins on another frame to give the same values the
/// same categories. An instance never changes, so threads can share it.</para>
/// <para>To save bins, store <see cref="Edges"/>, <see cref="Closed"/>, <see cref="HasOpenEnds"/> and
/// <see cref="HoldsWholeNumbers"/>, and any names of your own. Pass them to the method that made the bins.</para>
/// </remarks>
public sealed class NumericBins
{
    // 2¹²⁸, which is one more than the largest UInt128.
    private const double LargestInteger = 340282366920938463463374607431768211456.0;
    private readonly double[] _edges;
    private readonly NaValue<string>[] _names;

    private NumericBins(double[] edges, ClosedSide closed, bool openEnds, bool wholeNumbers, string[] names)
    {
        _edges = edges;
        _names = Array.ConvertAll(names, static name => (NaValue<string>)name);
        Edges = ImmutableArray.Create(edges);
        Closed = closed;
        HasOpenEnds = openEnds;
        HoldsWholeNumbers = wholeNumbers;
        Categories = new ReadOnlyCategorySet<NaValue<string>>(_names, ordered: true);
    }

    /// <summary>Gets the edges in ascending order.</summary>
    public IReadOnlyList<double> Edges { get; }

    /// <summary>Gets the side of each interval whose edge belongs to it.</summary>
    public ClosedSide Closed { get; }

    /// <summary>Gets whether two more bins hold the values below the first edge and above the last.</summary>
    public bool HasOpenEnds { get; }

    /// <summary>Gets whether the bins refuse a value with a fraction, because their names list whole numbers.</summary>
    public bool HoldsWholeNumbers { get; }

    /// <summary>Gets the number of bins, including any open ends.</summary>
    public int Count => _names.Length;

    /// <summary>Gets the names of the bins as ordered categories, from the lowest to the highest.</summary>
    public ReadOnlyCategorySet<NaValue<string>> Categories { get; }

    /// <summary>Makes bins from their edges, with names such as "15 to under 25".</summary>
    /// <param name="edges">Finite numbers in ascending order, without repeats. Give at least two, or one with open ends.</param>
    /// <param name="closed">The side of each interval whose edge belongs to it. This applies to the outer edges too. If the
    /// bins are closed on the left, a value equal to the last edge is outside them.</param>
    /// <param name="openEnds">Whether to add a bin for the values below the first edge and one for the values above the last.
    /// Without them, a value outside the edges is an error.</param>
    /// <exception cref="ArgumentException">There are too few edges, or an edge is not finite or not above the one before.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The side is not a named one.</exception>
    /// <exception cref="ArgumentNullException">The edges are null.</exception>
    public static NumericBins FromEdges(IEnumerable<double> edges, ClosedSide closed, bool openEnds = false)
    {
        ArgumentNullException.ThrowIfNull(edges);
        double[] numbers = [.. edges];
        Validate(numbers, closed, openEnds, nameof(edges));
        var names = Name(numbers, closed, openEnds, closed == ClosedSide.Left
            ? static (lower, upper) => $"{Format(lower)} to under {Format(upper)}"
            : static (lower, upper) => $"over {Format(lower)} to {Format(upper)}");
        return new(numbers, closed, openEnds, wholeNumbers: false, names);
    }

    /// <summary>Makes bins for whole numbers, with names such as "15–24" that list the numbers each bin holds.</summary>
    /// <remarks>These names say nothing about 24.5, so the bins refuse a value with a fraction. For ages in years and months,
    /// use <see cref="FromEdges"/>.</remarks>
    /// <param name="edges">Whole numbers in ascending order, without repeats. Give at least two, or one with open ends.</param>
    /// <param name="closed">The side of each interval whose edge belongs to it. This applies to the outer edges too. If the
    /// bins are closed on the left, a value equal to the last edge is outside them.</param>
    /// <param name="openEnds">Whether to add a bin for the values below the first edge and one for the values above the last.
    /// Without them, a value outside the edges is an error.</param>
    /// <exception cref="ArgumentException">There are too few edges, or an edge is not above the one before.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The side is not a named one.</exception>
    /// <exception cref="ArgumentNullException">The edges are null.</exception>
    public static NumericBins FromWholeNumbers(IEnumerable<int> edges, ClosedSide closed, bool openEnds = false)
    {
        ArgumentNullException.ThrowIfNull(edges);
        double[] numbers = [.. edges.Select(static edge => (double)edge)];
        Validate(numbers, closed, openEnds, nameof(edges));
        var names = Name(numbers, closed, openEnds, closed == ClosedSide.Left
            ? static (lower, upper) => Range(lower, upper - 1)
            : static (lower, upper) => Range(lower + 1, upper));
        return new(numbers, closed, openEnds, wholeNumbers: true, names);

        // A dash between negative numbers would look like another minus sign.
        static string Range(double first, double last) =>
            first == last ? Format(first) : first < 0 ? $"{Format(first)} to {Format(last)}" : $"{Format(first)}–{Format(last)}";
    }

    /// <summary>Returns bins with the same edges and other names, from the lowest bin to the highest.</summary>
    /// <exception cref="ArgumentException">There is not one name for each bin, or a name is blank or repeated.</exception>
    /// <exception cref="ArgumentNullException">The names are null.</exception>
    public NumericBins WithNames(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length != Count)
        {
            throw new ArgumentException($"There are {Count} bins and {names.Length} names. Give one name for each bin.", nameof(names));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
            {
                throw new ArgumentException(
                    $"The name '{MessageText.Describe(name)}' is blank or repeated. Each bin needs a name of its own.", nameof(names));
            }
        }

        return new(_edges, Closed, HasOpenEnds, HoldsWholeNumbers, names);
    }

    /// <summary>Gives each present value its category. A missing value stays missing.</summary>
    /// <exception cref="InvalidOperationException">A value is outside the edges, or has a fraction that the names cannot
    /// describe.</exception>
    internal ReadOnlySeries<NaValue<string>> Apply<T>(ReadOnlySpan<T> values, string source, string name)
        where T : struct, INumberBase<T>
    {
        var positions = new Positions<T>(_edges, Closed);
        var result = new NaValue<string>[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (!CategorySet.IsMissing(values[i]))
            {
                result[i] = _names[Find(positions, values[i], source, i)];
            }
        }

        return Categorize(result, name);
    }

    /// <inheritdoc cref="Apply{T}(ReadOnlySpan{T}, string, string)"/>
    internal ReadOnlySeries<NaValue<string>> Apply(ReadOnlySpan<NaValue<decimal>> values, string source, string name)
    {
        var positions = new Positions<decimal>(_edges, Closed);
        var result = new NaValue<string>[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i].HasValue)
            {
                result[i] = _names[Find(positions, values[i].Value, source, i)];
            }
        }

        return Categorize(result, name);
    }

    /// <summary>Gets whether a present value belongs below an edge.</summary>
    internal static bool IsBelow<T>(T value, double edge, ClosedSide closed)
        where T : struct, INumberBase<T> => new Positions<T>([edge], closed).CountPassed(value) == 0;

    // The names of these bins are the only values, so there is nothing to check against the categories.
    private ReadOnlySeries<NaValue<string>> Categorize(NaValue<string>[] values, string name) =>
        new(values, name, Categories, null, skipCategoryValidation: true);

    private int Find<T>(in Positions<T> positions, T value, string source, int row)
        where T : struct, INumberBase<T>
    {
        if (HoldsWholeNumbers && !T.IsInteger(value))
        {
            throw new InvalidOperationException(
                $"Row {row} of column '{MessageText.Describe(source)}' holds {MessageText.Describe(value)}, and these bins are for "
                + "whole numbers. Make them with FromEdges to use values with a fraction.");
        }

        // A value that has passed every edge, or none, is outside bins that have no open ends.
        var passed = positions.CountPassed(value);
        var index = HasOpenEnds ? passed : passed == _edges.Length ? -1 : passed - 1;
        return index >= 0
            ? index
            : throw new InvalidOperationException(
                $"Row {row} of column '{MessageText.Describe(source)}' holds {MessageText.Describe(value)}, which is outside the bins. "
                + $"They go from {Format(_edges[0])} to {Format(_edges[^1])} and are closed on the {(Closed == ClosedSide.Left ? "left" : "right")}. "
                + "Use open ends to keep such values.");
    }

    private static void Validate(ReadOnlySpan<double> edges, ClosedSide closed, bool openEnds, string parameter)
    {
        if (!Enum.IsDefined(closed))
        {
            throw new ArgumentOutOfRangeException(nameof(closed));
        }

        if (edges.Length < (openEnds ? 1 : 2))
        {
            throw new ArgumentException(
                openEnds ? "Bins with open ends need at least one edge." : "Bins need at least two edges.", parameter);
        }

        for (var i = 0; i < edges.Length; i++)
        {
            if (!double.IsFinite(edges[i]) || (i > 0 && edges[i] <= edges[i - 1]))
            {
                throw new ArgumentException(
                    $"Edge {i} is {Format(edges[i])}. Each edge must be finite and above the one before.", parameter);
            }
        }
    }

    private static string[] Name(ReadOnlySpan<double> edges, ClosedSide closed, bool openEnds, Func<double, double, string> between)
    {
        var names = new List<string>(edges.Length + 1);
        if (openEnds)
        {
            names.Add(closed == ClosedSide.Left ? $"below {Format(edges[0])}" : $"{Format(edges[0])} and below");
        }

        for (var i = 1; i < edges.Length; i++)
        {
            names.Add(between(edges[i - 1], edges[i]));
        }

        if (openEnds)
        {
            names.Add(closed == ClosedSide.Left ? $"{Format(edges[^1])} and over" : $"over {Format(edges[^1])}");
        }

        return [.. names];
    }

    // A whole number shows all its digits, because the shortest digits above 2⁵³ can belong to another whole number. Above
    // 2¹²⁸, past every integer type of a series, they would only be long. The shortest digits still keep the names apart.
    private static string Format(double edge) => double.IsInteger(edge) && Math.Abs(edge) <= LargestInteger
        ? new BigInteger(edge).ToString(CultureInfo.InvariantCulture)
        : edge.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Counts the edges that a value of one type passes, without rounding across an edge.</summary>
    private readonly struct Positions<T>
        where T : struct, INumberBase<T>
    {
        // 2⁹⁶, which is one more than the largest decimal.
        private const double DecimalLimit = 79228162514264337593543950336.0;
        private readonly double[] _edges;
        private readonly ClosedSide _closed;

        // Decimal edges are compared as decimals. An edge above their range is left out, and one below it only counts.
        // Excess is the sign of what the edge had before it was rounded to a decimal.
        private readonly (decimal Number, int Excess)[]? _decimals;
        private readonly int _below;

        public Positions(double[] edges, ClosedSide closed)
        {
            _edges = edges;
            _closed = closed;
            if (typeof(T) != typeof(decimal))
            {
                return;
            }

            var decimals = new List<(decimal, int)>(edges.Length);
            foreach (var edge in edges)
            {
                if (!double.IsInteger(edge))
                {
                    // The caller wrote 0.1, not the double nearest to it, so take the edge from its shortest digits.
                    var digits = Format(edge);
                    var number = decimal.Parse(digits, NumberStyles.Float, CultureInfo.InvariantCulture);
                    decimals.Add((number, CompareDigits(digits, number)));
                }
                else if (Math.Abs(edge) < DecimalLimit)
                {
                    decimals.Add(((decimal)new BigInteger(edge), 0));
                }
                else if (edge < 0)
                {
                    _below++;
                }
            }

            _decimals = [.. decimals];
        }

        // A value passes an edge that it equals only if the bins are closed on the left.
        public int CountPassed(T value)
        {
            if (_decimals is not null)
            {
                var number = decimal.CreateChecked(value);
                var low = 0;
                var high = _decimals.Length;
                while (low < high)
                {
                    var middle = (low + high) >>> 1;
                    var (edge, excess) = _decimals[middle];
                    var difference = number.CompareTo(edge);
                    if (Passes(difference == 0 ? -excess : difference))
                    {
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle;
                    }
                }

                return _below + low;
            }

            // Rounding keeps the order, so only a value that rounds to the edge itself needs an exact comparison.
            var rounded = NumericsNumberHelper.ConvertInputChecked<T, double>(value);
            var index = Array.BinarySearch(_edges, rounded);
            if (index < 0)
            {
                return ~index;
            }

            var order = NumericsNumberHelper.ConvertsExactlyToDouble<T>()
                ? 0
                : BigInteger.CreateChecked(value).CompareTo(new BigInteger(rounded));
            return Passes(order) ? index + 1 : index;
        }

        private bool Passes(int order) => _closed == ClosedSide.Left ? order >= 0 : order > 0;

        // Compares digits such as 1.5E-30 with the decimal that they round to.
        private static int CompareDigits(string digits, decimal rounded)
        {
            var end = digits.IndexOf('E', StringComparison.Ordinal);
            var exponent = end < 0 ? 0 : int.Parse(digits.AsSpan(end + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            var mantissa = end < 0 ? digits : digits[..end];
            var point = mantissa.IndexOf('.', StringComparison.Ordinal);
            if (point >= 0)
            {
                exponent -= mantissa.Length - point - 1;
                mantissa = mantissa.Remove(point, 1);
            }

            // A decimal has room for 28 decimals. An edge has at most 17 digits, so one with more decimals than that is below
            // 10⁻¹¹ and the product below is a whole number that fits.
            const int Places = 28;
            return exponent >= -Places
                ? 0
                : BigInteger.Parse(mantissa, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)
                    .CompareTo(new BigInteger(rounded * 1e28m) * BigInteger.Pow(10, -exponent - Places));
        }
    }
}
