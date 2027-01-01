// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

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
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static SharedCases Load() => JsonSerializer.Deserialize<SharedCases>(
        File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "Simulation", "ReferenceValues", "study-designer-simulation.json")),
        s_options)!;

    internal sealed record SeedSection(double AbsoluteTolerance, SeedCase[] Cases);

    /// <summary>The seeds are text in the file, because a JSON reader can round a large number.</summary>
    internal sealed record SeedCase(
        StudyDesign Design,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] ulong Seed,
        int Size,
        int Replicate,
        double Gain,
        double? GainStandardDeviation,
        double StandardDeviation,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] ulong AnalysisSeed,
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
        int ReferenceStudies, int ComparisonStudies, double StandardErrors, RateInputs Inputs, Rates Rates);

    internal sealed record RateInputs(
        StudyDesign Design,
        int Size,
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] ulong Seed,
        double Gain,
        double GainStandardDeviation,
        double StandardDeviation,
        double PriorMean,
        double PriorStandardDeviation,
        double ClaimAbove,
        double NarrowWidth)
    {
        public StudyInputs ToStudyInputs(int studies) => new()
        {
            Analysis = AnalysisKind.PosteriorProbability,
            Design = Design,
            Seed = Seed,
            Gain = Gain,
            GainIsUncertain = true,
            GainStandardDeviation = GainStandardDeviation,
            StandardDeviation = StandardDeviation,
            PriorMean = PriorMean,
            PriorStandardDeviation = PriorStandardDeviation,
            ClaimAbove = ClaimAbove,
            NarrowWidth = NarrowWidth,
            Studies = studies,
        };
    }

    internal sealed record Rates(
        double FalseClaims, double Claims, double NarrowClaims, double Narrow, double Success, double UncertainNarrowClaims);
}
