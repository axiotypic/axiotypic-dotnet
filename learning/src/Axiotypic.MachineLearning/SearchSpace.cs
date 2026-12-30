// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>Builds typed settings for comparing plans on the same partitions.</summary>
/// <example>
/// In F#, combine two lists to get one setting for each pair. The second list changes fastest. This grid tries
/// both choices for penalizing the intercept at each ridge penalty. Drawing the grid fits no models.
/// <code language="fsharp">
/// open Axiotypic.MachineLearning
///
/// let penalties = SearchSpace.Grid [ 0.1; 1.; 10. ]
/// let grid = penalties.Cross([ false; true ], fun penalty includeIntercept -&gt; penalty, includeIntercept)
/// let settings = grid.Draw 42UL
/// let first = settings[0] // (0.1, false)
/// let second = settings[1] // (0.1, true)
/// </code>
/// </example>
public static class SearchSpace
{
    /// <summary>Starts a grid with a copy of the values in the supplied order, including duplicates.</summary>
    /// <remarks>Use immutable values. The copy keeps references to objects in the list.</remarks>
    /// <typeparam name="T">Type of the settings for one candidate plan.</typeparam>
    /// <param name="values">Candidate settings in the order in which to try them.</param>
    /// <exception cref="ArgumentException">The list is empty, too long or contains a null or nonfinite value.</exception>
    public static SearchGrid<T> Grid<T>(IReadOnlyList<T> values) where T : notnull
    {
        var copy = CopyAxis(values, 1);
        return new SearchGrid<T>(copy.Length, i => copy[i]);
    }

    /// <summary>Calls the sampler once per trial in order. Equal draws count as separate trials.</summary>
    /// <remarks>Each trial has its own stream. For replay, use only that stream and return immutable settings.
    /// The sampler runs when the settings are drawn, before fitting any plan.</remarks>
    /// <typeparam name="T">Type of the settings for one candidate plan.</typeparam>
    /// <param name="trials">Number of candidate settings to draw, including any repeats.</param>
    /// <param name="sampler">Builds one setting from the random stream for that trial.</param>
    /// <exception cref="ArgumentNullException">The sampler is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The trial count is outside 1 through <see cref="Array.MaxLength"/>.</exception>
    public static SearchSpace<T> Sample<T>(int trials, Func<IRandomSource, T> sampler) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(sampler);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trials);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trials, Array.MaxLength);
        return new SearchSpace<T>(trials, seed => i =>
            sampler(PhiloxStreams.Create(seed, RandomStreamOperation.LearningCandidate, job: i)));
    }

    internal static T[] CopyAxis<T>(IReadOnlyList<T> values, int combinations) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count < 1 || values.Count > Array.MaxLength / combinations)
        {
            throw new ArgumentException("Supply values for a nonempty grid that fits in one array.", nameof(values));
        }

        T[] copy = [.. values];
        for (var i = 0; i < copy.Length; i++)
        {
            if (Invalid(copy[i]))
            {
                throw new ArgumentException($"The setting at index {i} is null or nonfinite.", nameof(values));
            }
        }

        return copy;
    }

    internal static bool Invalid<T>(T value) => value is null || value is double d && !double.IsFinite(d)
        || value is float f && !float.IsFinite(f) || value is Half h && !Half.IsFinite(h);
}
