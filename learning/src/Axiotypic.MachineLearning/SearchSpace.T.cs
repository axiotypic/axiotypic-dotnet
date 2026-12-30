// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>Settings to try in one search. Create a grid or supply a sampler through <see cref="SearchSpace"/>.</summary>
/// <typeparam name="T">The settings used to build one candidate plan.</typeparam>
public class SearchSpace<T> where T : notnull
{
    private readonly Func<ulong, Func<int, T>> _start;

    internal SearchSpace(int count, Func<ulong, Func<int, T>> start)
    {
        Count = count;
        _start = start;
    }

    /// <summary>Gets the actual number of candidates, including any duplicate settings.</summary>
    public int Count { get; }

    /// <summary>Returns the settings in candidate order for the given run seed, without fitting.</summary>
    /// <remarks>Each call starts fresh. Use the same seed and the same deterministic functions to replay a search.</remarks>
    /// <param name="seed">Seed of the whole run. Reuse it to reproduce the draw.</param>
    /// <param name="cancellationToken">Requests cancellation while drawing settings.</param>
    /// <exception cref="InvalidOperationException">A function threw or produced a null or nonfinite setting.</exception>
    public IReadOnlyList<T> Draw(ulong seed, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var next = _start(seed);
        var settings = new T[Count];
        for (var i = 0; i < settings.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                settings[i] = next(i);
            }
            catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException($"Drawing the settings at index {i} failed: {error.Message}", error);
            }

            if (SearchSpace.Invalid(settings[i]))
            {
                throw new InvalidOperationException($"The settings at index {i} are null or nonfinite.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return ImmutableCollectionsMarshal.AsImmutableArray(settings);
    }
}
