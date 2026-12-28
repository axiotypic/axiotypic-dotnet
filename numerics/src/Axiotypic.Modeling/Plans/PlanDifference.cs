// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling.Plans;

/// <summary>One thing that differs between two plans.</summary>
/// <remarks>
/// It says what differs, and not whether that matters. A new center can leave an estimand as it was and still change what a
/// prior means, so a person has to decide.
/// </remarks>
public sealed class PlanDifference
{
    // A plan can come from someone else, so its names and values can be long.
    private const int MostShown = 60;

    // How much equal text to show before the first difference, if that is too far along to show the start.
    private const int MostContext = 20;

    // Every field of the file but its format and version.
    private static readonly (string Name, PlanPart Part)[] s_fields =
    [
        ("id", PlanPart.Id), ("response", PlanPart.Response), ("intercept", PlanPart.Intercept), ("inputs", PlanPart.Input),
        ("terms", PlanPart.Term), ("units", PlanPart.Unit), ("sample", PlanPart.Sample), ("estimands", PlanPart.Estimand),
        ("methods", PlanPart.Method),
    ];

    private PlanDifference(PlanPart part, string? name, string? field, string? earlier, string? later) =>
        (Part, Name, Field, Earlier, Later) = (part, name, field, earlier, later);

    /// <summary>Gets the part of the plan that differs.</summary>
    public PlanPart Part { get; }

    /// <summary>
    /// Gets the name of the input, estimand or method, or null if the part has none. A unit has the name of its input. An
    /// interaction has the names of both inputs with a colon between them.
    /// </summary>
    public string? Name { get; }

    /// <summary>Gets the place within the part, such as <c>settings.level</c>, or null if all of the part differs.</summary>
    /// <remarks>
    /// The names are those in the file of a plan. If only the order of the inputs, terms, units, estimands or methods differs,
    /// this is <c>order</c> and <see cref="Name"/> is null. The two values list the names in order. If two terms have
    /// the same name, each term appears as an array of its inputs instead.
    /// </remarks>
    public string? Field { get; }

    /// <summary>Gets the value in the earlier plan as JSON, or null if that plan has none.</summary>
    /// <remarks>Text has quotation marks, so that the text "1" and the number 1 differ.</remarks>
    public string? Earlier { get; }

    /// <summary>Gets the value in the later plan as JSON, or null if that plan has none.</summary>
    public string? Later { get; }

    /// <summary>Lists what differs between two plans, in the order of the file of a plan.</summary>
    /// <returns>The differences. There are none only if the two plans have the same file.</returns>
    /// <param name="earlier">The plan to start from, such as the one in <see cref="ParentRun.Plan"/>.</param>
    /// <param name="later">The plan to compare with it.</param>
    public static IReadOnlyList<PlanDifference> Find(AnalysisPlan earlier, AnalysisPlan later)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(later);
        if (ReferenceEquals(earlier, later))
        {
            return [];
        }

        // The file has everything in a plan, in one form. A comparison of the files therefore cannot miss a part.
        using var first = PlanFormat.Parse(earlier);
        using var second = PlanFormat.Parse(later);
        var found = new List<PlanDifference>();
        foreach (var (name, part) in s_fields)
        {
            var (before, after) = (Get(first, name), Get(second, name));
            if (before is { ValueKind: JsonValueKind.Array } && after is { ValueKind: JsonValueKind.Array })
            {
                CompareItems(found, part, ReadItems(part, before.Value), ReadItems(part, after.Value));
            }
            else
            {
                Compare(found, part, null, null, before, after);
            }
        }

        return found.AsReadOnly();

