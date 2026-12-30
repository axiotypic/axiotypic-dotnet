// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>The classes that an outcome can have, in the order of the columns of a probability matrix.</summary>
/// <remarks>
/// <para>Each observation has exactly one of these classes. Declare every class once, including a rare one that some of
/// the data may lack. A class keeps its column even if no row in a test set has it.</para>
/// <para>The order also settles ties. If several classes share the highest probability, the prediction is the one
/// declared first. Two lists are equal if they have the same labels in the same order.</para>
/// <para>Labels are compared character by character, so <c>a</c> and <c>A</c> are two classes. Convert numeric codes to
/// text first, always in the same way.</para>
/// </remarks>
/// <example>
/// The second row has a tie between B and C. B was declared first.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var classes = new ClassLabels("A", "B", "C");
/// int[] columns = classes.EncodeTargets(["C", "A"]); // [2, 0]
/// var probabilities = Tensor.Create(new double[] { 0.5, 0.25, 0.25, 0.2, 0.4, 0.4 }, [2, 3]);
/// string[] labels = classes.PickLabels(probabilities); // ["A", "B"]
/// </code>
/// In F#, pass the labels as a list.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.MachineLearning
///
/// let classes = ClassLabels [ "A"; "B"; "C" ]
/// let observed = [| "C"; "A" |]
/// let columns = classes.EncodeTargets observed // [| 2; 0 |]
/// let values = [| 0.5; 0.25; 0.25; 0.2; 0.4; 0.4 |]
/// let probabilities = Tensor.Create(values, ReadOnlySpan&lt;nativeint&gt;([| 2n; 3n |]))
/// let labels = classes.PickLabels probabilities // [| "A"; "B" |]
/// </code>
/// </example>
public sealed class ClassLabels : IReadOnlyList<string>, IEquatable<ClassLabels>
{
    private readonly string[] _labels;
    private readonly Dictionary<string, int> _columns;

    /// <summary>Copies the labels in the order of their columns.</summary>
    /// <param name="labels">At least two different labels.</param>
    /// <exception cref="ArgumentException">There are fewer than two labels, one is null, or two are equal.</exception>
    public ClassLabels(params IEnumerable<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        _labels = [.. labels];
        if (_labels.Length < 2)
        {
            throw new ArgumentException("Declare at least two classes.", nameof(labels));
        }

        _columns = new(_labels.Length, StringComparer.Ordinal);
        for (var i = 0; i < _labels.Length; i++)
        {
            if (_labels[i] is not { } label)
            {
                throw new ArgumentException($"The class at index {i} is null.", nameof(labels));
            }

            if (!_columns.TryAdd(label, i))
            {
                throw new ArgumentException($"The classes at index {_columns[label]} and {i} are both "
                    + $"'{MessageText.Describe(label)}'.", nameof(labels));
            }
        }
    }

    /// <summary>Gets the number of classes, which is the number of columns in a probability matrix.</summary>
    public int Count => _labels.Length;

    /// <summary>Gets the label of a column.</summary>
    /// <param name="index">Zero-based column.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such column.</exception>
    public string this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _labels.Length);
            return _labels[index];
        }
    }

    /// <summary>Returns the zero-based column of a class, or −1 if the label was not declared.</summary>
    /// <param name="label">The label to find.</param>
    public int IndexOf(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _columns.GetValueOrDefault(label, -1);
    }

    /// <summary>Returns the zero-based column of each observed label, in input order.</summary>
    /// <remarks>The rows need not include every class.</remarks>
    /// <param name="targets">One label per row.</param>
    /// <exception cref="ArgumentException">A label is null or was not declared. The message names the zero-based row, but
    /// does not repeat the label.</exception>
    public int[] EncodeTargets(ReadOnlySpan<string> targets) => EncodeTargets(targets, nameof(targets));

    /// <summary>Returns the class with the highest probability in each row, in input order.</summary>
    /// <remarks>If several classes in a row share the highest probability, this returns the one declared first. Only
    /// probabilities that are exactly equal are a tie.</remarks>
    /// <param name="probabilities">One row per observation and one column per class in the declared order. Each row must
    /// have probabilities from 0 to 1 whose sum is within 0.00001 of 1.</param>
    /// <exception cref="ArgumentException">The matrix has another number of columns, or a row does not hold
    /// probabilities that add up to 1.</exception>
    public string[] PickLabels(ReadOnlyTensorSpan<double> probabilities)
    {
        var picked = new string[ProbabilityRows.CheckShape(probabilities, Count, nameof(probabilities))];
        double[]? buffer = null;
        for (var row = 0; row < picked.Length; row++)
        {
            var values = DenseData.ReadRow(probabilities, row, ref buffer);
            picked[row] = _labels[ProbabilityRows.Pick(values, row, nameof(probabilities))];
        }

        return picked;
    }

    /// <summary>Whether the other list has the same labels in the same order.</summary>
    /// <param name="other">The list to compare with.</param>
    public bool Equals([NotNullWhen(true)] ClassLabels? other) =>
        other is not null && _labels.AsSpan().SequenceEqual(other._labels);

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as ClassLabels);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var label in _labels)
        {
            hash.Add(label, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Whether two lists have the same labels in the same order.</summary>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    public static bool operator ==(ClassLabels? left, ClassLabels? right) =>
        left is null ? right is null : left.Equals(right);

    /// <summary>Whether two lists differ in a label or in their order.</summary>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    public static bool operator !=(ClassLabels? left, ClassLabels? right) => !(left == right);

    /// <summary>Lists the labels in order, separated by commas.</summary>
    public override string ToString() => string.Join(", ", _labels);

    /// <summary>Visits the labels in the order of their columns.</summary>
    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)_labels).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal int[] EncodeTargets(ReadOnlySpan<string> targets, string parameter)
    {
        var encoded = new int[targets.Length];
        for (var row = 0; row < targets.Length; row++)
        {
            // Unknown labels can come from data about people, so the message does not repeat one.
            if (targets[row] is not { } label)
            {
                throw new ArgumentException($"The label at row {row} is null.", parameter);
            }

            if (!_columns.TryGetValue(label, out encoded[row]))
            {
                throw new ArgumentException($"The label at row {row} is not one of the {Count} declared classes.", parameter);
            }
        }

        return encoded;
    }

    // Finds the first declared class that no row has, or null if every class occurs.
    internal string? FindMissing(ReadOnlySpan<int> encoded)
    {
        var occurs = new bool[Count];
        foreach (var column in encoded)
        {
            occurs[column] = true;
        }

        return Array.IndexOf(occurs, false) is var missing and >= 0 ? _labels[missing] : null;
    }
}
