// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Named numbers, text and true or false values of a method, such as its settings. It never changes.</summary>
/// <remarks>
/// Modeling saves these values and does not know what they mean. The method that wrote them checks them when it reads them.
/// </remarks>
public sealed class MethodValues
{
    private readonly ImmutableSortedDictionary<string, object> _values;

    private MethodValues(ImmutableSortedDictionary<string, object> values) => _values = values;

    /// <summary>Gets a set with no values. Start here and add each value with <see cref="With(string, double)"/>.</summary>
    public static MethodValues Empty { get; } = new(ImmutableSortedDictionary.Create<string, object>(StringComparer.Ordinal));

    /// <summary>Gets the names in ordinal order.</summary>
    public IReadOnlyCollection<string> Names => [.. _values.Keys];

    /// <summary>Copies the values with a number. It replaces an earlier value with that name.</summary>
    /// <param name="name">The name of the value.</param>
    /// <param name="value">A finite number. A double holds each whole number up to 2^53 exactly. If a method has no number to
    /// give, use text to say why.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number is not finite.</exception>
    public MethodValues With(string name, double value)
    {
        // Zero has two signs that mean the same here, so keep one of them.
        return double.IsFinite(value) ? Set(name, value + 0.0)
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The number must be finite.");
    }

    /// <summary>Copies the values with a true or false value. It replaces an earlier value with that name.</summary>
    /// <param name="name">The name of the value.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    public MethodValues With(string name, bool value) => Set(name, value);

    /// <summary>Copies the values with text. It replaces an earlier value with that name.</summary>
    /// <param name="name">The name of the value.</param>
    /// <param name="value">Text that is not blank.</param>
    /// <exception cref="ArgumentException">The name or the text is blank or is not valid text.</exception>
    public MethodValues With(string name, string value) => Set(name, PlanText.Require(value, nameof(value)));

    /// <summary>Gets a number. It returns false if there is no value with that name, or if it is not a number.</summary>
    public bool TryGetNumber(string name, out double value) => TryGet(name, out value);

    /// <summary>Gets a true or false value. It returns false if there is no value with that name, or if it has another type.</summary>
    /// <param name="name">The name of the value.</param>
    /// <param name="value">The value. Read it only if the method returns true.</param>
    public bool TryGetBoolean(string name, out bool value) => TryGet(name, out value);

    /// <summary>Gets text. It returns false if there is no value with that name, or if it is not text.</summary>
    public bool TryGetText(string name, [NotNullWhen(true)] out string? value) => TryGet(name, out value);

    /// <summary>Lists the names and values in ordinal order of the names, in the same form in every culture.</summary>
    /// <remarks>Each control character is an escape, such as \u000A for a line feed.</remarks>
    public override string ToString() =>
        string.Join(" and ", _values.Select(item => $"{PlanText.Escape(item.Key)} = {PlanText.Show(item.Value)}"));

    /// <summary>Gets each name with its value, which is a double, a bool or a string.</summary>
    internal IEnumerable<KeyValuePair<string, object>> Items => _values;

    internal bool Contains(string name) => _values.ContainsKey(name);

    private MethodValues Set(string name, object value) => new(_values.SetItem(PlanText.Require(name, nameof(name)), value));

    private bool TryGet<T>(string name, [MaybeNullWhen(false)] out T value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_values.TryGetValue(name, out var found) && found is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }
}
