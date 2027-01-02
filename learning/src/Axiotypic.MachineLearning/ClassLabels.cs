// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>The classes that an outcome can have, in a fixed order.</summary>
/// <remarks>
/// <para>
/// The order in which you declare the classes is the order of the probability columns, and of the rows and columns of a
/// confusion matrix. It never depends on which classes occur in the data. To put a class first, declare it first.
/// </para>
/// <para>
/// A row has exactly one class. The class with the largest probability is the predicted one. If several classes share
/// the largest probability exactly, the one declared first wins.
/// </para>
/// <para>
/// Labels match exactly, including case and spaces. Two instances are equal if they have the same labels in the same
/// order.
/// </para>
/// </remarks>
/// <example>
/// The three classes keep these positions, even in data that has no row with the class high.
/// <code>
/// using Axiotypic.MachineLearning;
///
/// var risk = new ClassLabels("low", "medium", "high");
/// int column = risk.IndexOf("high");                   // 2
/// int[] codes = risk.EncodeTargets(["medium", "low"]); // [1, 0]
/// </code>
/// <code language="fsharp">
/// open Axiotypic.MachineLearning
///
/// let risk = ClassLabels("low", "medium", "high")
/// let column = risk.IndexOf "high"        // 2
/// let observed = [| "medium"; "low" |]
/// let codes = risk.EncodeTargets observed // [| 1; 0 |]
/// </code>
/// </example>
public sealed record ClassLabels
{
    private readonly Dictionary<string, int> _positions;

    /// <summary>Declares the classes in order. It copies the labels.</summary>
    /// <param name="labels">At least two different labels. None can be blank.</param>
    /// <exception cref="ArgumentException">There are fewer than two labels, one is null or blank, or two are the
    /// same.</exception>
    public ClassLabels(params string[] labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        string[] copy = [.. labels];
        if (copy.Length < 2)
        {
            throw new ArgumentException("Declare at least two classes.", nameof(labels));
        }

        _positions = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
        for (var position = 0; position < copy.Length; position++)
        {
            if (string.IsNullOrWhiteSpace(copy[position]))
            {
                throw new ArgumentException($"The class at position {position} has no label.", nameof(labels));
            }

            if (!_positions.TryAdd(copy[position], position))
            {
                throw new ArgumentException($"The classes at positions {_positions[copy[position]]} and {position} have "
                    + $"the same label, '{MessageText.Describe(copy[position])}'.", nameof(labels));
            }
        }

        Labels = ImmutableCollectionsMarshal.AsImmutableArray(copy);
    }

    /// <summary>Gets the labels in the order of their declaration.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>Gets the number of classes, which is at least two.</summary>
    public int Count => _positions.Count;

    /// <summary>Returns the zero-based position of a class, or -1 if the label is not one of the declared
    /// ones.</summary>
    /// <param name="label">The label to find, with the same case and spaces as in the declaration.</param>
    public int IndexOf(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _positions.GetValueOrDefault(label, -1);
    }

    /// <summary>Returns the zero-based position of the class of each row.</summary>
    /// <remarks>Rows can have any mix of the declared classes. A class without a row keeps its position.</remarks>
    /// <param name="targets">One declared label per row.</param>
    /// <exception cref="ArgumentException">A label is null or is not one of the declared ones. The message gives its
    /// row but does not repeat the label.</exception>
    public int[] EncodeTargets(ReadOnlySpan<string> targets) => Encode(targets, nameof(targets));

    /// <summary>Whether the other instance has the same labels in the same order.</summary>
    /// <param name="other">The classes to compare with.</param>
    public bool Equals(ClassLabels? other) =>
        ReferenceEquals(this, other)
        || (other is not null && Labels.SequenceEqual(other.Labels, StringComparer.Ordinal));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var label in Labels)
        {
            hash.Add(label, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns the labels in order, separated by commas.</summary>
    public override string ToString() => string.Join(", ", Labels);

    internal int[] Encode(ReadOnlySpan<string> targets, string parameter)
    {
        var encoded = new int[targets.Length];
        for (var row = 0; row < encoded.Length; row++)
        {
            if (targets[row] is not { } label)
            {
                throw new ArgumentException($"The label at row {row} is null.", parameter);
            }

            if (!_positions.TryGetValue(label, out encoded[row]))
            {
                // The label can be data about a person, so the message does not repeat it.
                throw new ArgumentException($"The label at row {row} is not one of the declared classes.", parameter);
            }
        }

        return encoded;
    }

    // Returns the position of a declared class. A label that is not one of them is an error, which does not repeat it.
    internal int Find(string label, string parameter)
    {
        ArgumentNullException.ThrowIfNull(label, parameter);
        return _positions.TryGetValue(label, out var position) ? position
            : throw new ArgumentException("The label is not one of the declared classes.", parameter);
    }

    // The first of the largest probabilities wins, so an exact tie goes to the class declared first.
    internal static int Decide(ReadOnlySpan<double> probabilities)
    {
        var best = 0;
        for (var position = 1; position < probabilities.Length; position++)
        {
            if (probabilities[position] > probabilities[best])
            {
                best = position;
            }
        }

        return best;
    }

    // Names the classes at some positions, in declared order, for a message. Two long labels can look the same once they
    // are shortened, so those also get their positions.
    internal string Describe(IReadOnlyList<int> positions)
    {
        const int MostNamed = 10;
        var names = string.Join(", ", positions.Take(MostNamed).Select(Name));
        var more = positions.Count > MostNamed
            ? string.Create(CultureInfo.InvariantCulture, $" and {positions.Count - MostNamed} more")
            : "";
        return $"{(positions.Count == 1 ? "class" : "classes")} {names}{more}";

        string Name(int position)
        {
            var place = Labels[position].Length > MessageText.MaxLength
                ? string.Create(CultureInfo.InvariantCulture, $" at position {position}")
                : "";
            return $"'{MessageText.Describe(Labels[position])}'{place}";
        }
    }
}
