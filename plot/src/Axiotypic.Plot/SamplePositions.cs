// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Chooses where to sample a function.</summary>
internal static class SamplePositions
{
    /// <summary>Returns equally spaced positions that include both ends of the domain.</summary>
    /// <param name="domain">The first and the last position.</param>
    /// <param name="count">The number of positions.</param>
    /// <param name="domainName">The caller's name for the domain, for an exception.</param>
    /// <param name="countName">The caller's name for the count, for an exception.</param>
    /// <exception cref="ArgumentException">The domain needs two different finite endpoints.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The count is below two, exceeds the length of an array or makes two positions round to the same double.
    /// </exception>
    public static ImmutableArray<double> Create(Range<double> domain, int count, string domainName, string countName)
    {
        if (domain.IsEmpty || !double.IsFinite(domain.Start) || !double.IsFinite(domain.End) || domain.Start >= domain.End)
        {
            throw new ArgumentException("Give a finite domain with a start below its end.", domainName);
        }

        if (count < 2 || count > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(countName, count, "Give at least two samples that fit in one array.");
        }

        // The width can exceed double.MaxValue. Round each interior position once and check the whole
        // grid before calling user code. Preserve the exact endpoint bits, including signed zero.
        var start = ExactNumber.FromDouble(domain.Start);
        var step = (ExactNumber.FromDouble(domain.End) - start) / ExactNumber.FromInteger(count - 1);
        var grid = ImmutableArray.CreateBuilder<double>(count);
        grid.Add(domain.Start);
        for (var i = 1; i < count; i++)
        {
            var position = i == count - 1 ? domain.End : (start + (step * ExactNumber.FromInteger(i))).ToDouble();
            if (position <= grid[i - 1])
            {
                throw new ArgumentOutOfRangeException(countName, count,
                    "Two positions round to the same double. Use fewer samples or a wider domain.");
            }

            grid.Add(position);
        }

        return grid.MoveToImmutable();
    }
}
