// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>Checks the cases in <c>json-cases.json</c>, which libraries in other languages also read.</summary>
/// <remarks>A case that changes here changes the JSON format, so those libraries must follow.</remarks>
public sealed class JsonCasesTests
{
    private static readonly Cases s_cases = JsonSerializer.Deserialize<Cases>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Serialization", "Fixtures", "json-cases.json")),
        JsonSerializerOptions.Web)!;

    public static TheoryData<string> SeriesNames => [.. s_cases.Series.Select(static c => c.Name)];

    public static TheoryData<string> FrameNames => [.. s_cases.Frames.Select(static c => c.Name)];

    [Theory]
    [MemberData(nameof(SeriesNames))]
    public void ASeriesIsReadAndWrittenAsTheCaseSays(string name)
    {
        var @case = s_cases.Series.Single(c => c.Name == name);
        Check<Series>(@case);
        Check<ReadOnlySeries>(@case);
    }

    [Theory]
    [MemberData(nameof(FrameNames))]
    public void AFrameIsReadAndWrittenAsTheCaseSays(string name)
    {
        // A mutable frame names its unnamed columns, so only a read-only frame writes back what it read.
        Check<ReadOnlyDataFrame>(s_cases.Frames.Single(c => c.Name == name));
    }

    private static void Check<T>(Case @case)
    {
        foreach (var options in new[] { DataFrameJsonSharedOptions.SourceGenerated, DataFrameJsonSharedOptions.Reflected })
        {
            if (@case.Rejected)
            {
                _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<T>(@case.Json, options));
            }
            else
            {
                Assert.Equal(
                    @case.Writes ?? @case.Json,
                    JsonSerializer.Serialize(JsonSerializer.Deserialize<T>(@case.Json, options), options));
            }
        }
    }

    private sealed record Cases(Case[] Series, Case[] Frames);

    private sealed record Case(string Name, string Json, string? Writes, bool Rejected);
}
