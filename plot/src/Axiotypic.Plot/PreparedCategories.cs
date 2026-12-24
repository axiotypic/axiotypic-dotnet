// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>The categories of an axis or of a layer, in order. It is always a <see cref="PreparedCategories{T}"/>.</summary>
/// <remarks>The position of a category is its place in this list. It is also its place on the axis, where a band is 1 wide.</remarks>
/// <param name="keys">The categories, as one column called <c>key</c>.</param>
/// <param name="texts">The text to show for each category. No two are the same.</param>
internal abstract class PreparedCategories(PreparedColumn keys, ImmutableArray<string> texts)
{
    public PreparedColumn Keys { get; } = keys;

    public ImmutableArray<string> Texts { get; } = texts;

    public abstract Type ValueType { get; }
}

/// <inheritdoc cref="PreparedCategories"/>
internal sealed class PreparedCategories<T> : PreparedCategories
    where T : notnull
{
    // Shown for a missing value that a set lists as a category and gives no label.
    private const string MissingText = "NA";

    private readonly Func<T, int> _indexOfPresent;
    private readonly int _missingIndex;

    private PreparedCategories(Column<T> keys, ImmutableArray<string> texts, Func<T, int> indexOfPresent, int missingIndex)
        : base(new PreparedColumn<T>("key", keys), texts)
    {
        Values = keys.Values;
        _indexOfPresent = indexOfPresent;
        _missingIndex = missingIndex;
    }

    public override Type ValueType => typeof(T);

    public ImmutableArray<T> Values { get; }

    /// <summary>Takes the declared categories in their order, or the distinct values in the order that they first appear.</summary>
    public static PreparedCategories<T> Create(Column<T> column)
    {
        return column.Categories is IEnumerable<T> declared ? CreateDeclared(column, [.. declared]) : CreateFound(column);
    }

    /// <summary>Returns the position of the category of a row, or -1 when it has none. Use this for every row of a column.</summary>
    /// <remarks>A column can treat a value as missing for a reason that the value itself does not show.</remarks>
    public int IndexOf(Column<T> column, int row)
    {
        var value = column.Values[row];
        return column.IsValid(row) || Column<T>.IsMissing(value) ? IndexOf(value) : -1;
    }

    /// <summary>Returns the position of a category, or -1 for a value that is not one.</summary>
    public int IndexOf(T value)
    {
        return Column<T>.IsMissing(value) ? _missingIndex : _indexOfPresent(value);
    }

    private static PreparedCategories<T> CreateDeclared(Column<T> column, ImmutableArray<T> declared)
    {
        // The column counts only the categories that are not missing. An unordered set can list a missing one among them.
        var keys = Column.Share(declared);
        var places = new List<int>(declared.Length);
        var missing = -1;
        for (var i = 0; i < declared.Length; i++)
        {
            if (keys.IsValid(i))
            {
                places.Add(i);
            }
            else
            {
                missing = i;
            }
        }

        return new(keys, FindTexts(column, declared), value => column.CategoryOf(value) is >= 0 and var index ? places[index] : -1, missing);
    }

    private static PreparedCategories<T> CreateFound(Column<T> column)
    {
        // The hash of a number or a date is public and drops all but 32 bits, so data can hold many values with the same one.
        // Every lookup would then search them all. A sorted tree has no such case. Text has a hash with a secret seed.
        IDictionary<T, int> places = CategoryHash.IsPublic(typeof(T))
            ? new SortedDictionary<T, int>()
            : new Dictionary<T, int>();
        var found = ImmutableArray.CreateBuilder<T>();
        for (var row = 0; row < column.Values.Length; row++)
        {
            if (column.IsValid(row) && places.TryAdd(column.Values[row], found.Count))
            {
                found.Add(column.Values[row]);
            }
        }

        var keys = found.DrainToImmutable();
        return new(Column.Share(keys), FindTexts(column, keys), value => places.TryGetValue(value, out var place) ? place : -1, -1);
    }

    private static ImmutableArray<string> FindTexts(Column<T> column, ImmutableArray<T> keys)
    {
        var plain = ImmutableArray.CreateRange(keys, Format);
        var shown = ImmutableArray.CreateRange(keys.Select((key, i) => column.LabelOf(key) ?? plain[i]));
        var uses = shown.CountBy(text => text, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);

        // Two categories can have the same label. Add the category itself, so that a reader can tell them apart. If that is not
        // enough, add the place in the list.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return ImmutableArray.CreateRange(shown.Select((text, i) =>
        {
            text = uses[text] > 1 && text != plain[i] ? $"{text} ({plain[i]})" : text;
            while (!seen.Add(text))
            {
                text = string.Create(CultureInfo.InvariantCulture, $"{text} #{i + 1}");
            }

            return text;
        }));

        static string Format(T key)
        {
            if (Column<T>.IsMissing(key))
            {
                return MissingText;
            }

            // Some types that can be missing write the value inside in the current culture. So take it out first.
            return Convert.ToString(key is INaValue inner ? inner.Value : key, CultureInfo.InvariantCulture) ?? "";
        }
    }
}

/// <summary>Knows which types have a hash that a caller can predict.</summary>
internal static class CategoryHash
{
    /// <summary>Says whether data can hold many values of a type with the same hash. All these types can be sorted.</summary>
    public static bool IsPublic(Type type)
    {
        // A type that can be missing has the hash of the value inside.
        if (type.IsGenericType && type.IsAssignableTo(typeof(INaValue)))
        {
            return IsPublic(type.GenericTypeArguments[0]);
        }

        return NumberReader.Types.Contains(type)
            || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan) || type == typeof(TimeOnly)
            || type == typeof(DateTime64) || type == typeof(Guid);
    }
}

/// <summary>A named column of categories. Each row has a place on the axis, which is the position of its category.</summary>
/// <param name="Name">The name of the column.</param>
/// <param name="Values">The categories, in the caller's own type.</param>
/// <param name="Positions">The position of each row, or -1 for a row that is missing.</param>
internal sealed record PreparedCategoryColumn<T>(string Name, Column<T> Values, ImmutableArray<int> Positions) : PreparedColumn(Name)
    where T : notnull
{
    /// <inheritdoc/>
    public override ExactNumber ReadExact(int row)
    {
        return ExactNumber.FromInteger(Positions[row]);
    }
}

/// <summary>Each row of the channels stands for a set of the caller's rows, which can be empty.</summary>
/// <param name="Offsets">Where each set starts in <paramref name="Rows"/>, and then where the last one ends.</param>
/// <param name="Rows">The caller's rows, one set after another. A set goes from its lowest row to its highest.</param>
internal sealed record RowSetSource(ImmutableArray<int> Offsets, ImmutableArray<int> Rows) : SourceMap;
