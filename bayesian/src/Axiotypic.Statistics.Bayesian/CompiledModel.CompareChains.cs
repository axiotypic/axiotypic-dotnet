// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // A chain looks settled if its two halves agree and its draws are not too alike.
    private const double SettledRHat = 1.05;
    private const double SettledShare = 0.1;

    /// <inheritdoc cref="Model.CompareChains"/>
    public ChainComparison CompareChains(Posterior source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.DensityId is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. These draws come from a file, which does not keep the " +
                "training data. Compare the chains of the original fit before you save it.");
        }

        CheckDensity(source);
        var inputs = Bind(source, cancellationToken);
        var means = new double[source.Chains];
        var deviation = 0.0;
        for (var chain = 0; chain < means.Length; chain++)
        {
            (means[chain], var spread) = DescribeLogDensity(source.Statistics(chain));
            deviation = Math.Max(deviation, spread);
        }

        // R-hat needs four draws. One chain can only disagree with itself.
        if (source.Chains < 2 || source.Draws < 4)
        {
            return new(double.NaN, null, null, false, means, deviation, [], []);
        }

        var workspace = new RankWorkspace(source.Chains, source.Draws);
        var (rHat, quantity, separated, settled) = CompareQuantities(source, workspace, cancellationToken);
        var totals = new double[_observations.Length == 0 ? 0 : source.Chains];
        var rows = Array.ConvertAll(_observations, observed => CompareRows(source, inputs, observed, totals, workspace, cancellationToken));
        return new(rHat, quantity, separated, settled, means, deviation, totals, rows);
    }

    private static (double Mean, double Deviation) DescribeLogDensity(ReadOnlySpan<NutsDrawDiagnostics> records)
    {
        var (mean, squares) = (0.0, 0.0);
        for (var i = 0; i < records.Length; i++)
        {
            var distance = records[i].LogDensity - mean;
            mean += distance / (i + 1);
            squares += distance * (records[i].LogDensity - mean);
        }

        return (mean, records.Length < 2 ? 0 : Math.Sqrt(squares / (records.Length - 1)));
    }

    private static (double RHat, ElementDraws? Quantity, ElementDraws? Separated, bool Settled) CompareQuantities(Posterior source,
        RankWorkspace workspace, CancellationToken token)
    {
        var values = new TensorSpan<double>(workspace.Values, [source.Chains, source.Draws]);
        var (rHat, separatedRHat) = (0.0, 0.0);
        ElementDraws? quantity = null, separated = null;
        var settled = false;
        foreach (var candidate in source.Quantities)
        {
            token.ThrowIfCancellationRequested();
            candidate.Variable.CopyDrawsTo(candidate.Element, values);
            var value = MeasureRHat(workspace, source);
            if (value > rHat)
            {
                (rHat, quantity) = (value, candidate);
            }

            if (value <= ChainComparison.MaxRHat)
            {
                continue;
            }

            if (value > separatedRHat && Separates(workspace.Values, source.Draws))
            {
                (separatedRHat, separated) = (value, candidate);
            }

            settled = settled || EachChainSettled(workspace.Values, source.Draws);
        }

        return (rHat, quantity, separated, settled);
    }

    // All values are finite, so R-hat is undefined only if they are all equal. Then the chains agree.
    private static double MeasureRHat(RankWorkspace workspace, Posterior source)
    {
        var rHat = ChainDiagnostics.RankNormalizedRHat(
            new ReadOnlyTensorSpan<double>(workspace.Values, [source.Chains, source.Draws]), default, workspace);
        return double.IsNaN(rHat) ? 1 : rHat;
    }

    /// <summary>Whether the chains form two groups, with every draw of one below every draw of the other.</summary>
    private static bool Separates(ReadOnlySpan<double> values, int draws)
    {
        var ranges = new (double Low, double High)[values.Length / draws];
        for (var chain = 0; chain < ranges.Length; chain++)
        {
            var own = values.Slice(chain * draws, draws);
            ranges[chain] = (TensorPrimitives.Min(own), TensorPrimitives.Max(own));
        }

        Array.Sort(ranges);
        var highest = ranges[0].High;
        foreach (var (low, high) in ranges.AsSpan(1))
        {
            if (low > highest)
            {
                return true;
            }

            highest = Math.Max(highest, high);
        }

        return false;
    }

    private static bool EachChainSettled(ReadOnlySpan<double> values, int draws)
    {
        for (var start = 0; start < values.Length; start += draws)
        {
            var own = ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(values.Slice(start, draws), [1, draws]));

            // Test for success, so that a chain that does not move is not settled.
            if (!(own.RankNormalizedRHat < SettledRHat && own.BulkEffectiveSampleSize > SettledShare * draws))
            {
                return false;
            }
        }

        return true;
    }

    private RowComparison CompareRows(Posterior source, VariableDraws[] inputs, ObservedFactor observed, double[] totals,
        RankWorkspace workspace, CancellationToken token)
    {
        // Both arrays can be large, so the first is out of use before the second starts.
        var (rHat, row) = FindLargest(EvaluateRows(source, inputs, observed, totals, token), workspace, source, token);
        if (EvaluateExpectedValues(source, inputs, observed.Name, token) is not { } expected)
        {
            return new(observed.Name, rHat, row, null, null);
        }

        var (expectedRHat, expectedRow) = FindLargest(expected, workspace, source, token);
        return new(observed.Name, rHat, row, expectedRHat, expectedRow);
    }

    /// <summary>Evaluates the log likelihood of each row at each draw, and adds the mean of each chain to its total.</summary>
    private double[] EvaluateRows(Posterior source, VariableDraws[] inputs, ObservedFactor observed, double[] totals,
        CancellationToken token)
    {
        var width = observed.Terms.Length;
        var values = new double[checked(source.Chains * source.Draws * width)];
        EvaluateTerms(source, inputs, [(observed.Name, observed.Terms)], (index, _, terms) =>
        {
            terms.CopyTo(values.AsSpan(index * width));
            totals[index / source.Draws] += PinnedPrimitives.Sum(terms) / source.Draws;
        }, token);
        return values;
    }

    // The values hold all elements of one draw together.
    private static (double RHat, int Element) FindLargest(double[] values, RankWorkspace workspace, Posterior source,
        CancellationToken token)
    {
        var (largest, element) = (0.0, 0);
        var width = values.Length / workspace.Values.Length;
        for (var i = 0; i < width; i++)
        {
            token.ThrowIfCancellationRequested();
            for (var draw = 0; draw < workspace.Values.Length; draw++)
            {
                workspace.Values[draw] = values[draw * width + i];
            }

            var rHat = MeasureRHat(workspace, source);
            if (rHat > largest)
            {
                (largest, element) = (rHat, i);
            }
        }

        return (largest, element);
    }

    /// <summary>Evaluates the mean of each row at each draw, or returns null if a row has none.</summary>
    private double[]? EvaluateExpectedValues(Posterior source, VariableDraws[] inputs, string name, CancellationToken token)
    {
        var outcome = Array.Find(_outcomes, outcome => outcome.Name == name)!;
        if (!Law.HasMean(outcome))
        {
            return null;
        }

        var law = new Law(outcome, false);
        var workspace = new double[Law.Compile([law])];
        var position = new double[CoordinateCount];
        var values = new double[checked(source.Chains * source.Draws * outcome.Length)];
        try
        {
            for (var index = 0; index < source.Chains * source.Draws; index++)
            {
                token.ThrowIfCancellationRequested();
                var (chain, draw) = Math.DivRem(index, source.Draws);
                RestorePosition(inputs, position, chain, draw);
                law.Generate(position, workspace, values.AsSpan(index * outcome.Length, outcome.Length), null, chain, draw);
            }
        }
        catch (ArithmeticException)
        {
            // Some distributions have a mean only for some parameter values, such as Student's t with more than one degree of freedom.
            return null;
        }

        return values.AsSpan().ContainsAnyExceptInRange(double.MinValue, double.MaxValue) ? null : values;
    }
}
