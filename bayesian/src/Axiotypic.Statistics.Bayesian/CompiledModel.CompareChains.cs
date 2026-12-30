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
        var (rHat, quantity, separated) = CompareQuantities(source, workspace, cancellationToken);
        if (quantity is null)
        {
            return new(double.NaN, null, null, false, means, deviation, [], [], moved: false);
        }

        var totals = new double[_observations.Length == 0 ? 0 : source.Chains];
        var rows = new RowComparison[_observations.Length];
        var (largest, settled) = (0.0, false);
        for (var i = 0; i < rows.Length; i++)
        {
            (rows[i], var rowSettled) = CompareRows(source, inputs, _observations[i], totals, workspace, cancellationToken);
            if (rows[i].RHat > largest)
            {
                (largest, settled) = (rows[i].RHat, rowSettled);
            }
        }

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

    // The quantity is null if no R-hat is defined, which means that every draw is the same.
    private static (double RHat, ElementDraws? Quantity, ElementDraws? Separated) CompareQuantities(Posterior source,
        RankWorkspace workspace, CancellationToken token)
    {
        var values = new TensorSpan<double>(workspace.Values, [source.Chains, source.Draws]);
        var (rHat, separatedRHat) = (0.0, 0.0);
        ElementDraws? quantity = null, separated = null;
        foreach (var candidate in source.Quantities)
        {
            token.ThrowIfCancellationRequested();
            candidate.Variable.CopyDrawsTo(candidate.Element, values);

            // An undefined value fails both tests.
            var value = MeasureRHat(workspace, source);
            if (value > rHat)
            {
                (rHat, quantity) = (value, candidate);
            }

            if (value > ChainComparison.MaxRHat && value > separatedRHat && Separates(workspace.Values, source.Draws))
            {
                (separatedRHat, separated) = (value, candidate);
            }
        }

        return (rHat, quantity, separated);
    }

    private static double MeasureRHat(RankWorkspace workspace, Posterior source) => ChainDiagnostics.RankNormalizedRHat(
        new ReadOnlyTensorSpan<double>(workspace.Values, [source.Chains, source.Draws]), default, workspace);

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

    private (RowComparison Rows, bool Settled) CompareRows(Posterior source, VariableDraws[] inputs, ObservedFactor observed,
        double[] totals, RankWorkspace workspace, CancellationToken token)
    {
        var (rHat, row, settled) = CompareLogLikelihoods(source, inputs, observed, totals, workspace, token);
        if (EvaluateExpectedValues(source, inputs, observed.Name, token) is not { } expected)
        {
            return (new(observed.Name, rHat, row, null, null), settled);
        }

        var (expectedRHat, expectedRow) = FindLargest(expected, workspace, source, token);
        return (new(observed.Name, rHat, row, expectedRHat, expectedRow), settled);
    }

    // The array can be large, so it goes out of use here, before the one for the expected values starts.
    private (double RHat, int Row, bool Settled) CompareLogLikelihoods(Posterior source, VariableDraws[] inputs,
        ObservedFactor observed, double[] totals, RankWorkspace workspace, CancellationToken token)
    {
        var values = EvaluateRows(source, inputs, observed, totals, token);
        var (rHat, row) = FindLargest(values, workspace, source, token);
        CopyElement(values, row, workspace);
        return (rHat, row, EachChainSettled(workspace.Values, source.Draws));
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

    private static (double RHat, int Element) FindLargest(double[] values, RankWorkspace workspace, Posterior source,
        CancellationToken token)
    {
        var (largest, element) = (0.0, 0);
        for (var i = 0; i < values.Length / workspace.Values.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            CopyElement(values, i, workspace);

            // The values are finite, so R-hat is undefined only if they are all equal. Then the chains agree about them.
            var rHat = MeasureRHat(workspace, source);
            rHat = double.IsNaN(rHat) ? 1 : rHat;
            if (rHat > largest)
            {
                (largest, element) = (rHat, i);
            }
        }

        return (largest, element);
    }

    // The values hold all elements of one draw together.
    private static void CopyElement(double[] values, int element, RankWorkspace workspace)
    {
        var width = values.Length / workspace.Values.Length;
        for (var draw = 0; draw < workspace.Values.Length; draw++)
        {
            workspace.Values[draw] = values[draw * width + element];
        }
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
