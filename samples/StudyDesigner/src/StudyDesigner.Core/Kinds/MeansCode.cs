// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Kinds.CodeText;

namespace StudyDesigner.Core.Kinds;

/// <summary>Writes the programs for a study of one or two means.</summary>
internal static class MeansCode
{
    /// <summary>Creates the source of a C# file-based app.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    public static string Create(MeansInputs inputs) =>
        inputs.Analysis == AnalysisKind.PValue ? CreatePlan(inputs) : CreateSimulation(inputs);

    private static string CreatePlan(MeansInputs inputs)
    {
        var factory = inputs.Study.Factory;
        var twoSided = inputs.TTest.Claim == StudyClaim.GainOrLoss;
        var (deviation, level, target) = (Write(inputs.Expected.StandardDeviation), Write(inputs.TTest.Level), Write(inputs.Target.Target));
        var code = $$"""
            #:package Axiotypic.Statistics@*

            using Axiotypic.Statistics;
            {{(inputs.Expected.GainIsUncertain ? "using Axiotypic.Statistics.Distributions;\n" : "")}}
            var test = PlannedTTest.{{factory}}(
                standardDeviation: {{deviation}}, AlternativeHypothesis.{{(twoSided ? "TwoSided" : "Greater")}}, level: {{level}});
            var planned = test.GetResult(size: {{inputs.TTest.PlannedSize}}, effect: {{Write(inputs.Expected.Gain)}});
            Console.WriteLine($"Power: {planned.Power:P1}");
            Console.WriteLine($"Exaggeration: {planned.Exaggeration:F2}");
            Console.WriteLine($"Size for the target power: {Describe(test.FindSize({{target}}, effect: {{Write(inputs.Expected.Gain)}}))}");

            """ + (twoSided ? CreateTwoSidedResults(inputs) : "");
        if (!inputs.Expected.GainIsUncertain)
        {
            return code + $$"""
                Console.WriteLine($"Smallest gain it finds: {test.FindEffect(size: {{inputs.TTest.PlannedSize}}, {{target}}):F2}");

                """ + DescribeSize;
        }

        var name = twoSided ? "gainTest" : "test";
        var matters = inputs.Goals.GainThatMatters;
        var relevant = matters > 0 ? $", relevant: {Write(matters)}" : "";
        var counted = matters > 0 ? " Only those from the relevant one up count as a success." : "";
        var gainTest = twoSided
            ? $$"""

                // A two-sided test claims a gain exactly when the one-sided test at half its level does.
                var gainTest = PlannedTTest.{{factory}}(
                    standardDeviation: {{deviation}}, AlternativeHypothesis.Greater, level: {{Write(inputs.TTest.Level / 2)}});

                """
            : "";
        return code + gainTest + $$"""

            // The gains that are plausible before the study.{{counted}}
            var gains = new NormalDistribution(mean: {{Write(inputs.Expected.Gain)}}, standardDeviation: {{Write(inputs.Expected.GainStandardDeviation)}});
            Console.WriteLine($"Probability of success: {{{name}}.GetProbabilityOfSuccess(size: {{inputs.TTest.PlannedSize}}, gains{{relevant}}):P1}");
            var needed = {{name}}.FindSize({{target}}, gains{{relevant}});
            Console.WriteLine($"Size for the target success: {Describe(needed)}");
            Console.WriteLine($"Highest possible success: {needed.Ceiling:P1}");

            """ + DescribeSize;
    }

    private static string CreateTwoSidedResults(MeansInputs inputs)
    {
        var width = Write(inputs.Goals.NarrowWidth);
        return $$"""
            Console.WriteLine($"Claims in the wrong direction: {planned.WrongSignRate:P1}");

            // A larger study is more likely to have a narrow interval, so the first size that is enough is the smallest one.
            Console.WriteLine($"Chance of a narrow interval: {test.GetProbabilityOfWidth(size: {{inputs.TTest.PlannedSize}}, width: {{width}}):P1}");
            const int largest = {{StudyPlanner.LargestSize}};
            var enough = 2;
            while (enough <= largest && test.GetProbabilityOfWidth(enough, width: {{width}}) < {{Write(inputs.Target.Target)}})
            {
                enough++;
            }

            Console.WriteLine($"Size for a narrow interval: {(enough > largest ? $"over {largest:N0}" : enough)}");

            """;
    }

    private static string CreateSimulation(MeansInputs inputs)
    {
        var twoGroups = inputs.Study.HasTwoGroups;
        var (deviation, gain) = (Write(inputs.Expected.StandardDeviation), Write(inputs.Expected.Gain));
        var uncertain = inputs.Expected.GainIsUncertain
            ? $"""
                var beliefs = new NormalDistribution(mean: {gain}, standardDeviation: {Write(inputs.Expected.GainStandardDeviation)});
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
                var center = model.Parameter("center", new Normal(0, {Write(2 * inputs.Expected.StandardDeviation)}));
                            model.Observe("usual", new Normal(center - (gain / 2), noise), data.Usual);
                            model.Observe("changed", new Normal(center + (gain / 2), noise), data.Changed);
                """
            : """
                model.Observe("change", new Normal(gain, noise), data);
                """;
        var (reaches, ruledOut) = inputs.Expected.GainIsUncertain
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
            void Simulate(string goal, Func<IRandomSource, double> drawGain{{(inputs.Expected.GainIsUncertain ? ", bool needsGain = false" : "")}})
            {
                var reports = StudySimulation.Run([{{string.Join(", ", inputs.Bayesian.GetSizes())}}], replicates: {{Write(inputs.Bayesian.Studies)}}, seed: {{Write(inputs.Bayesian.Seed)}},
                    generate: (size, random) =>
                    {
                        var gain = drawGain(random);
                        {{generate}}
                    },
                    analyze: (data, study, cancellationToken) =>
                    {
                        var model = new Model();
                        var gain = model.Parameter("gain", new Normal({{Write(inputs.Bayesian.PriorMean)}}, {{Write(inputs.Bayesian.PriorStandardDeviation)}}));
                        var noise = model.Parameter("noise", new HalfNormal({{Write(2 * inputs.Expected.StandardDeviation)}}));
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
                    var rate = report.GetRate((probability, gain) => probability > {{Write(inputs.Bayesian.ClaimAbove)}}{{reaches}});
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
}
