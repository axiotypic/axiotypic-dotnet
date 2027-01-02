// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.Optimization;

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

    /// <summary>Returns whether <see cref="Start{T}"/> accepts parameters of type <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The type of the parameters and gradients.</typeparam>
    /// <returns>True for float and double. For any other type, <see cref="Start{T}"/> throws
    /// <see cref="NotSupportedException"/>.</returns>
    /// <remarks>The answer is the same for every update rule. Other operations can support other types.</remarks>
    public static bool IsSupported<T>() where T : struct, IFloatingPointIeee754<T> =>
        typeof(T) == typeof(double) || typeof(T) == typeof(float);

    /// <summary>Starts with copies of the finite parameters and block layout and zero optimizer history.</summary>
    /// <typeparam name="T">Single or double precision. Generic code can check <see cref="IsSupported{T}"/> first.
    /// Moment calculations use double precision.</typeparam>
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
        if (!IsSupported<T>())
        {
            throw new NotSupportedException("Use float or double parameters.");
        }

        if (initial.IsEmpty)
        {
            throw new ArgumentException("Supply at least one parameter.", nameof(initial));
        }

        // Every block must contain a parameter. Reject oversized layouts before copying them.
        if (blocks.Length > initial.Length)
        {
            throw new ArgumentException("There are more blocks than parameters.", nameof(blocks));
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
