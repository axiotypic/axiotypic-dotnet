// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // Each share needs only rough means and variances, so this many draws are plenty.
    private const int DrawsForShares = 1000;

    /// <inheritdoc cref="Model.SampleWithRepairs(NutsOptions, RepairPolicy, CancellationToken)"/>
#pragma warning disable RS0026 // The other overload requires starting values, so no call fits both.
    public RepairedFit SampleWithRepairs(NutsOptions options, RepairPolicy? policy = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(options);
        return Repair(options, null, policy, cancellationToken);
    }

    /// <inheritdoc cref="Model.SampleWithRepairs(NutsOptions, ReadOnlySpan{IReadOnlyDictionary{string, double[]}}, RepairPolicy, CancellationToken)"/>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // As for Sample, a null by position means the argument that the other overload has there.
    public RepairedFit SampleWithRepairs(NutsOptions options, ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues,
        RepairPolicy? policy = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Check(nameof(options));
        return Repair(options, ToPositions(startingValues, options.Chains), policy, cancellationToken);
    }

    private RepairedFit Repair(NutsOptions options, IReadOnlyList<double[]>? starts, RepairPolicy? policy, CancellationToken cancellationToken)
    {
        policy ??= new RepairPolicy();
        policy.Check(nameof(policy));
        options.Check(nameof(options));
        return options.Chains < 2
            ? throw new ArgumentException("A fit with one chain never passes its checks. Use at least two, and preferably four.", nameof(options))
            : new RepairLoop(this, policy, starts, cancellationToken).Run(options);
    }

    /// <summary>Estimates how much of what is known about each choice's values comes from the data, and not from their prior.</summary>
    /// <returns>One minus the posterior variance of the values over the mean square of their prior scale. It lies between 0 and 1.</returns>
    internal double[] DataShares(Posterior source, CancellationToken token)
    {
        var inputs = Bind(source, token);
        var position = new double[CoordinateCount];
        var total = source.Chains * source.Draws;
        var step = Math.Max(1, total / DrawsForShares);
        return [.. CoordinateChoices.Select(choice => choice.Parts.Average(part => Share(part, choice.IsStandardized)))];

        double Share(CoordinatePart part, bool standardized)
        {
            var plan = new ValuePlan(part.Location, part.Scale);
            var workspace = new double[plan.WorkspaceLength];
            var (offset, length) = (part.Parameter.Offset, part.Parameter.Length);
            var (means, squares) = (new double[length], new double[length]);
            var (scales, count) = (0.0, 0);
            for (var index = 0; index < total; index += step)
            {
                token.ThrowIfCancellationRequested();
                RestorePosition(inputs, position, index / source.Draws, index % source.Draws);
                plan.Forward(position, workspace);
                count++;
                for (var i = 0; i < length; i++)
                {
                    var scale = workspace[plan.Start(1) + (part.Scale.Length == 1 ? 0 : i)];
                    var value = position[offset + i];
                    value = standardized ? workspace[plan.Start(0) + (part.Location.Length == 1 ? 0 : i)] + (scale * value) : value;
                    var change = value - means[i];
                    means[i] += change / count;
                    squares[i] += change * (value - means[i]);
                    scales += scale * scale;
                }
            }

            var share = 1 - (squares.Sum() / scales);
            return double.IsNaN(share) ? 0 : Math.Clamp(share, 0, 1);
        }
    }

    internal static bool HasSeparateChains(Posterior source, CancellationToken token) =>
        CompareQuantities(source, new RankWorkspace(source.Chains, source.Draws), token).Separated is not null;
}
