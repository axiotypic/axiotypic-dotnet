// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Modeling;

/// <summary>One named value for each predictor, such as age 12 in group B. A profile does not change after creation.</summary>
/// <remarks>The values are raw data, before any centering or coding. Each study applies its own rules to them.</remarks>
public sealed class Profile
{
    private readonly Dictionary<string, StudyColumn> _byName;

    // The caller has checked that each name is different and each value is present and finite.
    internal Profile(ImmutableArray<StudyColumn> values)
    {
        Values = values;
        _byName = values.ToDictionary(value => value.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the profile with no values.</summary>
    public static Profile Empty { get; } = new([]);

    // Each column has one row.
    internal ImmutableArray<StudyColumn> Values { get; }

    /// <summary>Returns a copy with one more value.</summary>
    /// <param name="name">The name of the predictor.</param>
    /// <param name="value">The raw value. Its type must be the element type of the predictor, so use 12d for a double.</param>
    /// <exception cref="ArgumentException">
    /// The name is blank or already has a value, or the value is missing or not finite.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The type is not text, true or false, or a number that a saved schema can hold.
    /// </exception>
    public Profile With<T>(string name, T value) where T : notnull, IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);
        if (Find(name) is not null)
        {
            throw new ArgumentException($"The profile already has a value for '{name}'.", nameof(name));
        }

        var column = StudyColumn.Single(name, value)
            ?? throw new NotSupportedException($"A profile cannot hold the type {typeof(T).Name} for '{name}'.");
        return column.KeyAt(0) is null || (column.IsNumeric && !double.IsFinite(column.NumberAt(0)))
            ? throw new ArgumentException($"The value for '{name}' must be present and finite.", nameof(value))
            : new Profile(Values.Add(column));
    }

    /// <summary>Lists the values in the order in which they were added, such as "age = 12, group = B".</summary>
    public override string ToString() => string.Join(", ", Values.Select(value =>
        string.Create(CultureInfo.InvariantCulture, $"{value.Name} = {value.KeyAt(0)}")));

    internal StudyColumn? Find(string name) => _byName.GetValueOrDefault(name);

    // The order of the values does not matter.
    internal bool HasSameValues(Profile other) => Values.Length == other.Values.Length &&
        Values.All(value => other.Find(value.Name) is { } match && value.KeyAt(0)!.Equals(match.KeyAt(0)));
}
