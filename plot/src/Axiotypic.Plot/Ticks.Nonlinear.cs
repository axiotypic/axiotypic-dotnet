// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;

namespace Axiotypic.Plot;

internal static partial class Ticks
{
    /// <summary>Lists the choices whose every tick can be written exactly, from many ticks to few. It is empty if there are none.</summary>
    /// <param name="domain">The limits.</param>
    /// <param name="maxIntervals">The largest number of intervals to try.</param>
    /// <param name="kind">How the axis spaces its values.</param>
    /// <param name="wholeNumbers">Whether every tick must be a whole number.</param>
    /// <param name="isExact">Says whether a value can be written exactly.</param>
    public static ImmutableArray<ImmutableArray<Tick>> ListExact(
        PreparedDomain domain, int maxIntervals, ScaleKind kind, bool wholeNumbers, Func<ExactNumber, bool> isExact)
    {
        var counts = Enumerable.Range(1, maxIntervals).Reverse();
        var choices = Exact(counts.Select(count => Choose(domain, count, kind, wholeNumbers)).Concat(ListSparse(domain, kind, wholeNumbers)));
        if (!choices.IsEmpty || kind is not (ScaleKind.Log10 or ScaleKind.SquareRoot))
        {
            return choices;
        }

        var scale = new NonlinearScale(domain, kind);
        if (kind == ScaleKind.Log10)
        {
            // The usual ticks always include the lowest power of ten. A higher one can be the first with an exact label.
            var exponent = domain.Start.FloorLog10();
            var last = domain.End.FloorLog10();
            while (exponent < last && !isExact(ExactNumber.PowerOfTen(exponent)))
            {
                exponent++;
            }

            var start = ExactNumber.PowerOfTen(exponent);
            var rest = start.CompareTo(domain.Start) > 0 ? domain with { Start = start } : domain;
            choices = Exact(counts.Select(count => Powers(rest, count, scale, wholeNumbers)).Where(ticks => ticks.Length >= 2));
            if (!choices.IsEmpty)
            {
                return choices;
            }
        }

        // Use steps in data units, as when the limits contain fewer than two powers or squares.
        return Exact(counts.Select(count => Choose(domain, count, wholeNumbers: wholeNumbers))
            .Concat(ListSparse(domain, wholeNumbers: wholeNumbers))
            .Select(ticks => ImmutableArray.CreateRange(ticks, tick => tick with { Fraction = scale.Share(tick.Value) })));

        ImmutableArray<ImmutableArray<Tick>> Exact(IEnumerable<ImmutableArray<Tick>> found)
        {
            // Several interval counts can choose the same step. Only check and format each set once.
            var sets = new List<ImmutableArray<Tick>>();
            foreach (var ticks in found)
            {
                if (!sets.Any(previous => previous.AsSpan().SequenceEqual(ticks.AsSpan())))
                {
                    sets.Add(ticks);
                }
            }

            return [.. sets.Where(ticks => ticks.All(tick => isExact(tick.Value))).OrderByDescending(ticks => ticks.Length)];
        }
    }

    private static ImmutableArray<Tick> ChooseNonlinear(
        PreparedDomain domain, int maxIntervals, ScaleKind kind, bool wholeNumbers)
    {
        var scale = new NonlinearScale(domain, kind);
        var ticks = kind == ScaleKind.Log10
            ? Powers(domain, maxIntervals, scale, wholeNumbers)
            : Squares(domain, maxIntervals, scale, wholeNumbers);
        if (ticks.Length >= 2)
        {
            return ticks;
        }

        // Between powers of ten, or when two limits have the same rounded root, choose steps in data units.
        return ImmutableArray.CreateRange(
            Choose(domain, maxIntervals, wholeNumbers: wholeNumbers), tick => tick with { Fraction = scale.Share(tick.Value) });
    }

    private static ImmutableArray<Tick> Powers(
        PreparedDomain domain, int maxIntervals, NonlinearScale scale, bool wholeNumbers)
    {
        var first = domain.Start.FloorLog10();
        if (ExactNumber.PowerOfTen(first) != domain.Start)
        {
            first++;
        }

        // A power of ten below 1 is a fraction.
        first = wholeNumbers ? Math.Max(first, 0) : first;

        var last = domain.End.FloorLog10();
        var step = Math.Max(1, (last - first + maxIntervals - 1) / maxIntervals);
        var ticks = ImmutableArray.CreateBuilder<Tick>();
        for (var exponent = first; exponent <= last; exponent += step)
        {
            var value = ExactNumber.PowerOfTen(exponent);
            ticks.Add(new(value, scale.Share(value), Format([BigInteger.One], exponent)[0]));
        }

        return ticks.DrainToImmutable();
    }

    private static ImmutableArray<Tick> Squares(
        PreparedDomain domain, int maxIntervals, NonlinearScale scale, bool wholeNumbers)
    {
        var roots = new PreparedDomain(NonlinearScale.Root(domain.Start), NonlinearScale.Root(domain.End));
        if (roots.Start.CompareTo(roots.End) >= 0)
        {
            return [];
        }

        // The square of a whole root is whole.
        var step = FirstStep(roots, maxIntervals, wholeNumbers);
        var (first, count) = Find(roots, step);
        if (count < 2)
        {
            return [];
        }

        // Square the decimal steps exactly and check the bounds again because the two roots were rounded.
        var numbers = ImmutableArray.CreateRange(Enumerable.Range(0, count).Select(i => BigInteger.Pow((first + i) * step.Digits, 2)));
        var labels = Format(numbers, 2 * step.Exponent);
        var unit = ExactNumber.PowerOfTen(2 * step.Exponent);
        var ticks = ImmutableArray.CreateBuilder<Tick>();
        for (var i = 0; i < count; i++)
        {
            var value = ExactNumber.FromInteger(numbers[i]) * unit;
            if (value.CompareTo(domain.Start) >= 0 && value.CompareTo(domain.End) <= 0)
            {
                ticks.Add(new(value, scale.Share(value), labels[i]));
            }
        }

        return ticks.DrainToImmutable();
    }
}
