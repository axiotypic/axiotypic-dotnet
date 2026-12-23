// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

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

/// <summary>A consecutive run of coordinates in a flat parameter vector, in declaration order.</summary>
/// <param name="Length">Number of coordinates, which must be positive.</param>
/// <param name="Frozen">Keep these coordinates fixed and exclude their gradients from clipping.</param>
public readonly record struct ParameterBlock(int Length, bool Frozen = false);

/// <summary>An immutable update rule. Use <see cref="Optimizers"/> to create one.</summary>
public sealed class StochasticOptimizer
{
    internal StochasticOptimizer(double learningRate, double firstDecay, double secondDecay, double epsilon)
    {
        LearningRate = learningRate;
        FirstDecay = firstDecay;
        SecondDecay = secondDecay;
        Epsilon = epsilon;
    }

    /// <summary>The step size used when a step supplies no override.</summary>
    public double LearningRate { get; }

    internal double FirstDecay { get; }
    internal double SecondDecay { get; }
    internal double Epsilon { get; }
    internal bool IsAdam => Epsilon > 0;

    /// <summary>Copies finite initial parameters and starts with zero optimizer history.</summary>
    /// <typeparam name="T">Single or double precision. Moment calculations use double precision.</typeparam>
    /// <param name="initial">Nonempty vector. Give each shared parameter just one slot.</param>
    /// <param name="blocks">A partition of the vector with at least one trainable block.
    /// An empty span selects a single trainable block covering the entire vector.</param>
    /// <exception cref="ArgumentException">
    /// The vector is empty or not finite, or the blocks do not cover it exactly with at least one trainable block.
    /// </exception>
    /// <exception cref="NotSupportedException">The type is not float or double.</exception>
    public OptimizerState<T> Start<T>(ReadOnlySpan<T> initial, ReadOnlySpan<ParameterBlock> blocks = default)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (typeof(T) != typeof(double) && typeof(T) != typeof(float))
        {
            throw new NotSupportedException("Use float or double parameters.");
        }

        if (initial.IsEmpty)
        {
            throw new ArgumentException("Supply at least one parameter.", nameof(initial));
        }

        foreach (var value in initial)
        {
            if (!T.IsFinite(value))
            {
                throw new ArgumentException("Every initial parameter must be finite.", nameof(initial));
            }
        }

        ParameterBlock[] layout = blocks.IsEmpty ? [new(initial.Length)] : blocks.ToArray();
        var remaining = initial.Length;
        var trainable = false;
        foreach (var block in layout)
        {
            if (block.Length <= 0 || block.Length > remaining)
            {
                throw new ArgumentException("Block lengths must partition the parameters.", nameof(blocks));
            }

            remaining -= block.Length;
            trainable |= !block.Frozen;
        }

        if (remaining != 0 || !trainable)
        {
            throw new ArgumentException("Cover all parameters and leave at least one block trainable.", nameof(blocks));
        }

        return new OptimizerState<T>(this, initial, layout);
    }
}
