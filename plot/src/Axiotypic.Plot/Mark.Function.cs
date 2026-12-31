// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Samples a function at equally spaced positions, including both ends of the domain.</summary>
    /// <remarks>
    /// Calls the function once per position, in order, before returning. Exceptions propagate. A nonfinite result
    /// leaves a gap. Discontinuities between positions cannot be detected. The layer keeps only the samples.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentException">The domain needs two different finite endpoints.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The count is below two, exceeds the length of an array or makes two positions round to the same double.
    /// </exception>
    public static Layer Function(Func<double, double> function, Range<double> domain, int sampleCount)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (domain.IsEmpty || !double.IsFinite(domain.Start) || !double.IsFinite(domain.End) || domain.Start >= domain.End)
        {
            throw new ArgumentException("Give a finite domain with a start below its end.", nameof(domain));
        }

        if (sampleCount < 2 || sampleCount > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleCount), sampleCount, "Give at least two samples that fit in one array.");
        }

        // The width can exceed double.MaxValue. Round each interior position once and check the whole
        // grid before calling user code. Preserve the exact endpoint bits, including signed zero.
        var start = ExactNumber.FromDouble(domain.Start);
        var step = (ExactNumber.FromDouble(domain.End) - start) / ExactNumber.FromInteger(sampleCount - 1);
        var grid = ImmutableArray.CreateBuilder<double>(sampleCount);
        grid.Add(domain.Start);
        for (var i = 1; i < sampleCount; i++)
        {
            var x = i == sampleCount - 1 ? domain.End : (start + (step * ExactNumber.FromInteger(i))).ToDouble();
            if (x <= grid[i - 1])
            {
                throw new ArgumentOutOfRangeException(nameof(sampleCount), sampleCount,
                    "Two positions round to the same double. Use fewer samples or a wider domain.");
            }

            grid.Add(x);
        }

        var positions = grid.MoveToImmutable();
        var results = ImmutableArray.CreateRange(positions, x =>
        {
            var y = function(x);
            return double.IsFinite(y) ? y : double.NaN;
        });
        return new(new FunctionData(Column.Share(positions), Column.Share(results)));
    }
}

internal sealed record FunctionData(Column<double> X, Column<double> Y) : MarkData
{
    public override bool SupportsStroke => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Function(layer, this);
}
