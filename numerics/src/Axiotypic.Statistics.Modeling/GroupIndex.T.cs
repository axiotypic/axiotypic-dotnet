// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Typed keys and row membership on fitted group levels.</summary>
public sealed class GroupIndex<T> : GroupIndex where T : notnull, IEquatable<T>
{
    internal GroupIndex(string name, CategoryLookup<T> levels, int[] codes) : base(name, codes) => Levels = levels;

    /// <summary>Gets the fitted lookup and its equality rules.</summary>
    public CategoryLookup<T> Levels { get; }
    /// <summary>Gets the ordered keys, including any without observations.</summary>
    public IReadOnlyList<T> Keys => Levels.Keys;
    /// <inheritdoc/>
    public override int Count => Keys.Count;

    /// <summary>Maps prediction rows to these fitted levels. Unseen and missing keys are errors.</summary>
    public GroupIndex<T> Map(ReadOnlySpan<T> values) => new(Name, Levels, Encode(Name, Levels, values));

    /// <summary>Maps prediction keys, extending a copy of the levels for previously unseen groups.</summary>
    /// <remarks>The fitted keys keep their positions. New keys follow in first occurrence order. Missing keys fail.</remarks>
    public GroupIndex<T> MapIncludingNew(ReadOnlySpan<T> values)
    {
        var levels = Levels.Extend(values);
        return new(Name, levels, Encode(Name, levels, values));
    }

    /// <inheritdoc/>
    public override bool SharesLevels(GroupIndex other) => other is GroupIndex<T> typed && typed.Levels == Levels;

    internal override Type KeyType => typeof(T);

    internal override GroupIndex MapSeries(IReadOnlySeries series, string parameter)
    {
        var keys = series.RequireType<T>(Name, parameter).AsReadOnlySpan();
        return keys.IsEmpty ? WithoutRows() : new GroupIndex<T>(Name, Levels, Encode(Name, Levels, keys, parameter));
    }

    internal override object LevelsIdentity => Levels;

    internal override bool CanMatch(DesignInput input) => input.ItemType == typeof(T) &&
        (input is not CategoricalInput<T> factor || Keys.Any(key => factor.Levels.IndexOf(key) >= 0));

    // The usual text of a date leaves out part of a second, so two keys could look the same. The types that allow a
    // missing date also use the current culture.
    internal override string KeyText(int index) => Keys[index] switch
    {
        DateTime key => key.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset key => key.ToString("O", CultureInfo.InvariantCulture),
        NaValue<DateTime> key => key.Value.ToString("O", CultureInfo.InvariantCulture),
        NaValue<DateTimeOffset> key => key.Value.ToString("O", CultureInfo.InvariantCulture),
        IFormattable key => key.ToString(null, CultureInfo.InvariantCulture),
        var key => key.ToString() ?? "",
    };

    internal override GroupIndex SelectRows(ReadOnlySpan<int> rows) =>
        new GroupIndex<T>(Name, Levels, NumericInput.SelectRows(Codes, rows));

    internal override GroupIndex WithoutRows() => new GroupIndex<T>(Name, Levels, []);
    internal override void CheckSaved() => SavedKeyType.Check(Name, Levels);
    internal override void Write(Utf8JsonWriter writer) => SavedKeyType.Of<T>(Name).Write(writer, this);
}
