// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Bayesian.Sampling;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal static class TrajectoryStudy
{
    internal static void Trace(Problem problem, int index, Study.Arm arm)
    {
        var options = Study.OptionsFor(problem.Options, arm);
        var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, 0);
        var recorder = new EndpointRecorder(problem.Target);
        var initial = NutsSampler.DrawStart(recorder, new LeapfrogIntegrator(recorder), rng, 0, null, default);
        List<WarmupStep> tuning = [];
        var warm = NutsWarmup.RunChain(initial, rng, options, MassAdaptationMode.Position, out _, default,
            Study.Optimizer(arm), tuning.Add);
        var sampler = warm.Trajectory;
        var step = sampler.StepSize;
        Console.WriteLine($"{problem.Family} {index} warm {warm.Divergences} {arm} step {step:G6} " +
            $"last50 {tuning.TakeLast(50).Average(t => t.MeanAcceptance):F4}");
        foreach (var block in problem.Model.Parameters)
        {
            var mass = sampler.Integrator.InverseMass.Slice(block.Offset, block.Length);
            Console.WriteLine($"W {block.Name} {string.Join(' ', mass.ToArray())}");
        }

        var state = warm.State;
        var curvature = new double[options.Draws];
        var divergences = 0;
        var gradientError = 0d;
        var acceptance = 0d;
        for (var i = 0; i < options.Draws; i++)
        {
            var start = sampler.RefreshMomentum(state, rng);
            var transition = sampler.Build(start, rng);
            state = transition.State;
            acceptance += transition.MeanAcceptance;
            curvature[i] = Curvature(problem.Target, start, step);
            if (transition.Termination != NutsTermination.Divergence)
            {
                continue;
            }

            divergences++;
            var (before, after, signed) = Replay(start, sampler, transition, recorder);
            var error = Math.Max(GradientError(problem, before), GradientError(problem, after));
            gradientError = Math.Max(gradientError, error);
            var largest = 0;
            for (var j = 1; j < after.Gradient.Length; j++)
            {
                if (Kick(after, step, j) > Kick(after, step, largest))
                {
                    largest = j;
                }
            }

            var parameter = problem.Model.Parameters.Single(p =>
                p.Offset <= largest && largest < p.Offset + p.Length);
            Console.WriteLine($"draw {i} start {curvature[i]:G5} edge {Curvature(problem.Target, before, step):G5} " +
                $"H {before.EnergyChange(start.Energy):G6} {after.EnergyChange(start.Energy):G6} " +
                $"K {after.KineticEnergy - start.KineticEnergy:G6} U {start.LogDensity - after.LogDensity:G6}");
            Console.WriteLine($"gradient {parameter.Name} {before.Gradient[largest]:G6} {after.Gradient[largest]:G6} " +
                $"kick {Kick(before, step, largest):G6} {Kick(after, step, largest):G6} " +
                $"coordinate {before.Position[largest]:G6} {after.Position[largest]:G6}");
            Console.WriteLine($"local {Math.Abs(after.EnergyChange(before.Energy)):G6} " +
                $"{LocalError(before, signed, 2):G6} {LocalError(before, signed, 4):G6} " +
                $"{LocalError(before, signed, 8):G6}");
        }

        Array.Sort(curvature);
        var median = (curvature[(curvature.Length - 1) / 2] + curvature[curvature.Length / 2]) / 2;
        Console.WriteLine($"retained {divergences} acceptance {acceptance / options.Draws:F5} " +
            $"median {median:G5} above4 {curvature.Count(x => x > 4)} gradientError {gradientError:G5}");
    }

    // Compare all coordinates with central differences of the independent reference log density.
    private static double GradientError(Problem problem, LeapfrogState state)
    {
        const double Delta = 1e-6;
        var x = state.Position.ToArray();
        var error = 0d;
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = state.Position[i] + Delta;
            var plus = TailStudy.LogDensity(problem, x);
            x[i] = state.Position[i] - Delta;
            var minus = TailStudy.LogDensity(problem, x);
            x[i] = state.Position[i];
            var difference = Math.Abs((plus - minus) / (2 * Delta) - state.Gradient[i]);
            error = Math.Max(error, difference / Math.Max(1, Math.Abs(state.Gradient[i])));
        }

        return error;
    }

    private static double Kick(LeapfrogState state, double step, int coordinate) =>
        0.5 * step * Math.Sqrt(state.Integrator.InverseMass[coordinate]) * Math.Abs(state.Gradient[coordinate]);

    // A finite divergence stops expansion at the last density evaluation. The state selected by NUTS
    // can lie elsewhere, and opposite steps can have the same energy increase.
    internal sealed class EndpointRecorder(ILogDensity target) : ILogDensity
    {
        private readonly double[] _last = new double[target.CoordinateCount];
        public int CoordinateCount => target.CoordinateCount;
        internal ReadOnlySpan<double> LastPosition => _last;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            position.CopyTo(_last);
            return target.Evaluate(position, gradient);
        }
    }

    // Both ends of the path are integer numbers of signed steps from the refreshed state.
    internal static (LeapfrogState Before, LeapfrogState After, double SignedStep) Replay(LeapfrogState start,
        NutsTrajectory sampler, NutsTransition transition, EndpointRecorder recorder)
    {
        // Replay evaluates the same target, so snapshot the failed endpoint before trying either direction.
        var endpoint = recorder.LastPosition.ToArray();
        foreach (var signed in new[] { sampler.StepSize, -sampler.StepSize })
        {
            var state = start.Copy();
            for (var i = 0; i < transition.LeapfrogSteps; i++)
            {
                var before = state.Copy();
                if (!state.Integrator.TryStep(state, signed))
                {
                    break;
                }

                var increase = state.EnergyChange(start.Energy);
                if (increase == transition.MaximumEnergyIncrease && state.Position.SequenceEqual(endpoint))
                {
                    return (before, state, signed);
                }

                if (increase > sampler.MaxEnergyIncrease)
                {
                    break;
                }
            }
        }

        throw new InvalidOperationException("Could not reproduce the finite divergence.");
    }

    private static double LocalError(LeapfrogState before, double step, int subdivisions)
    {
        var end = before.Copy();
        for (var i = 0; i < subdivisions; i++)
        {
            if (!end.Integrator.TryStep(end, step / subdivisions))
            {
                return double.PositiveInfinity;
            }
        }

        return Math.Abs(end.EnergyChange(before.Energy));
    }

    // Largest eigenvalue of h² sqrt(W) H sqrt(W), where H is the Hessian of the negative log density.
    internal static double Curvature(ILogDensity target, LeapfrogState state, double step)
    {
        const double Delta = 1e-5;
        var position = state.Position.ToArray();
        var mass = state.Integrator.InverseMass;
        var n = position.Length;
        var plus = new double[n];
        var minus = new double[n];
        var matrix = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            position[i] = state.Position[i] + Delta;
            target.Evaluate(position, plus);
            position[i] = state.Position[i] - Delta;
            target.Evaluate(position, minus);
            position[i] = state.Position[i];
            for (var j = 0; j <= i; j++)
            {
                var value = step * step * Math.Sqrt(mass[i] * mass[j]) * (minus[j] - plus[j]) / (2 * Delta);
                matrix[i * n + j] = matrix[j * n + i] = value;
            }
        }

        return SymmetricEigenDecomposition.ComputeEigenvalues(new ReadOnlyTensorSpan<double>(matrix, [n, n]))[^1];
    }
}
