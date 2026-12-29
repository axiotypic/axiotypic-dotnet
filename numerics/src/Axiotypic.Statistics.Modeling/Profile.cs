// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

/// <summary>One value for each input of a model, such as age 12 in group B. A profile never changes.</summary>
/// <remarks>
/// A profile holds the values that a data frame would hold, before any centering or coding. An <see cref="AnalysisPlan"/>
/// checks the names and the types against its formula.
/// </remarks>
public sealed class Profile
{
    private readonly ImmutableSortedDictionary<string, ProfileValue> _values;

    private Profile(ImmutableSortedDictionary<string, ProfileValue> values) => _values = values;

    /// <summary>Gets a profile with no values. Start here and add each value with <see cref="With"/>.</summary>
    public static Profile Empty { get; } = new(ImmutableSortedDictionary.Create<string, ProfileValue>(StringComparer.Ordinal));

    /// <summary>Gets the names of the inputs that have a value, in ordinal order.</summary>
    public IReadOnlyCollection<string> Names => [.. _values.Keys];

    /// <summary>Copies the profile with a value for one input. It replaces an earlier value for that input.</summary>
    /// <param name="name">The name of the input, which is the name of its column.</param>
    /// <param name="value">The value. Its type must be the element type of the column, so use <c>12d</c> for a double.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text.</exception>
    public Profile With<T>(string name, T value) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(value);
        return With(PlanText.Require(name, nameof(name)), new ProfileValue<T>(value));
    }

    /// <summary>Gets the value of an input. It returns false if there is none, or if it has another type.</summary>
    public bool TryGetValue<T>(string name, [MaybeNullWhen(false)] out T value) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_values.TryGetValue(name, out var found) && found is ProfileValue<T> typed)
        {
            value = typed.Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Lists the names and values in ordinal order of the names, escaping control characters in both.</summary>
    public override string ToString() => string.Join(" and ", _values.Select(item => PlanText.Escape($"{item.Key} = {item.Value}")));

    internal ProfileValue? Find(string name) => _values.GetValueOrDefault(name);

    internal Profile With(string name, ProfileValue value) => new(_values.SetItem(name, value));

    /// <summary>Whether both profiles give the same value to every input. They must have the same names.</summary>
    internal bool Matches(Profile other) => _values.All(item => item.Value.Matches(other._values[item.Key]));
}

/// <summary>A value of a profile. Its type is known only below this class.</summary>
internal abstract class ProfileValue
{
    /// <summary>Gets the type for a message.</summary>
    public abstract string TypeName { get; }

    public abstract bool Matches(ProfileValue other);
}

internal sealed class ProfileValue<T>(T value) : ProfileValue where T : notnull, IEquatable<T>
{
    public T Value { get; } = value;

    public override string TypeName => typeof(T).Name;

    public override bool Matches(ProfileValue other) => other is ProfileValue<T> typed && Value.Equals(typed.Value);

    public override string ToString() => PlanText.Show(Value);
}
