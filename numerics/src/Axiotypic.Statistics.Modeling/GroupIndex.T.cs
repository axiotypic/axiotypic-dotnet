// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Typed keys and row membership on fitted group levels.</summary>
public sealed class GroupIndex<T> : GroupIndex where T : notnull, IEquatable<T>
{
    // NaValue<T> writes its value in the current culture, so the value is formatted on its own. Another type that can be
    // missing keeps the text that it chose.
    private static readonly bool s_isOptional = typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(NaValue<>);

    internal GroupIndex(string name, CategoryLookup<T> levels, int[] codes) : base(name, codes) => Levels = levels;

    /// <summary>Gets the fitted lookup and its equality rules.</summary>
    public CategoryLookup<T> Levels { get; }
    /// <summary>Gets the ordered keys, including any without observations.</summary>
    public IReadOnlyList<T> Keys => Levels.Keys;
    /// <inheritdoc/>
    public override int Count => Keys.Count;

    /// <summary>Maps prediction rows to these fitted levels. Unseen and missing keys are errors.</summary>
    /// <exception cref="ArgumentException">The input contains a missing or unknown key.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty.</exception>
    public GroupIndex<T> Map(ReadOnlySpan<T> values) => new(Name, Levels, Encode(Name, Levels, values));

    /// <summary>Maps prediction keys, extending a copy of the levels for previously unseen groups.</summary>
    /// <remarks>The fitted keys keep their positions. New keys follow in first occurrence order. Missing keys fail.</remarks>
    /// <example>
    /// The training keys remain in positions 0 and 1. Both occurrences of the new school C get
    /// code 2. Use <see cref="Map"/> when every key must already be known.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var school = Series.Create(["B", "A", "B"], name: "school");
    /// var groups = GroupIndex.Create(school, ["A", "B"]);
    /// var next = groups.MapIncludingNew(["C", "B", "C"]);
    /// int originalCount = groups.Count; // 2
    /// var codes = next.Codes; // [2, 1, 2]
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let school = Series.Create([| "B"; "A"; "B" |], name = "school")
    /// let groups = GroupIndex.Create(school, [| "A"; "B" |])
    /// let next = groups.MapIncludingNew(ReadOnlySpan [| "C"; "B"; "C" |])
    /// let codes = next.Codes.ToArray() // [| 2; 1; 2 |]
    /// </code>
    /// </example>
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
        var keys = FrameSeries<T>.Values(series.RequireType<T>(Name, parameter), parameter);
        return keys.IsEmpty ? WithoutRows() : new GroupIndex<T>(Name, Levels, Encode(Name, Levels, keys, parameter));
    }

    internal override object LevelsIdentity => Levels;

    internal override bool CanMatch(DesignInput input) => input.ItemType == typeof(T) &&
        (input is not CategoricalInput<T> factor || Keys.Any(key => factor.Levels.IndexOf(key) >= 0));

    internal override string KeyText(int index) => Text(
        s_isOptional && Keys[index] is INaValue { HasValue: true } key ? key.Value : Keys[index]);

    // The usual text of a date and time leaves out part of a second, so two keys could look the same. The usual text of a
    // date alone puts the month first.
    private static string Text(object key) => key switch
    {
        DateTime or DateTimeOffset or DateOnly => ((IFormattable)key).ToString("O", CultureInfo.InvariantCulture),
        IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
        _ => key.ToString() ?? "",
    };

    internal override GroupIndex SelectRows(ReadOnlySpan<int> rows) =>
        new GroupIndex<T>(Name, Levels, NumericInput.SelectRows(Codes, rows));

    internal override GroupIndex WithoutRows() => new GroupIndex<T>(Name, Levels, []);
    internal override void CheckSaved() => SavedKeyType.Check(Name, Levels);
    internal override void Write(Utf8JsonWriter writer) => SavedKeyType.Of<T>(Name).Write(writer, this);
}
