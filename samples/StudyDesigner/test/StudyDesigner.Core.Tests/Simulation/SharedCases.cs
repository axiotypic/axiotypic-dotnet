// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core.Simulation;

/// <summary>
/// The cases in ReferenceValues/study-designer-simulation.json, which other versions of the app read too.
/// ReferenceValues/README.md says where the values come from.
/// </summary>
internal sealed record SharedCases(
    SharedCases.SeedSection Seeds,
    SharedCases.ModelSection Models,
    SharedCases.OutcomeSection Outcomes,
    SharedCases.RateSection ReferenceRates)
{
    // A misspelled or missing name must not turn into a zero that a test then accepts.
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new SeedConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static SharedCases Load() => Parse(ReadText());

    public static SharedCases Parse(string text) => JsonSerializer.Deserialize<SharedCases>(text, s_options)!;

    public static string ReadText() => File.ReadAllText(Path.Combine(
        AppContext.BaseDirectory, "Simulation", "ReferenceValues", "study-designer-simulation.json"));

    internal sealed record SeedSection(double AbsoluteTolerance, SeedCase[] Cases);

    internal sealed record SeedCase(
        StudyDesign Design,
        ulong Seed,
        int Size,
        int Replicate,
        double Gain,
        double? GainStandardDeviation,
        double StandardDeviation,
        ulong AnalysisSeed,
        double TrueGain,
        double[]? FirstUsual,
        double[] FirstChanged);

    internal sealed record ModelSection(double Tolerance, ModelCase[] Cases);

    internal sealed record ModelCase(
        StudyDesign Design,
        double StandardDeviation,
        double PriorMean,
        double PriorStandardDeviation,
        double[]? Usual,
        double[] Changed,
        Dictionary<string, double> Parameters,
        double[] Coordinates,
        double LogDensity,
        double[] Gradient);

    internal sealed record OutcomeSection(double AbsoluteTolerance, OutcomeCase[] Cases);

    internal sealed record OutcomeCase(
        string Name, double ClaimAbove, double NarrowWidth, Outcome[] Outcomes, ExpectedCounts? Expected);

    internal sealed record Outcome(double TrueGain, OutcomeStatus Status, double? ProbabilityOfGain, double? IntervalWidth);

    internal enum OutcomeStatus
    {
        Answered,
        UnsoundFit,
        ProgramError,
    }

    internal sealed record ExpectedCounts(int WithoutAnswer, ExpectedGoals Goals);

    internal sealed record ExpectedGoals(ExpectedGoal Claims, ExpectedGoal Narrow, ExpectedGoal NarrowClaims, ExpectedGoal Success);

    internal sealed record ExpectedGoal(
        int LowestCount, int HighestCount, double LowestRate, double HighestRate, double WilsonLower, double WilsonUpper);

    internal sealed record RateSection(
        int ReferenceStudies,
        ulong ReferenceSeed,
        int ComparisonStudies,
        ulong ComparisonSeed,
        double StandardErrors,
        RateInputs Inputs,
        Rates Rates);

    internal sealed record RateInputs(
        StudyDesign Design,
        int Size,
        double Gain,
        double GainStandardDeviation,
        double StandardDeviation,
        double PriorMean,
        double PriorStandardDeviation,
        double ClaimAbove,
        double NarrowWidth)
    {
        public MeansInputs ToStudyInputs(int studies, ulong seed) => new StudyExample
        {
            Analysis = AnalysisKind.PosteriorProbability,
            Design = Design,
            Seed = seed,
            Gain = Gain,
            GainIsUncertain = true,
            GainStandardDeviation = GainStandardDeviation,
            StandardDeviation = StandardDeviation,
            PriorMean = PriorMean,
            PriorStandardDeviation = PriorStandardDeviation,
            ClaimAbove = ClaimAbove,
            NarrowWidth = NarrowWidth,
            Studies = studies,
        }.ToMeans();
    }

    internal sealed record Rates(
        double FalseClaims, double Claims, double NarrowClaims, double Narrow, double Success, double UncertainNarrowClaims);

    // Every unsigned number in the file is a seed. Seeds are text, because a JSON reader can round a large number.
    private sealed class SeedConverter : JsonConverter<ulong>
    {
        public override ulong Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String
            && ulong.TryParse(reader.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var seed)
                ? seed
                : throw new JsonException("A seed must be a whole number, written as text.");

        public override void Write(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
