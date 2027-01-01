// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace StudyDesigner.Core.Pages;

/// <summary>Writes a small program that calculates the numbers of a page with the Axiotypic libraries.</summary>
public static class StudyCode
{
    // The end of a program that looks for a size. There can be none because the search stopped or because none exists.
    private const string DescribeSize = """

        static string Describe(PlannedSize needed) => needed.Status switch
        {
            PlannedSizeStatus.Found => $"{needed.Size}",
            PlannedSizeStatus.LargestSizeTooSmall => $"over {needed.LargestSize:N0}",
            _ => "none",
        };

        """;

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
            Console.WriteLine($"Size for the target power: {Describe(test.FindSize({{target}}, effect: {{Write(inputs.Gain)}}))}");

            """;
        if (!inputs.GainIsUncertain)
        {
            return code + $$"""
                Console.WriteLine($"Smallest gain it finds: {test.FindEffect(size: {{inputs.PlannedSize}}, {{target}}):F2}");

                """ + DescribeSize;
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
            Console.WriteLine($"Size for the target success: {Describe(needed)}");
            Console.WriteLine($"Highest possible success: {needed.Ceiling:P1}");

            """ + DescribeSize;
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
        var (reaches, ruledOut) = inputs.GainIsUncertain
            ? (" && (gain > 0 || !needsGain)",
                "\n                - report.Outcomes.Count(study => needsGain && study.Failure is not null && study.Truth <= 0)")
            : ("", "");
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
                            : throw new UnsoundFitException();
                    });
                foreach (var report in reports)
                {
                    // Only a fit that did not pass its checks leaves a study without an answer. Any other exception is a fault.
                    if (report.Outcomes.FirstOrDefault(study => study.Failure is not (null or UnsoundFitException)) is { } broken)
                    {
                        throw new InvalidOperationException("A simulated study could not be analyzed.", broken.Failure);
                    }

                    // A study without an answer could have reached the goal or not, so the share is then a range.
                    var rate = report.GetRate((probability, gain) => probability > {{Write(inputs.ClaimAbove)}}{{reaches}});
                    var most = rate.Met + rate.Missing{{ruledOut}};
                    var share = most == rate.Met ? $"{rate.LowestRate:P1}" : $"{rate.LowestRate:P1} to {(double)most / rate.Studies:P1}";
                    var upper = ProportionInterval.Wilson(most, rate.Studies).Upper;
                    var missing = rate.Missing == 0 ? "" : $", {rate.Missing} without an answer";
                    Console.WriteLine($"{goal}, size {report.Size}: {share} ({rate.Lower:P1} to {upper:P1}){missing}");
                }
            }

            class UnsoundFitException() : Exception("The fit did not pass its checks.");

            """;
    }

    private static string Write(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);
}
