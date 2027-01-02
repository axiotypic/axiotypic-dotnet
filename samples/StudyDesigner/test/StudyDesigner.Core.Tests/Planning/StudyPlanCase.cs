// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Statistics;

namespace StudyDesigner.Core.Planning;

/// <summary>
/// A plan in <c>study-designer-plans.json</c>, which programs in other languages can also read. The file says how to compare
/// each result.
/// </summary>
internal sealed class StudyPlanCase
{
    // A name that is misspelled or missing must not turn a case into another one.
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly JsonElement s_file = JsonElement.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Planning", "study-designer-plans.json")));

    private readonly JsonElement _expected;

    private StudyPlanCase(JsonElement entry)
    {
        Name = entry.GetProperty("name").GetString()!;
        var inputs = entry.GetProperty("inputs").Deserialize<CaseInputs>(s_options)!;
        Inputs = new()
        {
            Design = ReadName<StudyDesign>(inputs.Design),
            Claim = ReadName<StudyClaim>(inputs.Claim),
            Level = inputs.Level,
            Size = inputs.Size,
            Gain = inputs.Gain,
            StandardDeviation = inputs.StandardDeviation,
            GainIsUncertain = inputs.GainStandardDeviation is not null,
            GainStandardDeviation = inputs.GainStandardDeviation ?? double.NaN,
            TargetPercent = inputs.TargetPercent,

            // A question that does not apply has no value, so the plan must not use the one that is here.
            GainThatMatters = inputs.GainThatMatters ?? double.NaN,
            NarrowWidth = inputs.NarrowWidth ?? double.NaN,
        };
        _expected = entry.GetProperty("expected");
    }

    /// <summary>Every case in the file.</summary>
    public static IReadOnlyList<StudyPlanCase> All { get; } =
        [.. s_file.GetProperty("cases").EnumerateArray().Select(entry => new StudyPlanCase(entry))];

    public static int SmallestSize => s_file.GetProperty("limits").GetProperty("smallestSize").GetInt32();

    public static int LargestSize => s_file.GetProperty("limits").GetProperty("largestSize").GetInt32();

    public string Name { get; }

    public StudyExample Inputs { get; }

    /// <summary>The expected reasons for a size or for none.</summary>
    public IEnumerable<PlannedSizeStatus> Statuses =>
        from size in new[] { _expected.GetProperty("sizeForPower"), _expected.GetProperty("sizeForSuccess"), _expected.GetProperty("sizeForNarrowInterval") }
        where size.ValueKind != JsonValueKind.Null
        select ReadName<PlannedSizeStatus>(size.GetProperty("status").GetString()!);

    /// <summary>Compares results with the expected ones.</summary>
    /// <param name="actual">
    /// The results by the names in the file. A dot joins the name of a size and the name of its part. A result that is missing
    /// is null.
    /// </param>
    public void Check(IReadOnlyDictionary<string, object?> actual)
    {
        var expected = Flatten(_expected).ToDictionary(field => field.Name, field => field.Value);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
        Assert.All(expected, field => CheckField(field.Key, field.Value, actual[field.Key]));
    }

    private static IEnumerable<(string Name, JsonElement Value)> Flatten(JsonElement results) =>
        results.EnumerateObject().SelectMany(field => field.Value.ValueKind == JsonValueKind.Object
            ? field.Value.EnumerateObject().Select(part => ($"{field.Name}.{part.Name}", part.Value))
            : [(field.Name, field.Value)]);

    private static void CheckField(string name, JsonElement expected, object? actual)
    {
        if (expected.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(actual);
            return;
        }

        Assert.NotNull(actual);
        var rule = GetRule(name);
        if (rule.ValueKind == JsonValueKind.String)
        {
            Assert.Equal("exact", rule.GetString());
            if (actual is PlannedSizeStatus status)
            {
                Assert.Equal(expected.GetString(), GetName(status));
            }
            else
            {
                Assert.Equal(expected.GetInt32(), Convert.ToDouble(actual, CultureInfo.InvariantCulture));
            }

            return;
        }

        var limit = Assert.Single(rule.EnumerateObject());
        var value = expected.GetDouble();
        Assert.Equal(value, Assert.IsType<double>(actual), limit.Name switch
        {
            "absolute" => limit.Value.GetDouble(),
            "relative" => limit.Value.GetDouble() * double.Abs(value),
            _ => throw new InvalidOperationException($"The file has an unknown rule, {limit.Name}."),
        });
    }

    // The converter of .NET ignores case and adds names that a comma separates. A program in another language may refuse both.
    private static T ReadName<T>(string name)
        where T : struct, Enum => Enum.GetValues<T>().Single(value => GetName(value) == name);

    private static string GetName<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    // Both sizes have the same rules.
    private static JsonElement GetRule(string name)
    {
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        return s_file.GetProperty("comparison").GetProperty(dot < 0 ? name : $"sizeFor*{name[dot..]}");
    }

    private sealed record CaseInputs(
        string Design,
        string Claim,
        double Level,
        int Size,
        double Gain,
        double StandardDeviation,
        double? GainStandardDeviation,
        double? GainThatMatters,
        double? NarrowWidth,
        double TargetPercent);
}
