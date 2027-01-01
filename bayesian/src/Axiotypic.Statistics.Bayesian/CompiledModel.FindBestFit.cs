// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // Terms that are zero for a positive scale and NaN for any other.
    internal List<Expr> ScaleChecks { get; init; } = [];

    /// <inheritdoc cref="Model.FindBestFit"/>
    public BestFitResult FindBestFit(BestFitOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Searches <= 0)
        {
            throw new ArgumentOutOfRangeException($"{nameof(options)}.{nameof(options.Searches)}", options.Searches,
                "Use at least one search.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (_priors is null)
        {
            throw new InvalidOperationException("AddLogDensity does not say whether its factor describes the data. " +
                "Declare the observations with Observe or ObserveLogLikelihoods.");
        }

        if (_observations.Length == 0)
        {
            throw new InvalidOperationException("A best fit needs observations. Declare them with Observe.");
        }

        var starts = initialPositions is null ? DrawStarts(options, cancellationToken)
            : CheckStarts(options, initialPositions);

        // The density of a model also has its priors and the change of variables. Neither may move the estimates.
        var total = Functions.Sum(_observations[0].Terms);
        for (var i = 1; i < _observations.Length; i++)
        {
            total += Functions.Sum(_observations[i].Terms);
        }

        // A check of a scale reads its parameters, but the log likelihood stays flat along them.
        var used = Order([total], ScaleChecks)
            .Where(node => node.Operation == Operation.Parameter).Select(node => node.Offset).ToHashSet();
        if (Parameters.FirstOrDefault(parameter => !used.Contains(parameter.Offset)) is { } unused)
        {
            return new FlatLikelihood { Parameter = unused.Name };
        }

        var target = new CompiledModel(total, CoordinateCount, [.. Parameters], [], null, [], [], new object());
        return new BestFitSearch(target, cancellationToken).Run(starts);
    }

    private double[][] DrawStarts(BestFitOptions options, CancellationToken cancellationToken)
    {
        for (var i = 0; i < Parameters.Count; i++)
        {
            if (_priors![i] == default)
            {
                throw new InvalidOperationException(
                    $"'{Parameters[i].Name}' has no prior to draw starting points from. Supply initialPositions.");
            }
        }

        var draws = SamplePrior(options.Searches, options.Seed, cancellationToken);
        var starts = new double[options.Searches][];
        for (var i = 0; i < starts.Length; i++)
        {
            starts[i] = new double[CoordinateCount];
            foreach (var parameter in Parameters)
            {
                draws[parameter.Name].RestorePosition(0, i, starts[i].AsSpan(parameter.Offset, parameter.Length));
            }
        }

        return starts;
    }

    private double[][] CheckStarts(BestFitOptions options, IReadOnlyList<double[]> initialPositions)
    {
        if (initialPositions.Count != options.Searches)
        {
            throw new ArgumentException($"Supply one position per search. Searches is {options.Searches}.", nameof(initialPositions));
        }

        var starts = new double[initialPositions.Count][];
        for (var i = 0; i < starts.Length; i++)
        {
            starts[i] = initialPositions[i] is { } position && position.Length == CoordinateCount
                && Numerics.VectorKernels.AllFinite(position)
                ? [.. position]
                : throw new ArgumentException($"Position {i} must have {CoordinateCount} finite coordinates.", nameof(initialPositions));
        }

        return starts;
    }
}
