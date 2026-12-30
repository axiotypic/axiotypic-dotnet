// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>A finite grid of settings in input order. Create one with <see cref="SearchSpace.Grid{T}"/>.</summary>
/// <typeparam name="T">The settings at one grid position.</typeparam>
public sealed class SearchGrid<T> : SearchSpace<T> where T : notnull
{
    private readonly Func<int, T> _at;

    internal SearchGrid(int count, Func<int, T> at) : base(count, _ => at) => _at = at;

    /// <summary>Pairs each existing setting with every new value. The new values vary fastest.</summary>
    /// <remarks>Copies the new list. Use immutable values and a deterministic function. The function runs
    /// when a position is drawn, so a short sample need not build the whole grid.</remarks>
    /// <typeparam name="TValue">Type of the new values to combine with the grid.</typeparam>
    /// <typeparam name="TResult">Type of a setting after combining the values.</typeparam>
    /// <param name="values">The values to pair with each existing grid position.</param>
    /// <param name="combine">Builds a setting from an existing setting and one new value.</param>
    /// <exception cref="ArgumentException">The function is null, a value is null or nonfinite, or the product
    /// is empty or too large for one array.</exception>
    public SearchGrid<TResult> Cross<TValue, TResult>(IReadOnlyList<TValue> values, Func<T, TValue, TResult> combine)
        where TValue : notnull where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(combine);
        var copy = SearchSpace.CopyAxis(values, Count);
        return new SearchGrid<TResult>(Count * copy.Length, i => combine(_at(i / copy.Length), copy[i % copy.Length]));
    }

    /// <summary>Draws up to the requested number of grid positions uniformly without replacement.</summary>
    /// <remarks>Stops when every position has been drawn. Equal settings at different positions can both appear.
    /// Increasing the limit preserves the earlier draws for a given seed.</remarks>
    /// <param name="trials">Maximum number of distinct grid positions to try.</param>
    /// <exception cref="ArgumentOutOfRangeException">The trial limit is not positive.</exception>
    public SearchSpace<T> Sample(int trials)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        return new SearchSpace<T>(Math.Min(trials, Count), seed =>
        {
            // Partial Fisher-Yates shuffle. Store only swaps affecting positions still available to draw.
            var swaps = new Dictionary<int, int>(SeededEqualityComparer<int>.Instance);
            return i =>
            {
                var random = PhiloxStreams.Create(seed, RandomStreamOperation.LearningCandidate, run: 1, job: i);
                var j = random.NextInt32(i, Count);
                var chosen = swaps.GetValueOrDefault(j, j);
                if (j != i)
                {
                    swaps[j] = swaps.GetValueOrDefault(i, i);
                }

                swaps.Remove(i);
                return _at(chosen);
            };
        });
    }
}
