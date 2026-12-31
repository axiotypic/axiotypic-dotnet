// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>Checks that <c>docs/data-frame-json.md</c> describes the types and properties that the library reads.</summary>
public sealed partial class JsonPageTests
{
    private static readonly string s_page = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Serialization", "data-frame-json.md"));

    [Fact]
    public void TheTableListsEveryTypeThatJsonSupports()
    {
        // The first two cells of a row hold a type and the same type with missing values.
        var listed = TypeRow().Matches(s_page).SelectMany(static row => new[] { row.Groups[1].Value, row.Groups[2].Value });

        Assert.Equal(
            Series.DataTypeLabels.Where(IsSupported).Order(StringComparer.Ordinal),
            listed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ThePageNamesEveryTypeThatJsonDoesNotSupport()
    {
        var unsupported = Series.DataTypeLabels.Where(static label => !IsSupported(label)).ToArray();

        Assert.NotEmpty(unsupported);
        Assert.All(unsupported, static label => Assert.Contains($"`{label}`", s_page, StringComparison.Ordinal));
    }

    [Fact]
    public void ATableDescribesEveryProperty()
    {
        Assert.All(
            DataFramePropertyNames.All.ToArray(),
            static name => Assert.Contains($"\n| `{name}` | ", s_page, StringComparison.Ordinal));
    }

    [Fact]
    public void TheExampleIsAFrame()
    {
        var example = Assert.Single(Example().Matches(s_page)).Groups[1].Value;

        var frame = JsonSerializer.Deserialize<ReadOnlyDataFrame>(example, DataFrameJsonSharedOptions.Default);
        var written = JsonSerializer.Serialize(frame, DataFrameJsonSharedOptions.Default);

        Assert.Equal(JsonNode.Parse(example)!.ToJsonString(), JsonNode.Parse(written)!.ToJsonString());
    }

    private static bool IsSupported(string label)
    {
        try
        {
            _ = JsonSerializer.Deserialize<Series>(
                $$$"""{"vec":{"d":"{{{label}}}","l":0,"v":[]}}""", DataFrameJsonSharedOptions.Default);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"^\| `(\w+)` \| `(na_\w+)` \|", RegexOptions.Multiline)]
    private static partial Regex TypeRow();

    [GeneratedRegex(@"^```json\r?\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
