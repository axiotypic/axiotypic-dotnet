// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>A labeled place on an axis.</summary>
/// <param name="Value">The exact value.</param>
/// <param name="Fraction">How far the value is from the start of the domain, as a share of its width.</param>
/// <param name="Label">The text to show. Two ticks of one axis never have the same text.</param>
internal readonly record struct Tick(ExactNumber Value, double Fraction, string Label);

/// <summary>The distance between two ticks, which is <c>Digits × 10^Exponent</c>. The digits are 1, 2, 25 or 5.</summary>
internal readonly record struct TickStep(int Digits, int Exponent)
{
    public ExactNumber Value => ExactNumber.FromInteger(Digits) * ExactNumber.PowerOfTen(Exponent);

    /// <summary>Finds the smallest step that is not below a positive number.</summary>
    public static TickStep AtLeast(ExactNumber number)
    {
        var step = new TickStep(1, number.FloorLog10());
        while (step.Value.CompareTo(number) < 0)
        {
            step = step.Next();
        }

        return step;
    }

    /// <summary>Finds the smallest whole step at least as large as the requested spacing. Skips 2.5 but allows 25.</summary>
    public static TickStep WholeAtLeast(ExactNumber number)
    {
        var one = ExactNumber.FromInteger(1);
        var step = AtLeast(number.CompareTo(one) < 0 ? one : number);
        return step.IsWhole ? step : step.Next();
    }

    /// <summary>Gets whether every multiple of a step that is at least 1 is a whole number. Of those steps, only 2.5 is not.</summary>
    public bool IsWhole => Exponent >= 0;

    /// <summary>Returns the next larger step. It is at most twice as large.</summary>
    public TickStep Next()
    {
        return Digits switch
        {
            1 => new(2, Exponent),
            2 => new(25, Exponent - 1),
            25 => new(5, Exponent + 1),
            _ => new(1, Exponent + 1),
        };
    }
}

/// <summary>Chooses where numeric ticks go and writes their labels.</summary>
/// <remarks>
/// Linear steps are exact until a tick becomes a fraction of the axis, which is rounded once. Each tick is a whole number
/// times the step, so errors do not add up from one tick to the next.
/// </remarks>
internal static partial class Ticks
{
    // The next step is at most twice as large. A step found for this many intervals is therefore at most a quarter of the
    // domain, and the list below then starts before the largest step that still gives two ticks.
    private const int SparseIntervals = 8;

    // Plain digits up to this length are easy to read. Longer ones use an exponent if that is shorter.
    private const int MaxPlainLength = 10;

    /// <summary>Chooses ticks within the limits. With at least four intervals, the result has at most one more tick than intervals.</summary>
    /// <param name="domain">The limits.</param>
    /// <param name="maxIntervals">The number of intervals that have room.</param>
    /// <param name="kind">How the axis spaces its values.</param>
    /// <param name="wholeNumbers">
    /// Whether every tick must be a whole number. If the limits contain fewer than two, the result has one tick or none.
    /// </param>
    public static ImmutableArray<Tick> Choose(
        PreparedDomain domain, int maxIntervals, ScaleKind kind = ScaleKind.Linear, bool wholeNumbers = false)
    {
        if (kind is ScaleKind.Log10 or ScaleKind.SquareRoot)
        {
            return ChooseNonlinear(domain, maxIntervals, kind, wholeNumbers);
        }

        var step = FirstStep(domain, maxIntervals, wholeNumbers);
        var (first, count) = Find(domain, step);
        return count >= 2 ? Create(domain, step, first, count) : ChooseFewest(domain, wholeNumbers);
    }

    /// <summary>Returns the ticks of the largest step that gives at least two, or every whole number if there are fewer.</summary>
    public static ImmutableArray<Tick> ChooseFewest(PreparedDomain domain, bool wholeNumbers = false)
    {
        return ListSparse(domain, wholeNumbers: wholeNumbers)[0];
    }

