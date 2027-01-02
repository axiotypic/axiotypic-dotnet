// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // Terms that are zero where the scale or the location of a prior is valid and NaN elsewhere.
    internal List<Expr> InputChecks { get; init; } = [];

    /// <inheritdoc cref="FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/>
    [Obsolete("Use FitMaximumLikelihood with the same arguments. Priors supply support and starting points only.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public BestFitResult FindBestFit(BestFitOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default) => FitMaximumLikelihood(options, initialPositions, cancellationToken);

    /// <inheritdoc cref="Model.FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/>
#pragma warning disable RS0026 // Only this overload accepts options alone. Its priority preserves positional null and [] calls.
    public BestFitResult FitMaximumLikelihood(BestFitOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        CheckSearches(options, cancellationToken);
        return Search(initialPositions is null ? DrawStarts(options, null, cancellationToken)
            : CheckStarts(options, initialPositions), cancellationToken);
    }

    /// <inheritdoc cref="Model.FitMaximumLikelihood(BestFitOptions, ReadOnlySpan{IReadOnlyDictionary{string, double[]}}, CancellationToken)"/>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // A null or an empty list by position keeps the meaning that it had before.
    public BestFitResult FitMaximumLikelihood(BestFitOptions options, ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        CheckSearches(options, cancellationToken);
        var positions = ToPositions(startingValues, options.Searches, "searches");
        if (options.Searches > 1 && startingValues.Length == 1 && !positions[0].Contains(double.NaN))
        {
            // Equal searches always agree, so their number would look like evidence.
            throw new ArgumentException($"The starting values name every parameter, so all {options.Searches} searches would be the same. " +
                "Supply one set for each search, or set Searches to 1.", nameof(startingValues));
        }

        return Search(DrawStarts(options, positions, cancellationToken), cancellationToken);
    }

    private void CheckSearches(BestFitOptions options, CancellationToken cancellationToken)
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
    }

    private BestFitResult Search(double[][] starts, CancellationToken cancellationToken)
    {
        // The density of a model also has its priors and the change of variables. Neither may move the estimates.
        var total = Functions.Sum(_observations[0].Terms);
        for (var i = 1; i < _observations.Length; i++)
        {
            total += Functions.Sum(_observations[i].Terms);
        }

        // A check reads the parameters of a prior, but the log likelihood stays flat along them.
        var used = Order([total], InputChecks)
            .Where(node => node.Operation == Operation.Parameter).Select(node => node.Offset).ToHashSet();
        if (Parameters.FirstOrDefault(parameter => !used.Contains(parameter.Offset)) is { } unused)
        {
            return new FlatLikelihood { Parameter = unused.Name };
        }

        foreach (var check in InputChecks)
        {
            total += Functions.Sum(check);
        }

        var target = new CompiledModel(total, CoordinateCount, [.. Parameters], [], null, [], [], new object());
        return new BestFitSearch(target, cancellationToken).Run(starts);
    }

    // Without supplied positions, these are the draws of SamplePrior. NaN stands for a coordinate to draw.
    private double[][] DrawStarts(BestFitOptions options, double[][]? supplied, CancellationToken cancellationToken)
    {
        bool Draws(int search, int parameter) => supplied is null || double.IsNaN(supplied[search][Parameters[parameter].Offset]);

        var laws = new PriorSampler[Parameters.Count];
        var draws = new VariableDraws[Parameters.Count];
        var length = 0;
        for (var i = 0; i < Parameters.Count; i++)
        {
            if (!Enumerable.Range(0, options.Searches).Any(search => Draws(search, i)))
            {
                continue;
            }

            if (_priors![i] == default)
            {
                throw new InvalidOperationException($"'{Parameters[i].Name}' has no prior to draw starting points from. " +
                    "Give it a starting value in every search.");
            }

            laws[i] = PriorLaw(Parameters[i], _priors[i]);
            draws[i] = new VariableDraws(1, options.Searches, Parameters[i]);

            // In one plan for all the priors, a shared calculation runs only with the first prior that needs it. A search can skip
            // that prior, so each prior has a plan of its own.
            length = Math.Max(length, PriorSampler.Compile([laws[i]]));
        }

        var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Prior, 0, 0);
        var workspace = new double[length];
        var starts = new double[options.Searches][];
        for (var search = 0; search < starts.Length; search++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = starts[search] = supplied is null ? new double[CoordinateCount] : [.. supplied[search]];
            for (var i = 0; i < Parameters.Count; i++)
            {
                // A prior that depends on a named parameter sees the value that the caller gave.
                if (Draws(search, i))
                {
                    DrawPrior(Parameters[i], laws[i], draws[i], position, workspace, rng, 0, search);
                }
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
