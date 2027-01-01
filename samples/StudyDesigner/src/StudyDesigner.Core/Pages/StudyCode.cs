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

        return inputs.Design == StudyDesign.Regression ? CreateRegressionPlan(inputs)
            : inputs.Analysis == AnalysisKind.PValue ? CreatePlan(inputs)
            : CreateSimulation(inputs);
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

    // Axiotypic.Statistics has no planned test for a regression coefficient, so the program does what StudyTest does.
    private static string CreateRegressionPlan(StudyInputs inputs)
    {
        var regression = inputs.Regression!;
        var twoSided = inputs.Claim == StudyClaim.GainOrLoss;
        var (level, target, size) = (Write(inputs.Level), Write(inputs.Target), inputs.PlannedSize);

        // A gain is always positive on the page, but the coefficient of a cause that lowers the outcome is not.
        var (gain, direction, share) = regression.LowersOutcome
            ? (Write(-inputs.Gain), "Less", "CumulativeProbability")
            : (Write(inputs.Gain), "Greater", "UpperProbability");
        var alternative = twoSided ? "TwoSided" : direction;
        var meaning = regression.LowersOutcome ? "\n// A gain is a lower outcome, so the effect of the cause is negative." : "";
        var success = inputs.GainIsUncertain
            ? $$"""

                // The effects that are plausible before the study. A two-sided test claims a gain when the one-sided test at half its level does.
                var effects = new NormalDistribution(mean: {{gain}}, standardDeviation: {{Write(inputs.GainStandardDeviation)}});
                double Succeed(int people) => Average(people, AlternativeHypothesis.{{direction}}, {{Write(twoSided ? inputs.Level / 2 : inputs.Level)}}, test => test.GetProbabilityOfSuccess(people - others - 1, effects));
                Console.WriteLine($"Probability of success: {Succeed({{size}}):P1}");
                Console.WriteLine($"Size for the target success: {FindSize(Succeed, highest: effects.{{share}}(0))}");

                """
            : "";
        return $$"""
            #:package Axiotypic.Statistics@*

            using Axiotypic.Numerics.Integration;
            using Axiotypic.Statistics;
            using Axiotypic.Statistics.Distributions;

            // The regression has this many other variables. In a large study, its standard error is the spread divided by the square
            // root of the number of people. The causal graph gives the spread.
            const int others = {{regression.Adjusted.Length}};
            const double spread = {{Write(inputs.StandardDeviation)}} * {{Write(regression.Spread)}};
            {{meaning}}
            double GetPower(int people) => Average(people, AlternativeHypothesis.{{alternative}}, {{level}}, test => test.GetPower(people - others - 1, effect: {{gain}}));
            Console.WriteLine($"Power: {GetPower({{size}}):P1}");

            // The exaggeration is an average over the significant results, so a study counts as much as its power.
            var exaggeration = Average({{size}}, AlternativeHypothesis.{{alternative}}, {{level}}, test =>
            {
                var planned = test.GetResult({{size}} - others - 1, effect: {{gain}});
                return planned.Power * planned.Exaggeration;
            }) / GetPower({{size}});
            Console.WriteLine($"Exaggeration: {exaggeration:F2}");
            Console.WriteLine($"Size for the target power: {FindSize(GetPower, highest: 1)}");
            {{success}}
            // The cause varies more in some studies than in others, and the more it varies, the smaller the standard error. Its sum of
            // squares has a chi-squared distribution, after the regression has used the other variables. This is the average over the
            // root of that sum, which is within 6 of its most likely value in practically every study. Each study is a test of one mean
            // that has the standard error and the degrees of freedom of the regression's t test.
            static double Average(int people, AlternativeHypothesis alternative, double level, Func<PlannedTTest, double> getValue)
            {
                var squares = new ChiSquaredDistribution(people - others - 1);
                var middle = Math.Sqrt(people - others - 2);
                var average = Integrate.GaussKronrod(
                    root => 2 * root * squares.Density(root * root)
                        * getValue(PlannedTTest.OneSample(spread * Math.Sqrt(people - others - 1) / root, alternative, level)),
                    Math.Max(0, middle - 6), middle + 6, new IntegrationOptions { RelativeTolerance = 1e-6 });
                return average.Value;
            }

            // Doubles the size until it is enough, and then halves the gap. No size reaches more than the highest chance.
            static string FindSize(Func<int, double> getChance, double highest)
            {
                if (highest <= {{target}})
                {
                    return "none";
                }

                const int largest = {{StudyPlanner.LargestSize}};
                var (tooSmall, enough) = (others + 3, others + 4);
                while (getChance(enough) < {{target}})
                {
                    if (enough == largest)
                    {
                        return $"over {largest:N0}";
                    }

                    (tooSmall, enough) = (enough, Math.Min(largest, 2 * enough));
                }

                while (enough - tooSmall > 1)
                {
                    var middle = (tooSmall + enough) / 2;
                    (tooSmall, enough) = getChance(middle) >= {{target}} ? (tooSmall, middle) : (middle, enough);
                }

                return $"{enough}";
            }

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
