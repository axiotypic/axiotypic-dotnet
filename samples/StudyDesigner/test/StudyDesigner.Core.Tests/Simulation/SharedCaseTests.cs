// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core.Simulation;

/// <summary>Checks the simulation against the cases that other versions of the app read too.</summary>
public class SharedCaseTests
{
    private static readonly SharedCases s_cases = SharedCases.Load();

    [Fact]
    public void Seeds_GiveTheSameStudies()
    {
        var section = s_cases.Seeds;
        Assert.Equal(6, section.Cases.Length);

        // These two seeds are not the same number in a double.
        Assert.Contains(section.Cases, row => row.Seed == (1UL << 53) + 1);
        Assert.Contains(section.Cases, row => row.Seed == ulong.MaxValue);
        Assert.All(section.Cases, row =>
        {
            var inputs = new StudyInputs { Design = row.Design, StandardDeviation = row.StandardDeviation };
            var report = StudySimulation.Run([row.Size], row.Replicate + 1, row.Seed,
                (size, random) =>
                {
                    var gain = row.GainStandardDeviation is { } spread
                        ? new NormalDistribution(row.Gain, spread).Sample(random)
                        : row.Gain;
                    return new SimulatedStudy<StudyData>(StudyData.Draw(inputs, size, gain, random), gain);
                },
                (data, study, _) => (Data: data, study.AnalysisSeed),
                cancellationToken: TestContext.Current.CancellationToken)[0];
            var outcome = report.Outcomes[row.Replicate];
            var (data, seed) = outcome.Result;

            Assert.Equal(row.AnalysisSeed, seed);
            Assert.Equal(row.TrueGain, outcome.Truth!.Value, section.AbsoluteTolerance);
            CheckStart(row.FirstChanged, data.Changed);
            Assert.Equal(row.Design == StudyDesign.TwoGroups, data.Usual is not null);
            Assert.Equal(row.FirstUsual is null, data.Usual is null);
            if (row.FirstUsual is { } usual)
            {
                CheckStart(usual, data.Usual!);
            }

            void CheckStart(double[] expected, double[] scores)
            {
                Assert.Equal(row.Size, scores.Length);
                Assert.Equal(3, expected.Length);
                Assert.All(expected, (score, i) => Assert.Equal(score, scores[i], section.AbsoluteTolerance));
            }
        });
    }

    [Fact]
    public void SeedThatIsANumber_IsRefused()
    {
        // A reader that stores numbers as doubles would round a large seed, so every seed in the file must be text.
        var text = SharedCases.ReadText();
        Assert.All(["seed", "analysisSeed", "referenceSeed", "comparisonSeed"], name =>
        {
            var changed = new Regex($"\"{name}\": \"([0-9]+)\"").Replace(text, $"\"{name}\": $1", 1);
            Assert.NotEqual(text, changed);
            Assert.Throws<JsonException>(() => SharedCases.Parse(changed));
        });
    }

    [Fact]
    public void Model_HasTheSameLogDensityAndGradient()
    {
        var section = s_cases.Models;
        Assert.Equal(6, section.Cases.Length);
        Assert.Equal([StudyDesign.TwoGroups, StudyDesign.OneGroup], section.Cases.Select(row => row.Design).Distinct());
        Assert.All(section.Cases, row =>
        {
            var inputs = new StudyInputs
            {
                Design = row.Design,
                StandardDeviation = row.StandardDeviation,
                PriorMean = row.PriorMean,
                PriorStandardDeviation = row.PriorStandardDeviation,
            };
            var model = CreateModel(null, inputs, new StudyData(row.Changed, row.Usual)).Compile();
            var gradient = new double[model.CoordinateCount];
            var logDensity = model.Evaluate(row.Coordinates, gradient);

            // The file names each parameter and gives the coordinates in the order of the model. The coordinate of the noise is
            // its logarithm.
            string[] names = row.Design == StudyDesign.TwoGroups ? ["gain", "noise", "center"] : ["gain", "noise"];
            Assert.Equal(names, model.Parameters.Select(parameter => parameter.Name));
            Assert.Equal(names.Order(), row.Parameters.Keys.Order());
            Assert.Equal(names.Length, row.Coordinates.Length);
            Assert.All(model.Parameters, (parameter, i) =>
            {
                var isNoise = parameter.Name == "noise";
                Assert.Equal(isNoise ? ParameterTransform.Log : ParameterTransform.Identity, parameter.Transform);
                Check(row.Parameters[parameter.Name], isNoise ? Math.Exp(row.Coordinates[i]) : row.Coordinates[i]);
            });
            Check(row.LogDensity, logDensity);
            Assert.Equal(row.Gradient.Length, gradient.Length);
            Assert.All(row.Gradient, (slope, i) => Check(slope, gradient[i]));
        });

        void Check(double expected, double actual) =>
            Assert.Equal(expected, actual, section.Tolerance * Math.Max(1, Math.Abs(expected)));
    }

