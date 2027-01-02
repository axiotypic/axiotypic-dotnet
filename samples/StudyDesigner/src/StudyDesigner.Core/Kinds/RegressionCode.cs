// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Kinds.CodeText;

namespace StudyDesigner.Core.Kinds;

/// <summary>Writes the program for the coefficient of a regression.</summary>
internal static class RegressionCode
{
    /// <summary>Creates the source of a C# file-based app.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    // Axiotypic.Statistics has no planned test for a regression coefficient, so the program does what StudyTest does.
    public static string Create(RegressionInputs inputs)
    {
        var regression = inputs.Regression;
        var twoSided = inputs.TTest.Claim == StudyClaim.GainOrLoss;
        var (level, target, size) = (Write(inputs.TTest.Level), Write(inputs.Target.Target), inputs.TTest.PlannedSize);

        // A gain is always positive on the page, but the coefficient of a cause that lowers the outcome is not.
        var (gain, direction, share) = regression.LowersOutcome
            ? (Write(-inputs.Expected.Gain), "Less", "CumulativeProbability")
            : (Write(inputs.Expected.Gain), "Greater", "UpperProbability");
        var matters = inputs.Goals.GainThatMatters;
        var least = (regression.LowersOutcome && matters > 0 ? "-" : "") + Write(matters);
        var (relevant, counted) = matters > 0
            ? ($", relevant: {least}", " Only those from the relevant one on count as a success.")
            : ("", "");
        var alternative = twoSided ? "TwoSided" : direction;
        var meaning = regression.LowersOutcome ? "\n// A gain is a lower outcome, so the effect of the cause is negative." : "";
        var success = inputs.Expected.GainIsUncertain
            ? $$"""

                // The effects that are plausible before the study.{{counted}} A two-sided test claims a gain when the one-sided test at half its level does.
                // A test of one mean with this standard deviation and size has the standard error and the degrees of freedom of the regression.
                var effects = new NormalDistribution(mean: {{gain}}, standardDeviation: {{Write(inputs.Expected.GainStandardDeviation)}});
                double Succeed(int people) => Average(people, error => PlannedTTest.OneSample(error * Math.Sqrt(people - others - 1), AlternativeHypothesis.{{direction}}, {{Write(twoSided ? inputs.TTest.Level / 2 : inputs.TTest.Level)}}).GetProbabilityOfSuccess(people - others - 1, effects{{relevant}}));
                Console.WriteLine($"Probability of success: {Succeed({{size}}):P1}");
                Console.WriteLine($"Size for the target success: {FindSize(Succeed, highest: effects.{{share}}({{least}}))}");

                """
            : "";
        var precision = twoSided
            ? $$"""
                Console.WriteLine($"Claims in the wrong direction: {Average({{size}}, error => GetResult({{size}}, error) is var result ? result.Power * result.WrongSignRate : 0) / power:P1}");

                // A test of one mean with this standard deviation and size has the same interval as the regression.
                double BeNarrow(int people) => Average(people, error => PlannedTTest.OneSample(error * Math.Sqrt(people - others - 1), level: {{level}}).GetProbabilityOfWidth(people - others - 1, width: {{Write(inputs.Goals.NarrowWidth)}}));
                Console.WriteLine($"Chance of a narrow interval: {BeNarrow({{size}}):P1}");
                Console.WriteLine($"Size for a narrow interval: {FindSize(BeNarrow, highest: 1)}");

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
            const double spread = {{Write(inputs.Expected.StandardDeviation)}} * {{Write(regression.Spread)}};
            {{meaning}}
            var power = GetPower({{size}});
            Console.WriteLine($"Power: {power:P1}");
            Console.WriteLine($"Exaggeration: {Average({{size}}, error => GetResult({{size}}, error) is var result ? result.Power * result.Exaggeration : 0) / power:F2}");
            Console.WriteLine($"Size for the target power: {FindSize(GetPower, highest: 1)}");
            {{precision}}{{success}}
            static double GetPower(int people) => Average(people, error => GetResult(people, error).Power);

            // What to expect from the studies with the same standard error.
            static PlannedTTestResult GetResult(int people, double error) => PlannedTTest.FromStandardError(
                effect: {{gain}}, error, people - others - 2, AlternativeHypothesis.{{alternative}}, {{level}});

            // Each study has other people, so the cause varies more in some studies than in others, and that makes the standard error
            // smaller. This averages a result over the variation. It has a chi-squared distribution if the variables have normal ones,
            // and then its square root is hardly ever more than 5 away from the middle.
            static double Average(int people, Func<double, double> getResult)
            {
                var variation = new ChiSquaredDistribution(people - others - 1);
                var middle = Math.Sqrt(variation.DegreesOfFreedom);
                return Integrate.GaussLegendre(root => 2 * root * variation.Density(root * root) * getResult(spread / root),
                    Math.Max(0, middle - 5), middle + 5, order: 24);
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
}
