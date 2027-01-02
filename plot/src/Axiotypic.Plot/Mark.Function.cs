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
        var positions = SamplePositions.Create(domain, sampleCount, nameof(domain), nameof(sampleCount));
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
    public override LayerKind LayerKind => LayerKind.Function;

    public override bool SupportsStroke => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Function(layer, this);
}