        static JsonElement? Get(JsonDocument plan, string name) => plan.RootElement.TryGetProperty(name, out var value) ? value : null;
    }

    /// <summary>Gives the place and both values, in English and in the same form in every culture.</summary>
    /// <remarks>It shortens long text, and keeps the first place where the two values differ.</remarks>
    public override string ToString()
    {
        var place = Part.ToString().ToLowerInvariant() + (Name is null ? "" : $" '{Shorten(Name)}'") + (Field is null ? "" : $", {Shorten(Field)}");
        if (Earlier is null || Later is null)
        {
            return PlanText.Escape(Earlier is null ? $"{place}: added {Shorten(Later!)}" : $"{place}: removed {Shorten(Earlier)}");
        }

        // Two long lists can differ only near the end, and their starts would then look the same.
        var same = Earlier.AsSpan().CommonPrefixLength(Later);
        var start = same < MostShown - 1 ? 0 : same - MostContext;
        return PlanText.Escape($"{place}: changed from {Shorten(Earlier, start)} to {Shorten(Later, start)}");
    }

    /// <summary>Gets a part of the text that is not too long, with dots for what it leaves out.</summary>
    private static string Shorten(string text, int start = 0)
    {
        // A name can have a surrogate pair at the end of the part. JSON has none, because its writer escapes them.
        var end = Math.Min(text.Length, start + MostShown);
        if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return $"{(start > 0 ? "..." : "")}{text.AsSpan(start, end - start)}{(end < text.Length ? "..." : "")}";
    }

    private static List<Item> ReadItems(PlanPart part, JsonElement list)
    {
        var items = new List<Item>(list.GetArrayLength());
        foreach (var item in list.EnumerateArray())
        {
            if (part == PlanPart.Term)
            {
                // An input can have a colon in its name, so two terms can look the same. The text of the array tells them apart.
                items.Add(new Item(item.GetRawText(), string.Join(':', item.EnumerateArray().Select(input => input.GetString())), item));
            }
            else
            {
                var name = item.GetProperty(part switch { PlanPart.Input => "name", PlanPart.Unit => "column", _ => "id" }).GetString()!;
                items.Add(new Item(name, name, item));
            }
        }

        return items;
    }

    private static void CompareItems(List<PlanDifference> found, PlanPart part, List<Item> earlier, List<Item> later)
    {
        var before = earlier.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        var after = later.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        foreach (var item in earlier)
        {
            Compare(found, part, item.Name, null, item.Value, after.TryGetValue(item.Key, out var other) ? other : null);
        }

        foreach (var item in later.Where(item => !before.ContainsKey(item.Key)))
        {
            Compare(found, part, item.Name, null, null, item.Value);
        }

        // A new or removed item is in the list already. Compare the order of the others.
        var (first, second) = (earlier.Where(item => after.ContainsKey(item.Key)).ToArray(), later.Where(item => before.ContainsKey(item.Key)).ToArray());
        if (!first.Select(item => item.Key).SequenceEqual(second.Select(item => item.Key), StringComparer.Ordinal))
        {
            var writeTerms = part == PlanPart.Term && first.Select(item => item.Name).Distinct(StringComparer.Ordinal).Count() != first.Length;
            found.Add(new PlanDifference(part, null, "order", Names(first, writeTerms), Names(second, writeTerms)));
        }
    }

    /// <summary>Compares two values, and goes into an object so that each difference is as small as it can be.</summary>
    private static void Compare(List<PlanDifference> found, PlanPart part, string? name, string? field, JsonElement? earlier, JsonElement? later)
    {
        if (earlier is not { ValueKind: JsonValueKind.Object } before || later is not { ValueKind: JsonValueKind.Object } after)
        {
            // One writer made both, so equal values have equal text.
            var (first, second) = (earlier?.GetRawText(), later?.GetRawText());
            if (first != second)
            {
                found.Add(new PlanDifference(part, name, field, first, second));
            }

            return;
        }

        // A search for each name would take time that grows with the square of their number.
        var rest = after.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
        foreach (var property in before.EnumerateObject())
        {
            Compare(found, part, name, Place(property), property.Value, rest.Remove(property.Name, out var other) ? other : null);
        }

        foreach (var property in after.EnumerateObject().Where(property => rest.ContainsKey(property.Name)))
        {
            Compare(found, part, name, Place(property), null, property.Value);
        }

        string Place(JsonProperty property) => field is null ? property.Name : $"{field}.{property.Name}";
    }

    private static string Names(Item[] items, bool writeTerms)
    {
        using var text = new MemoryStream();
        using (var writer = new Utf8JsonWriter(text, SavedJson.Options))
        {
            writer.WriteStartArray();
            foreach (var item in items)
            {
                if (writeTerms)
                {
                    item.Value.WriteTo(writer);
                }
                else
                {
                    writer.WriteStringValue(item.Name);
                }
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    private readonly record struct Item(string Key, string Name, JsonElement Value);
}