    [Fact]
    public void Outcomes_GiveTheSameCounts()
    {
        var section = s_cases.Outcomes;
        Assert.Equal(6, section.Cases.Length);
        Assert.All(section.Cases, row =>
        {
            var report = Report(row);
            if (row.Expected is not { } expected)
            {
                var error = Assert.Throws<InvalidOperationException>(() => PosteriorSimulation.ThrowIfBroken(report));
                Assert.IsType<BadImageFormatException>(error.InnerException);
                return;
            }

            PosteriorSimulation.ThrowIfBroken(report);
            Assert.Equal(expected.WithoutAnswer, report.Failed);
            var shares = PosteriorSimulation.CountGoals(report, row.ClaimAbove, row.NarrowWidth);
            Check(expected.Goals.Claims, shares.Claims);
            Check(expected.Goals.Narrow, shares.Narrow);
            Check(expected.Goals.NarrowClaims, shares.NarrowClaims);
            Check(expected.Goals.Success, shares.Success);

            void Check(SharedCases.ExpectedGoal goal, SimulatedShare share)
            {
                Assert.Equal((double)goal.LowestCount / row.Outcomes.Length, share.Lowest);
                Assert.Equal((double)goal.HighestCount / row.Outcomes.Length, share.Highest);
                Assert.Equal(goal.LowestRate, share.Lowest);
                Assert.Equal(goal.HighestRate, share.Highest);
                Assert.Equal(goal.WilsonLower, share.Lower, section.AbsoluteTolerance);
                Assert.Equal(goal.WilsonUpper, share.Upper, section.AbsoluteTolerance);
            }
        });
    }

    [Fact]
    public void MissingFitWithoutATrueGain_RaisesOnlyTheOtherBounds()
    {
        var ruledOut = Find("Missing fits without a true gain cannot be successes");
        var possible = Find("A missing fit with a true gain could be a success");

        // Two fits are missing in both cases, so every study could have claimed a gain that an answer does not rule out.
        Assert.Equal(ruledOut.Claims, possible.Claims);
        Assert.True(ruledOut.Claims.HighestRate > ruledOut.Claims.LowestRate);

        // The possible rates are one number, and only the error of the simulation is left around it.
        Assert.Equal(ruledOut.Success.LowestRate, ruledOut.Success.HighestRate);
        Assert.True(ruledOut.Success.WilsonUpper > ruledOut.Success.HighestRate);
        Assert.True(possible.Success.HighestRate > possible.Success.LowestRate);
        Assert.True(possible.Success.WilsonUpper > ruledOut.Success.WilsonUpper);

        static SharedCases.ExpectedGoals Find(string name) =>
            Assert.Single(s_cases.Outcomes.Cases, row => row.Name == name).Expected!.Goals;
    }

    private static StudySimulationReport<StudyAnswer> Report(SharedCases.OutcomeCase row)
    {
        // One worker starts the studies in order, so each one takes the next outcome.
        var next = 0;
        return StudySimulation.Run([10], row.Outcomes.Length, 1,
            (_, _) =>
            {
                var outcome = row.Outcomes[next++];
                return new SimulatedStudy<SharedCases.Outcome>(outcome, outcome.TrueGain);
            },
            (outcome, _, _) => outcome.Status switch
            {
                SharedCases.OutcomeStatus.Answered =>
                    new StudyAnswer(outcome.ProbabilityOfGain!.Value, outcome.IntervalWidth!.Value),
                SharedCases.OutcomeStatus.UnsoundFit => throw new UnsoundFitException(),
                _ => throw new BadImageFormatException("A library is broken."),
            },
            maxDegreeOfParallelism: 1, cancellationToken: TestContext.Current.CancellationToken)[0];
    }

    // The app keeps this method to itself. The first argument only names the class, which is static.
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod)]
    private static safe extern Model CreateModel(
        [UnsafeAccessorType("StudyDesigner.Core.Simulation.PosteriorSimulation, StudyDesigner.Core")] object? simulation,
        StudyInputs inputs, StudyData data);
}
