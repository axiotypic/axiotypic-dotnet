// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal enum LapsRules
{
    /// <summary>The step size and switching rules printed in the paper.</summary>
    Published,

    /// <summary>The rules in the authors' code, BlackJAX 1.7.1.</summary>
    BlackJax,
}

internal sealed record LapsOptions(ulong Seed, int Chains)
{
    internal LapsRules Rules { get; init; } = LapsRules.BlackJax;
    internal int UnadjustedLimit { get; init; } = 500;
    internal int AdjustedTransitions { get; init; } = 16;
    internal int Workers { get; init; } = 4;
}

// Positions holds the last position of every chain, ordered by chain and then by coordinate. Switched says whether the
// second moments settled before the limit on unadjusted steps. Froze says whether the step size reached the target
// acceptance and stopped changing. CallsPerChain assumes one start and no early exits from proposals.
internal sealed record LapsResult(double[] Positions, int UnadjustedSteps, bool Switched, bool Froze,
    double Acceptance, int CallsPerChain);

/// <summary>A prototype of the Late Adjusted Parallel Sampler. Each chain gives one draw.</summary>
/// <remarks>
/// Equation and section numbers refer to Robnik and Seljak (2026), https://arxiv.org/abs/2601.16696v1. The chains
/// share a step size and a momentum scale, which come from averages over all of them.
/// </remarks>
internal sealed class LapsSampler
{
    // The second-order minimal norm integrator, table 5. BlackJAX changes to a fourth-order one above 200 coordinates.
    private const double Outer = 0.1931833275037836;
    private const int StepsPerTransition = 15;
    private const int CallsPerTransition = 2 * StepsPerTransition;
    private const double TargetAcceptance = 0.7;
    private const double AcceptanceTolerance = 0.03;
    private const double SwitchLimit = 0.01;
    private const int StartTries = 100;

    // NutsSampler uses run 0 of the same operation, so equal seeds give the two samplers different streams.
    private const long StreamRun = 7;

    private readonly ILogDensity _target;
    private readonly LapsOptions _options;
    private readonly int _coordinates;
    private readonly double[] _positions;
    private readonly double[] _velocities;
    private readonly double[] _gradients;
    private readonly double[] _logDensities;
    private readonly double[] _energyChanges;
    private readonly double[] _acceptances;
    private readonly bool[] _rejected;
    private readonly Philox[] _streams;
    private readonly Workspace[] _workspaces;

