// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The numbers that a file has for the result of one simulated study.</summary>
public sealed class SavedStudyResult
{
    private readonly IReadOnlyDictionary<string, int> _positions;
    private readonly ReadOnlyMemory<double> _numbers;

    /// <param name="positions">The place of each name in the numbers. All studies of a file share it.</param>
    /// <param name="numbers">The numbers of this study.</param>
    internal SavedStudyResult(IReadOnlyDictionary<string, int> positions, ReadOnlyMemory<double> numbers) =>
        (_positions, _numbers) = (positions, numbers);

    /// <summary>Gets a number by the name that <see cref="StudyValue{TResult}"/> gave it.</summary>
    /// <param name="name">The name. Upper and lower case differ.</param>
    /// <exception cref="KeyNotFoundException">The file has no number with this name. <see cref="SavedStudies.ValueNames"/> lists
    /// those that it has.</exception>
    public double this[string name] => _positions.TryGetValue(name, out var position)
        ? _numbers.Span[position]
        : throw new KeyNotFoundException($"The file has no number with the name '{name}'. It has {string.Join(", ", _positions.Keys)}.");
}
