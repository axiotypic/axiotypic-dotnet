// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // With fewer draws, the covariance of a chain says little about how wide its region is.
    private const int DrawsPerCoordinate = 2;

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
        for (var chain = 0; chain < means.Length; chain++)
        {
            foreach (var record in source.Statistics(chain))
            {
                means[chain] += record.LogDensity / source.Draws;
            }
        }

        // R-hat needs four draws. One chain can only disagree with itself.
        if (source.Chains < 2 || source.Draws < 4)
        {
            return new(double.NaN, null, null, false, means, [], [], []);
        }

        var workspace = new RankWorkspace(source.Chains, source.Draws);
        var (rHat, quantity, separated, chains) = CompareQuantities(source, workspace, cancellationToken);
        if (quantity is null)
        {
            return new(double.NaN, null, null, false, means, [], [], [], moved: false);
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

        var logProbabilities = separated is null ? [] : EstimateLogProbabilities(source, inputs, means, chains, cancellationToken);
        return new(rHat, quantity, separated, settled, means, logProbabilities, totals, rows);
    }

    /// <summary>
    /// Estimates the log probability of the region of each settled chain, relative to the largest. The log probability of a region is the
    /// mean log density in it plus its entropy. The entropy of a normal distribution is half the log determinant of its covariance
    /// plus a constant, which cancels. The list is empty if a chain has too few draws, or if its draws do not vary in every direction.
    /// </summary>
    private double[] EstimateLogProbabilities(Posterior source, VariableDraws[] inputs, double[] logDensities, bool[] settled,
        CancellationToken token)
    {
        var (draws, order) = (source.Draws, CoordinateCount);
        if (draws < DrawsPerCoordinate * (long)order)
        {
            return [];
        }

        var values = new double[checked(draws * order)];
        var products = new double[checked(order * order)];
        var (mean, scale) = (new double[order], new double[order]);
        var result = new double[logDensities.Length];
        for (var chain = 0; chain < result.Length; chain++)
        {
            token.ThrowIfCancellationRequested();
            if (!settled[chain])
            {
                result[chain] = double.NaN;
                continue;
            }

            for (var draw = 0; draw < draws; draw++)
            {
                RestorePosition(inputs, values.AsSpan(draw * order, order), chain, draw);
            }

            if (EstimateLogVolume(values, mean, scale, products) is not { } logVolume)
            {
                return [];
            }

            result[chain] = logDensities[chain] + logVolume;
        }

        PinnedPrimitives.Subtract(result, result.Where(value => !double.IsNaN(value)).Max(), result);
        return result;
    }

    // Half the log determinant of the covariance, up to a constant. A scale for each column keeps very different units apart.
    private static double? EstimateLogVolume(double[] values, double[] mean, double[] scale, double[] products)
    {
        var order = mean.Length;
        Array.Clear(mean);
        Array.Clear(scale);
        // Subtract the first draw before averaging. Otherwise even a constant coordinate can appear to
        // vary when the sum rounds, making a singular covariance look invertible.
        var first = values.AsSpan(0, order);
        for (var start = order; start < values.Length; start += order)
        {
            var row = values.AsSpan(start, order);
            PinnedPrimitives.Subtract(row, first, row);
            PinnedPrimitives.Add(mean, row, mean);
        }

        first.Clear();
        PinnedPrimitives.Divide(mean, values.Length / order, mean);
        for (var start = 0; start < values.Length; start += order)
        {
            var row = values.AsSpan(start, order);
            PinnedPrimitives.Subtract(row, mean, row);
            PinnedPrimitives.MultiplyAdd(row, row, scale, scale);
        }

        PinnedPrimitives.Sqrt(scale, scale);
        if (scale.AsSpan().ContainsAnyExceptInRange(double.Epsilon, double.MaxValue))
        {
            return null;
        }

        for (var start = 0; start < values.Length; start += order)
        {
            var row = values.AsSpan(start, order);
            PinnedPrimitives.Divide(row, scale, row);
        }

        var destination = new TensorSpan<double>(products, [order, order]);
        Matrix.Gram(new ReadOnlyTensorSpan<double>(values, [values.Length / order, order]), destination);
        if (!CholeskyFactorization.TryCreate<double>(destination, out var factor))
        {
            return null;
        }

        PinnedPrimitives.Log(scale, scale);
        return factor.LogDeterminant() / 2 + PinnedPrimitives.Sum(scale);
    }

    // The quantity is null if no R-hat is defined, which means that every draw is the same.
    private static (double RHat, ElementDraws? Quantity, ElementDraws? Separated, bool[] Settled) CompareQuantities(Posterior source,
        RankWorkspace workspace, CancellationToken token)
    {
        var values = new TensorSpan<double>(workspace.Values, [source.Chains, source.Draws]);
        var (rHat, separatedRHat) = (0.0, 0.0);
        ElementDraws? quantity = null, separated = null;
        bool[] settled = [];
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

            if (value > ChainComparison.MaxRHat && value > separatedRHat && FindSeparateChains(workspace.Values, source.Draws) is { } chains)
            {
                (separatedRHat, separated, settled) = (value, candidate, chains);
            }
        }

        return (rHat, quantity, separated, settled);
    }

    private static double MeasureRHat(RankWorkspace workspace, Posterior source) => ChainDiagnostics.RankNormalizedRHat(
        new ReadOnlyTensorSpan<double>(workspace.Values, [source.Chains, source.Draws]), default, workspace);

    /// <summary>Whether the settled chains form two groups, with every draw of one below every draw of the other.</summary>
    private static bool Separates(ReadOnlySpan<double> values, bool[] settled)
    {
        var draws = values.Length / settled.Length;
        List<(double Low, double High)> ranges = [];
        for (var chain = 0; chain < settled.Length; chain++)
        {
            if (settled[chain])
            {
                var own = values.Slice(chain * draws, draws);
                ranges.Add((TensorPrimitives.Min(own), TensorPrimitives.Max(own)));
            }
        }

        ranges.Sort();
        var highest = ranges[0].High;
        foreach (var (low, high) in ranges)
        {
            if (low > highest)
            {
                return true;
            }

            highest = Math.Max(highest, high);
        }

        return false;
    }

    /// <summary>
    /// Finds settled chains that form two groups, or returns null. It tries all chains first. If they do not form two groups, it
    /// leaves out up to a quarter of them, because one chain that moves to another region late in a run says nothing about the
    /// others. That needs a stricter limit: where all chains are slow, some of them look settled by chance.
    /// </summary>
    private static bool[]? FindSeparateChains(ReadOnlySpan<double> values, int draws)
    {
        var halves = CompareHalves(values, draws);
        var all = Array.ConvertAll(halves, _ => true);
        if (Array.TrueForAll(halves, rHat => rHat < ChainComparison.MaxRHat) && Separates(values, all))
        {
            return all;
        }

        var most = Array.ConvertAll(halves, rHat => rHat < ChainComparison.MaxSettledRHat);
        return 4 * most.Count(settled => settled) >= 3 * most.Length && Separates(values, most) ? most : null;
    }

    private static bool AreSettled(ReadOnlySpan<double> values, int draws)
    {
        var halves = CompareHalves(values, draws);
        return Array.TrueForAll(halves, rHat => rHat < ChainComparison.MaxRHat)
            || 4 * halves.Count(rHat => rHat < ChainComparison.MaxSettledRHat) >= 3 * halves.Length;
    }

    // The R-hat between the two halves of each chain. It is undefined for a chain that does not move, which fails every limit.
    private static double[] CompareHalves(ReadOnlySpan<double> values, int draws)
    {
        var result = new double[values.Length / draws];
        for (var chain = 0; chain < result.Length; chain++)
        {
            result[chain] = ChainDiagnostics.RankNormalizedRHat(new ReadOnlyTensorSpan<double>(values.Slice(chain * draws, draws), [1, draws]));
        }

        return result;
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
        return (rHat, row, AreSettled(workspace.Values, source.Draws));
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
