// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;

namespace Axiotypic.Plot;

internal static partial class Ticks
{
    private static ImmutableArray<Tick> ChooseNonlinear(PreparedDomain domain, int maxIntervals, ScaleKind kind)
    {
        var scale = new NonlinearScale(domain, kind);
        var ticks = kind == ScaleKind.Log10
            ? Powers(domain, maxIntervals, scale)
            : Squares(domain, maxIntervals, scale);
        if (ticks.Length >= 2)
        {
            return ticks;
        }

        // Between powers of ten, or when two limits have the same rounded root, choose steps in data units.
        return ImmutableArray.CreateRange(Choose(domain, maxIntervals), tick => tick with { Fraction = scale.Share(tick.Value) });
    }

    private static ImmutableArray<Tick> Powers(PreparedDomain domain, int maxIntervals, NonlinearScale scale)
    {
        var first = domain.Start.FloorLog10();
        if (ExactNumber.PowerOfTen(first) != domain.Start)
        {
            first++;
        }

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

    private static ImmutableArray<Tick> Squares(PreparedDomain domain, int maxIntervals, NonlinearScale scale)
    {
        var roots = new PreparedDomain(NonlinearScale.Root(domain.Start), NonlinearScale.Root(domain.End));
        if (roots.Start.CompareTo(roots.End) >= 0)
        {
            return [];
        }

        var step = TickStep.AtLeast((roots.End - roots.Start) / ExactNumber.FromInteger(maxIntervals));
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
