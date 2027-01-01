// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Benchmarking.Suite;
using Axiotypic.Numerics.DifferentialEquations;

namespace Axiotypic.Numerics.SciPyComparison;

/// <summary>
/// Solves the Lotka-Volterra equations for predators and prey with RK45. Each pair of equations is a separate population.
/// </summary>
internal sealed class DifferentialEquationCase : Case
{
    internal override string Name => "rk45";

    internal override string Unit => "equations";

    internal override int[] Sizes => [2, 200];

    // Each step may be wrong by about 1e-7 of the state, and the errors of many steps add up.
    internal override double Tolerance => 1e-5;

    internal override Dictionary<string, double[]> Inputs(int size) =>
        new() { ["initial"] = [.. Enumerable.Range(0, size).Select(i => i % 2 == 0 ? 4 + ((double)i / size) : 2)] };

    internal override Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads)
    {
        var initial = inputs["initial"];
        var options = new OdeOptions { RelativeTolerance = 1e-7, AbsoluteTolerance = 1e-10, DenseOutput = false };
        return Calculation.Of(() => Ode.Solve(LotkaVolterra, 0, initial, 12, options), solution => solution.Succeeded
            ? solution.FinalState.ToArray()
            : throw new InvalidOperationException($"The solver stopped early: {solution.Status}."));
    }

    private static void LotkaVolterra(double time, ReadOnlySpan<double> state, Span<double> derivative)
    {
        for (var i = 0; i < state.Length; i += 2)
        {
            var (prey, predators) = (state[i], state[i + 1]);
            derivative[i] = prey * (1.5 - predators);
            derivative[i + 1] = predators * (prey - 3);
        }
    }
}
