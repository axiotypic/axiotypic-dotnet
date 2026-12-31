// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace StudyDesigner.Core.Pages;

/// <summary>Writes a small program that calculates the numbers of a page with the Axiotypic libraries.</summary>
public static class StudyCode
{
    /// <summary>Creates the source of a C# file-based app.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    public static string Create(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.GetProblems() is not [])
        {
            throw new ArgumentException("The inputs are not complete.", nameof(inputs));
        }

        return inputs.Analysis == AnalysisKind.PValue ? CreatePlan(inputs) : CreateSimulation(inputs);
    }

    private static string CreatePlan(StudyInputs inputs)
    {
        var factory = inputs.Design switch
        {
            StudyDesign.Paired => "Paired",
            StudyDesign.OneGroup => "OneSample",
            _ => "TwoSample",
        };
        var twoSided = inputs.Claim == StudyClaim.GainOrLoss;
        var (deviation, level, target) = (Write(inputs.StandardDeviation), Write(inputs.Level), Write(inputs.Target));
        var code = $$"""
            #:package Axiotypic.Statistics@*

            using Axiotypic.Statistics;
            {{(inputs.GainIsUncertain ? "using Axiotypic.Statistics.Distributions;\n" : "")}}
            var test = PlannedTTest.{{factory}}(
                standardDeviation: {{deviation}}, AlternativeHypothesis.{{(twoSided ? "TwoSided" : "Greater")}}, level: {{level}});
            var planned = test.GetResult(size: {{inputs.PlannedSize}}, effect: {{Write(inputs.Gain)}});
            Console.WriteLine($"Power: {planned.Power:P1}");
            Console.WriteLine($"Exaggeration: {planned.Exaggeration:F2}");
            Console.WriteLine($"Size for the target power: {test.FindSize({{target}}, effect: {{Write(inputs.Gain)}}).Size}");

            """;
        if (!inputs.GainIsUncertain)
        {
            return code + $$"""
                Console.WriteLine($"Smallest gain it finds: {test.FindEffect(size: {{inputs.PlannedSize}}, {{target}}):F2}");

                """;
        }

        var name = twoSided ? "gainTest" : "test";
        var gainTest = twoSided
            ? $$"""

                // A two-sided test claims a gain exactly when the one-sided test at half its level does.
                var gainTest = PlannedTTest.{{factory}}(
                    standardDeviation: {{deviation}}, AlternativeHypothesis.Greater, level: {{Write(inputs.Level / 2)}});

                """
            : "";
        return code + gainTest + $$"""

            // The gains that are plausible before the study.
            var gains = new NormalDistribution(mean: {{Write(inputs.Gain)}}, standardDeviation: {{Write(inputs.GainStandardDeviation)}});
            Console.WriteLine($"Probability of success: {{{name}}.GetProbabilityOfSuccess(size: {{inputs.PlannedSize}}, gains):P1}");
            var needed = {{name}}.FindSize({{target}}, gains);
            Console.WriteLine($"Size for the target success: {needed.Size?.ToString() ?? "none"}");
            Console.WriteLine($"Highest possible success: {needed.Ceiling:P1}");

            """;
    }

    private static string CreateSimulation(StudyInputs inputs)
    {
        var twoGroups = inputs.Design == StudyDesign.TwoGroups;
        var (deviation, gain) = (Write(inputs.StandardDeviation), Write(inputs.Gain));
        var uncertain = inputs.GainIsUncertain
            ? $"""
                var beliefs = new NormalDistribution(mean: {gain}, standardDeviation: {Write(inputs.GainStandardDeviation)});
                Simulate("Claims a gain that is there, if the gain is uncertain", beliefs.Sample, needsGain: true);

                """
            : "";
        var generate = twoGroups
            ? $$"""
                var usual = new NormalDistribution(-gain / 2, {{deviation}}).Sample(size, random);
                            var changed = new NormalDistribution(gain / 2, {{deviation}}).Sample(size, random);
                            return new SimulatedStudy<(double[] Usual, double[] Changed)>((usual, changed), gain);
                """
            : $$"""
                var changed = new NormalDistribution(gain, {{deviation}}).Sample(size, random);
                            return new SimulatedStudy<double[]>(changed, gain);
                """;
        var observe = twoGroups
            ? $"""
                var center = model.Parameter("center", new Normal(0, {Write(2 * inputs.StandardDeviation)}));
                            model.Observe("usual", new Normal(center - (gain / 2), noise), data.Usual);
                            model.Observe("changed", new Normal(center + (gain / 2), noise), data.Changed);
                """
            : """
                model.Observe("change", new Normal(gain, noise), data);
                """;
        return $$"""
            #:package Axiotypic.Statistics.Bayesian@*

            using Axiotypic.Numerics.RandomNumbers;
            using Axiotypic.Statistics;
            using Axiotypic.Statistics.Bayesian;
            using Axiotypic.Statistics.Distributions;

            Simulate("Claims a gain, if there is none", _ => 0);
            Simulate("Claims a gain, if the gain is {{gain}}", _ => {{gain}});
            {{uncertain}}
            void Simulate(string goal, Func<IRandomSource, double> drawGain{{(inputs.GainIsUncertain ? ", bool needsGain = false" : "")}})
            {
                var reports = StudySimulation.Run([{{string.Join(", ", inputs.GetSizes())}}], replicates: {{Write(inputs.Studies)}}, seed: {{Write(inputs.Seed)}},
                    generate: (size, random) =>
                    {
                        var gain = drawGain(random);
                        {{generate}}
                    },
                    analyze: (data, study, cancellationToken) =>
                    {
                        var model = new Model();
                        var gain = model.Parameter("gain", new Normal({{Write(inputs.PriorMean)}}, {{Write(inputs.PriorStandardDeviation)}}));
                        var noise = model.Parameter("noise", new HalfNormal({{Write(2 * inputs.StandardDeviation)}}));
                        {{observe}}

                        var options = new NutsOptions(study.AnalysisSeed) { Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 1 };
                        var fit = model.Sample(options, cancellationToken: cancellationToken);
                        return fit.CheckSampling().Passed
                            ? fit["gain"].Probability(points => points > 0)
                            : throw new InvalidOperationException("The fit did not pass its checks.");
                    });
                foreach (var report in reports)
                {
                    var share = report.GetRate((probability, gain) => probability > {{Write(inputs.ClaimAbove)}}{{(inputs.GainIsUncertain ? " && (gain > 0 || !needsGain)" : "")}});
                    Console.WriteLine($"{goal}, size {report.Size}: {share.LowestRate:P1} ({share.Lower:P1} to {share.Upper:P1})");
                }
            }

            """;
    }

    private static string Write(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);
}
