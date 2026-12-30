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
        var positions = new Positions<T>(this);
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
        var positions = new Positions<decimal>(this);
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

    /// <summary>Counts the values in each bin. The values must be present, and the ends must be open.</summary>
    internal int[] CountValues<T>(ReadOnlySpan<T> values)
        where T : struct, INumberBase<T>
    {
        var positions = new Positions<T>(this);
        var counts = new int[Count];
        foreach (var value in values)
        {
            counts[positions.IndexOf(value)]++;
        }

        return counts;
    }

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

        var index = positions.IndexOf(value);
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

    // Adding zero turns negative zero into zero. The shortest digits that identify an edge keep the names apart.
    private static string Format(double edge) => (edge + 0.0).ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Finds the bin of a value of one type without rounding across an edge.</summary>
    private readonly struct Positions<T>
        where T : struct, INumberBase<T>
    {
        private readonly NumericBins _bins;

        // Decimal edges are compared as decimals. An edge above their range is left out, and one below it only counts.
        private readonly decimal[]? _decimals;
        private readonly int _below;

        public Positions(NumericBins bins)
        {
            _bins = bins;
            if (typeof(T) != typeof(decimal))
            {
                return;
            }

            // The caller wrote 0.1, not the double nearest to it, so take the edge from its shortest digits.
            var decimals = new List<decimal>(bins._edges.Length);
            foreach (var edge in bins._edges)
            {
                if (decimal.TryParse(Format(edge), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                {
                    decimals.Add(number);
                }
                else if (edge < 0)
                {
                    _below++;
                }
            }

            _decimals = [.. decimals];
        }

        /// <summary>Gets the position of the bin that holds a present value, or -1 if the value is outside the edges.</summary>
        public int IndexOf(T value)
        {
            var passed = CountPassed(value);
            return _bins.HasOpenEnds ? passed : passed == _bins._edges.Length ? -1 : passed - 1;
        }

        // A value passes an edge that it equals only if the bins are closed on the left.
        private int CountPassed(T value)
        {
            if (_decimals is not null)
            {
                var number = decimal.CreateChecked(value);
                var low = 0;
                var high = _decimals.Length;
                while (low < high)
                {
                    var middle = (low + high) >>> 1;
                    if (Passes(number.CompareTo(_decimals[middle])))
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
            var index = Array.BinarySearch(_bins._edges, rounded);
            if (index < 0)
            {
                return ~index;
            }

            var order = NumericsNumberHelper.ConvertsExactlyToDouble<T>()
                ? 0
                : BigInteger.CreateChecked(value).CompareTo(new BigInteger(rounded));
            return Passes(order) ? index + 1 : index;
        }

        private bool Passes(int order) => _bins.Closed == ClosedSide.Left ? order >= 0 : order > 0;
    }
}