    internal LapsSampler(ILogDensity target, LapsOptions options)
    {
        // The dynamics divide by the number of coordinates minus one.
        ArgumentOutOfRangeException.ThrowIfLessThan(target.CoordinateCount, 2, nameof(target));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Chains, 2, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Workers, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.UnadjustedLimit, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.AdjustedTransitions, nameof(options));
        _target = target;
        _options = options;
        _coordinates = target.CoordinateCount;
        var length = checked(options.Chains * _coordinates);
        _positions = new double[length];
        _velocities = new double[length];
        _gradients = new double[length];
        _logDensities = new double[options.Chains];
        _energyChanges = new double[options.Chains];
        _acceptances = new double[options.Chains];
        _rejected = new bool[options.Chains];
        _streams = [.. Enumerable.Range(0, options.Chains)
            .Select(chain => PhiloxStreams.Create(options.Seed, RandomStreamOperation.BayesianFit, StreamRun, chain))];
        _workspaces = [.. Enumerable.Range(0, options.Workers).Select(_ => new Workspace(_coordinates))];
    }

    /// <param name="starts">One position per chain, or null to draw each coordinate uniformly from −2 to 2.</param>
    /// <param name="observe">Receives the nominal calls per chain and all positions after each update.</param>
    /// <param name="cancellationToken">Stops the run between updates.</param>
    internal LapsResult Run(double[]? starts = null, Action<int, double[]>? observe = null,
        CancellationToken cancellationToken = default)
    {
        ForEachChain((chain, _) => Start(chain, starts), cancellationToken);
        var calls = 1;
        var blackJax = _options.Rules == LapsRules.BlackJax;
        var alpha = blackJax ? 1.9 : 2;
        // A shorter window is empty or reports zero variation from a single step.
        var window = Math.Max(2, (int)Math.Round(0.2 * _options.UnadjustedLimit));
        var history = new double[checked(window * _coordinates)];
        var step = 0.01 * Math.Sqrt(_coordinates);
        var averages = Average();
        // BlackJAX adds no noise in the first step.
        var scale = blackJax ? double.PositiveInfinity : alpha * Math.Sqrt(averages.TotalVariance);
        var steps = 0;
        var switched = false;
        while (!switched && steps < _options.UnadjustedLimit)
        {
            ForEachChain((chain, workspace) => MoveUnadjusted(chain, step, scale, workspace), cancellationToken);
            calls++;
            averages = Average();
            averages.Squares.CopyTo(history.AsSpan(steps % window * _coordinates));
            steps++;

            // Section 3.1. The energy error grows roughly as the sixth power of the step. BlackJAX limits each change.
            var wanted = WantedEnergyVariance(averages.EquipartitionLoss, _options.Rules);
            var factor = averages.Rejected
                ? 0.5 : Math.Clamp(Math.Pow(wanted / averages.EnergyVariance, 1.0 / 6), 0.3, 3);
            step *= double.IsFinite(factor) ? factor : 1;
            scale = alpha * Math.Sqrt(averages.TotalVariance);
            observe?.Invoke(calls, _positions);
            if (steps > window)
            {
                // Section 4 compares the ratio of the standard deviation to the mean. BlackJAX compares its square.
                var fluctuation = Fluctuation(history, window);
                switched = (blackJax ? fluctuation * fluctuation : fluctuation) < SwitchLimit;
            }
        }

        var deviations = averages.Variances.Select(Math.Sqrt).ToArray();
        step /= Math.Sqrt(averages.TotalVariance / _coordinates);
        var search = new StepSearch(step);
        var acceptance = double.NaN;
        for (var transition = 0; transition < _options.AdjustedTransitions; transition++)
        {
            ForEachChain((chain, workspace) => MoveAdjusted(chain, search.Step, deviations, workspace),
                cancellationToken);
            calls += CallsPerTransition;
            acceptance = _acceptances.Average();
            observe?.Invoke(calls, _positions);
            search.Update(acceptance);
        }

        return new(_positions, steps, switched, search.Froze, acceptance, calls);
    }

    // Equation 8 with C = 0.025. BlackJAX has a different power and constant.
    internal static double WantedEnergyVariance(double loss, LapsRules rules)
    {
        if (rules == LapsRules.BlackJax)
        {
            return 0.1 * Math.Pow(loss, 3.0 / 8);
        }

        var bias = 0.025 * loss;
        return 4 * Math.Pow(bias, 1.5) / Math.Pow(1 + Math.Sqrt(bias), 2);
    }

    // Equations 25 and 26 with exp(δ) factored out, which avoids overflow. Turns the velocity toward the gradient and
    // returns the change in kinetic energy. Each coordinate of the gradient is multiplied by its deviation, if given.
    internal static double Turn(Span<double> velocity, ReadOnlySpan<double> gradient, ReadOnlySpan<double> deviations,
        double step)
    {
        double norm = 0, along = 0;
        for (var i = 0; i < velocity.Length; i++)
        {
            var slope = deviations.IsEmpty ? gradient[i] : deviations[i] * gradient[i];
            norm += slope * slope;
            along += slope * velocity[i];
        }

        norm = Math.Sqrt(norm);
        if (norm == 0)
        {
            return 0;
        }

        along /= norm;
        var freedom = velocity.Length - 1;
        var delta = step * norm / freedom;
        var decay = Math.Exp(-delta);
        var pull = (1 - decay) * (1 + decay + (along * (1 - decay))) / norm;
        for (var i = 0; i < velocity.Length; i++)
        {
            var slope = deviations.IsEmpty ? gradient[i] : deviations[i] * gradient[i];
            velocity[i] = (2 * decay * velocity[i]) + (pull * slope);
        }

        Normalize(velocity);
        // The sum is zero only for a velocity exactly opposite to a gradient so large that the decay underflows.
        var growth = Math.Max(double.Epsilon, 1 + along + ((1 - along) * decay * decay));
        return freedom * (delta - Math.Log(2) + Math.Log(growth));
    }

    private void Start(int chain, double[]? starts)
    {
        var position = Row(_positions, chain);
        var gradient = Row(_gradients, chain);
        for (var attempt = 0; attempt < StartTries; attempt++)
        {
            for (var i = 0; i < position.Length; i++)
            {
                position[i] = starts is null
                    ? (4 * _streams[chain].NextDouble()) - 2 : starts[(chain * _coordinates) + i];
            }

            _logDensities[chain] = _target.Evaluate(position, gradient);
            if (double.IsFinite(_logDensities[chain]))
            {
                var velocity = Row(_velocities, chain);
                gradient.CopyTo(velocity);
                Normalize(velocity);
                return;
            }
        }

        throw new InvalidOperationException($"Chain {chain} found no finite start.");
    }

    // One step of equation 21 with the leapfrog integrator. A step that is not finite leaves the chain where it was.
    private void MoveUnadjusted(int chain, double step, double scale, Workspace workspace)
    {
        var (noise, position, gradient, velocity) = workspace;
        Row(_positions, chain).CopyTo(position);
        Row(_gradients, chain).CopyTo(gradient);
        Row(_velocities, chain).CopyTo(velocity);
        Refresh(velocity, step / 2, scale, noise, _streams[chain]);
        var change = Turn(velocity, gradient, [], step / 2);
        for (var i = 0; i < position.Length; i++)
        {
            position[i] += step * velocity[i];
        }

        var logDensity = Evaluate(position, gradient);
        change += Turn(velocity, gradient, [], step / 2) + _logDensities[chain] - logDensity;
        Refresh(velocity, step / 2, scale, noise, _streams[chain]);
        _rejected[chain] = !double.IsFinite(change);
        _energyChanges[chain] = _rejected[chain] ? 0 : change;
        if (!_rejected[chain])
        {
            velocity.CopyTo(Row(_velocities, chain));
            Accept(chain, position, gradient, logDensity);
        }
    }

    // Appendix F. A fresh direction, 15 steps with partial refreshes, then a Metropolis test on the energy change.
    private void MoveAdjusted(int chain, double step, double[] deviations, Workspace workspace)
    {
        var (noise, position, gradient, velocity) = workspace;
        var rng = _streams[chain];
        Row(_positions, chain).CopyTo(position);
        Row(_gradients, chain).CopyTo(gradient);
        NormalDistribution.Standard.Sample(velocity, rng);
        Normalize(velocity);
        var scale = 1.25 * StepsPerTransition * step;
        var logDensity = _logDensities[chain];
        var change = 0.0;
        for (var i = 0; i < StepsPerTransition && double.IsFinite(change); i++)
        {
            Refresh(velocity, step / 2, scale, noise, rng);
            change += Turn(velocity, gradient, deviations, Outer * step);
            logDensity = Drift(position, velocity, deviations, step / 2, gradient);
            change += Turn(velocity, gradient, deviations, (1 - (2 * Outer)) * step);
            logDensity = Drift(position, velocity, deviations, step / 2, gradient);
            change += Turn(velocity, gradient, deviations, Outer * step);
            Refresh(velocity, step / 2, scale, noise, rng);
        }

        change += _logDensities[chain] - logDensity;
        _acceptances[chain] = double.IsFinite(change) ? Math.Min(1, Math.Exp(-change)) : 0;
        if (rng.NextDouble() < _acceptances[chain])
        {
            Accept(chain, position, gradient, logDensity);
        }
    }

    private void Accept(int chain, double[] position, double[] gradient, double logDensity)
    {
        position.CopyTo(Row(_positions, chain));
        gradient.CopyTo(Row(_gradients, chain));
        _logDensities[chain] = logDensity;
    }

    private double Drift(double[] position, double[] velocity, double[] deviations, double step, double[] gradient)
    {
        for (var i = 0; i < position.Length; i++)
        {
            position[i] += step * deviations[i] * velocity[i];
        }

        return Evaluate(position, gradient);
    }

    private double Evaluate(double[] position, double[] gradient) =>
        Array.TrueForAll(position, double.IsFinite) ? _target.Evaluate(position, gradient) : double.NaN;

    // Equation 23 divided by its first coefficient. The velocity keeps unit length, so the factor cancels.
    private static void Refresh(double[] velocity, double step, double scale, double[] noise, Philox rng)
    {
        if (double.IsPositiveInfinity(scale))
        {
            return;
        }

        NormalDistribution.Standard.Sample(noise, rng);
        var size = Math.Sqrt(double.ExpM1(2 * step / scale) / velocity.Length);
        for (var i = 0; i < velocity.Length; i++)
        {
            velocity[i] += size * noise[i];
        }

        Normalize(velocity);
    }

    private static void Normalize(Span<double> values)
    {
        var sum = 0.0;
        foreach (var value in values)
        {
            sum += value * value;
        }

        var factor = 1 / Math.Sqrt(sum);
        for (var i = 0; i < values.Length; i++)
        {
            values[i] *= factor;
        }
    }

    // Add the chains in order on one thread, so that the number of workers cannot change a result.
    private Averages Average()
    {
        double[] means = new double[_coordinates], squares = new double[_coordinates];
        double[] slopes = new double[_coordinates], products = new double[_coordinates];
        double energy = 0, energySquare = 0;
        var chains = _options.Chains;
        for (var chain = 0; chain < chains; chain++)
        {
            var position = Row(_positions, chain);
            var gradient = Row(_gradients, chain);
            for (var i = 0; i < position.Length; i++)
            {
                means[i] += position[i];
                squares[i] += position[i] * position[i];
                slopes[i] += gradient[i];
                products[i] += position[i] * gradient[i];
            }

            energy += _energyChanges[chain];
            energySquare += _energyChanges[chain] * _energyChanges[chain];
        }

        // Equation 18. Equation 4 subtracts the mean position first. BlackJAX does not.
        var loss = 0.0;
        for (var i = 0; i < means.Length; i++)
        {
            means[i] /= chains;
            squares[i] /= chains;
            var centering = _options.Rules == LapsRules.BlackJax ? 0 : means[i] * slopes[i] / chains;
            var gap = 1 - (centering - (products[i] / chains));
            loss += gap * gap / means.Length;
        }

        energy /= chains;
        var variances = squares.Select((square, i) => square - (means[i] * means[i])).ToArray();
        var energyVariance = ((energySquare / chains) - (energy * energy)) / _coordinates;
        return new(squares, variances, variances.Sum(), loss, energyVariance, Array.Exists(_rejected, value => value));
    }

    // Equations 10 and 11. The largest ratio of the standard deviation over the window to the mean.
    private double Fluctuation(double[] history, int window)
    {
        var worst = 0.0;
        for (var i = 0; i < _coordinates; i++)
        {
            double sum = 0, sumSquares = 0;
            for (var row = 0; row < window; row++)
            {
                var value = history[(row * _coordinates) + i];
                sum += value;
                sumSquares += value * value;
            }

            var mean = sum / window;
            worst = Math.Max(worst, Math.Sqrt(Math.Max(0, (sumSquares / window) - (mean * mean))) / mean);
        }

        return worst;
    }

    private void ForEachChain(Action<int, Workspace> work, CancellationToken cancellationToken)
    {
        var workers = _workspaces.Length;
        var settings = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellationToken };
        Parallel.For(0, workers, settings, worker =>
        {
            var end = (int)((long)_options.Chains * (worker + 1) / workers);
            for (var chain = (int)((long)_options.Chains * worker / workers); chain < end; chain++)
            {
                work(chain, _workspaces[worker]);
            }
        });
    }

    private Span<double> Row(double[] values, int chain) => values.AsSpan(chain * _coordinates, _coordinates);

    private sealed record Averages(double[] Squares, double[] Variances, double TotalVariance, double EquipartitionLoss,
        double EnergyVariance, bool Rejected);

    private sealed class Workspace(int coordinates)
    {
        private readonly double[] _noise = new double[coordinates];
        private readonly double[] _position = new double[coordinates];
        private readonly double[] _gradient = new double[coordinates];
        private readonly double[] _velocity = new double[coordinates];

        internal void Deconstruct(out double[] noise, out double[] position, out double[] gradient,
            out double[] velocity) => (noise, position, gradient, velocity) = (_noise, _position, _gradient, _velocity);
    }

    // Section 5.1. Double or halve the step until two steps bracket the target, then bisect on the log scale.
    private sealed class StepSearch(double step)
    {
        private double _low = double.NegativeInfinity;
        private double _high = double.PositiveInfinity;

        internal double Step { get; private set; } = step;
        internal bool Froze { get; private set; }

        internal void Update(double acceptance)
        {
            Froze |= Math.Abs(acceptance - TargetAcceptance) < AcceptanceTolerance;
            if (Froze)
            {
                return;
            }

            var log = Math.Log(Step);
            if (acceptance > TargetAcceptance)
            {
                _low = Math.Max(_low, log);
            }
            else
            {
                _high = Math.Min(_high, log);
            }

            Step = Math.Exp(double.IsInfinity(_high) ? _low + Math.Log(2)
                : double.IsInfinity(_low) ? _high - Math.Log(2) : (_low + _high) / 2);
        }
    }
}