    /// <summary>Returns the ticks of each step that gives from two to nine, with the largest step first.</summary>
    /// <remarks>The result is never empty. With fewer than two whole numbers to choose from, its one item holds those.</remarks>
    public static ImmutableArray<ImmutableArray<Tick>> ListSparse(
        PreparedDomain domain, ScaleKind kind = ScaleKind.Linear, bool wholeNumbers = false)
    {
        if (kind is ScaleKind.Log10 or ScaleKind.SquareRoot)
        {
            // Recompute the coarsest step as well. Keeping the outer labels from a denser set
            // can retain decimal places that only its interior values needed.
            var coarse = ChooseNonlinear(domain, 1, kind, wholeNumbers);
            var ticks = ChooseNonlinear(domain, SparseIntervals, kind, wholeNumbers);
            return ticks.Length < 2 ? [ticks] : [coarse, [ticks[0], ticks[^1]], ticks];
        }

        var width = domain.End - domain.Start;
        var found = new List<ImmutableArray<Tick>>();
        for (var step = FirstStep(domain, SparseIntervals, wholeNumbers);
            step.Value.CompareTo(width) <= 0;
            step = step.Next())
        {
            if (wholeNumbers && !step.IsWhole)
            {
                continue;
            }

            var (first, count) = Find(domain, step);
            if (count >= 2)
            {
                found.Add(Create(domain, step, first, count));
            }
        }

        if (found.Count == 0)
        {
            // Limits that are less than 2 apart can contain a single whole number, or none.
            var one = new TickStep(1, 0);
            var (first, count) = Find(domain, one);
            return [Create(domain, one, first, count)];
        }

        found.Reverse();
        return [.. found];
    }

    /// <summary>Writes whole numbers that each stand for that many times ten to a power.</summary>
    public static ImmutableArray<string> Format(ImmutableArray<BigInteger> numbers, int exponent)
    {
        // The same number of decimals in each label makes them easy to compare. The digits can be far fewer than the zeros, so
        // find the length before writing any.
        var plainLength = numbers.Max(number => PlainLength(number, exponent));
        if (plainLength > MaxPlainLength)
        {
            var scientific = ImmutableArray.CreateRange(numbers, number => FormatScientific(number, exponent));
            if (scientific.Max(label => label.Length) < plainLength)
            {
                return scientific;
            }
        }

        return ImmutableArray.CreateRange(numbers, number => FormatPlain(number, exponent));
    }

    private static TickStep FirstStep(PreparedDomain domain, int maxIntervals, bool wholeNumbers)
    {
        var smallest = (domain.End - domain.Start) / ExactNumber.FromInteger(maxIntervals);
        return wholeNumbers ? TickStep.WholeAtLeast(smallest) : TickStep.AtLeast(smallest);
    }

    private static (BigInteger First, int Count) Find(PreparedDomain domain, TickStep step)
    {
        var first = (domain.Start / step.Value).Ceiling();
        return (first, (int)((domain.End / step.Value).Floor() - first) + 1);
    }

    private static ImmutableArray<Tick> Create(PreparedDomain domain, TickStep step, BigInteger first, int count)
    {
        if (count == 0)
        {
            return [];
        }

        var width = domain.End - domain.Start;
        var numbers = ImmutableArray.CreateRange(Enumerable.Range(0, count).Select(i => (first + i) * step.Digits));
        var labels = Format(numbers, step.Exponent);
        var unit = ExactNumber.PowerOfTen(step.Exponent);
        return ImmutableArray.CreateRange(numbers.Select((number, i) =>
        {
            var value = ExactNumber.FromInteger(number) * unit;
            return new Tick(value, value.ToShare(domain.Start, width), labels[i]);
        }));
    }

    private static long PlainLength(BigInteger number, int exponent)
    {
        var sign = number.Sign < 0 ? 1 : 0;
        long digits = Digits(number).Length;
        return sign + (exponent < 0 ? Math.Max(digits, 1L - exponent) + 1 : number.IsZero ? 1 : digits + exponent);
    }

    private static string FormatPlain(BigInteger number, int exponent)
    {
        var sign = number.Sign < 0 ? "-" : "";
        var digits = Digits(number);
        if (exponent >= 0)
        {
            return number.IsZero ? "0" : $"{sign}{digits}{new string('0', exponent)}";
        }

        digits = digits.PadLeft(1 - exponent, '0');
        return $"{sign}{digits[..^-exponent]}.{digits[^-exponent..]}";
    }

    private static string FormatScientific(BigInteger number, int exponent)
    {
        if (number.IsZero)
        {
            return "0";
        }

        var digits = Digits(number);
        var power = (long)exponent + digits.Length - 1;
        var fraction = digits[1..].TrimEnd('0');
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{(number.Sign < 0 ? "-" : "")}{digits[0]}{(fraction.Length == 0 ? "" : $".{fraction}")}e{power}");
    }

    private static string Digits(BigInteger number)
    {
        return BigInteger.Abs(number).ToString(CultureInfo.InvariantCulture);
    }
}
