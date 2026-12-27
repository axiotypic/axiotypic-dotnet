// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Creates reusable stochastic gradient update rules. Each call to Start owns independent state.</summary>
public static class Optimizers
{
    /// <summary>Creates stochastic gradient descent with optional classical momentum.</summary>
    /// <param name="learningRate">Positive finite step size.</param>
    /// <param name="momentum">Velocity decay in [0, 1). Zero gives plain gradient descent.</param>
    /// <remarks>Accumulate v = momentum × v + gradient, then subtract learningRate × v.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A setting is outside its range.</exception>
    public static StochasticOptimizer Sgd(double learningRate, double momentum = 0)
    {
        CheckPositive(learningRate, nameof(learningRate));
        CheckDecay(momentum, nameof(momentum));
        return new StochasticOptimizer(learningRate, momentum, 0, 0);
    }

    /// <summary>Creates Adam with bias correction for both moments and epsilon outside the square root.</summary>
    /// <param name="learningRate">Positive finite step size.</param>
    /// <param name="beta1">First moment decay in [0, 1).</param>
    /// <param name="beta2">Second moment decay in [0, 1).</param>
    /// <param name="epsilon">Positive finite addition to the bias-corrected root mean square.</param>
    /// <exception cref="ArgumentOutOfRangeException">A setting is outside its range.</exception>
    public static StochasticOptimizer Adam(double learningRate = 0.001, double beta1 = 0.9,
        double beta2 = 0.999, double epsilon = 1e-8)
    {
        CheckPositive(learningRate, nameof(learningRate));
        CheckDecay(beta1, nameof(beta1));
        CheckDecay(beta2, nameof(beta2));
        CheckPositive(epsilon, nameof(epsilon));
        return new StochasticOptimizer(learningRate, beta1, beta2, epsilon);
    }

    internal static void CheckPositive(double value, string name)
    {
        if (!(value > 0 && double.IsFinite(value)))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a positive finite value.");
        }
    }

    private static void CheckDecay(double value, string name)
    {
        if (!(value >= 0 && value < 1))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a decay in [0, 1).");
        }
    }
}
