#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How many pupils do we need to find out whether a new lesson raises test scores, if the analysis is Bayesian?
//
// Make up many studies, analyze each one as we will analyze the real one, and count how many reach a goal.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

const double SureEnough = 0.975; // Claim a gain if its probability is above this.
const double Narrow = 7;         // An interval no wider than this, in points, would tell us enough about the gain.
int[] sizes = [50, 70];          // Pupils in each group.

// 200 studies give a first idea in less than a minute. Pass a larger number to plan a real study.
var studies = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 200;
using var page = new ConsoleContentWriter(Console.Out);

// An earlier study had 12 pupils in each group. The data are made up.
double[] usualBefore = [46, 58, 39, 51, 62, 44, 55, 48, 35, 53, 60, 47];
double[] lessonBefore = [57, 49, 66, 52, 71, 45, 60, 55, 40, 63, 58, 54];
var earlier = Analysis(usualBefore, lessonBefore).Sample(new NutsOptions(1701) { Draws = 2000 });
page.WriteHeading(1, "What the earlier study says");
page.WriteLine($"Every check passed: {earlier.CheckSampling().Passed}");
string[] quantities = ["center", "gain", "noise"];
page.WriteTable(quantities.Select(name => (Name: name, Summary: earlier[name].Summary())),
    new("Quantity", row => row.Name),
    new("Mean", row => row.Summary.Mean) { Format = "F1" },
    new("SD", row => row.Summary.StandardDeviation) { Format = "F1" });

// Plan with four ideas of what is true. The analysis sees none of them.
page.WriteHeading(1, "The goals");
page.WriteLine($"Claim a gain: its probability is above {SureEnough}.");
page.WriteLine($"Narrow interval: the 95% interval is no wider than {Narrow} points.");
page.WriteLine($"Each share below comes from {studies} simulated studies, with a 95% interval in brackets.");
Plan("If there is no gain", _ => (50, 0, 10));
Plan("If the gain is 5 points", _ => (50, 5, 10));

// We expect 5 points but are unsure.
var belief = new NormalDistribution(mean: 5, standardDeviation: 3);
Plan("If the gain is uncertain", random => (50, belief.Sample(random), 10));

// Take all three values from the same draw, because the fit may link them.
double[] centers = earlier["center"].Draws(), gains = earlier["gain"].Draws(), noises = earlier["noise"].Draws();
Plan("If the earlier study is the guide", random =>
{
    var draw = random.NextInt32(gains.Length);
    return (centers[draw], gains[draw], noises[draw]);
});

void Plan(string heading, Func<IRandomSource, (double Center, double Gain, double Noise)> drawTruth)
{
    var reports = StudySimulation.Run(sizes, studies, seed: 1702,
        generate: (size, random) =>
        {
            var (center, gain, noise) = drawTruth(random);
            var usual = new NormalDistribution(center - (gain / 2), noise);
            var lesson = new NormalDistribution(center + (gain / 2), noise);
            return new SimulatedStudy<(double[] Usual, double[] Lesson)>(
                (usual.Sample(size, random), lesson.Sample(size, random)), Truth: gain);
        },
        analyze: (data, study, cancellationToken) =>
        {
            // The simulation already runs several studies at once, so give each fit one worker.
            var options = new NutsOptions(study.AnalysisSeed) { Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 1 };
            var fit = Analysis(data.Usual, data.Lesson).Sample(options, cancellationToken: cancellationToken);

            // A study without a sound fit has no answer. It counts as missing.
            if (!fit.CheckSampling().Passed)
            {
                throw new InvalidOperationException("The fit did not pass its checks.");
            }

            var gain = fit["gain"];
            return new Answer(gain.Probability(points => points > 0), gain.Quantile(0.975) - gain.Quantile(0.025));
        });

    Goal[] goals =
    [
        new("Claim a gain", (answer, _) => Claims(answer)),
        new("Claim a gain that is there", (answer, gain) => Claims(answer) && gain > 0),
        new("Narrow interval", (answer, _) => answer.Width <= Narrow),
        new("Claim and narrow interval", (answer, _) => Claims(answer) && answer.Width <= Narrow),
    ];
    page.WriteHeading(1, heading);
    page.WriteTable(goals,
        [new("Goal", goal => goal.Name), .. reports.Select(report =>
            new ContentColumn<Goal>($"{report.Size} in each group", goal => Describe(report.GetRate(goal.Met))))]);
    page.WriteLine($"Studies without an answer: {reports.Sum(report => report.Failed)} of {sizes.Length * studies}");
}

static bool Claims(Answer answer) => answer.ProbabilityOfGain > SureEnough;

// If some studies have no answer, give the lowest and highest share that they allow instead of one number.
static string Describe(SimulatedRate share)
{
    var culture = CultureInfo.InvariantCulture;
    var percent = share.Missing == 0
        ? string.Create(culture, $"{100 * share.Rate:F1}%")
        : string.Create(culture, $"{100 * share.LowestRate:F1}-{100 * share.HighestRate:F1}%");
    return string.Create(culture, $"{percent} ({100 * share.Lower:F1} to {100 * share.Upper:F1})");
}

// The analysis that we plan to use. Its priors state what a reader should accept, not what we hope for.
static Model Analysis(double[] usual, double[] lesson)
{
    var model = new Model();
    var gain = model.Parameter("gain", new Normal(0, 5));
    var noise = model.Parameter("noise", new HalfNormal(20));

    // The center is halfway between the two groups. The sampler moves more easily than with the mean of one group.
    var center = model.Parameter("center", new Normal(50, 20));
    model.Observe("usual", new Normal(center - (gain / 2), noise), usual);
    model.Observe("lesson", new Normal(center + (gain / 2), noise), lesson);
    return model;
}

// What we keep from the analysis of one study.
internal readonly record struct Answer(double ProbabilityOfGain, double Width);

// Met takes the answer of a study and its true gain.
internal sealed record Goal(string Name, Func<Answer, double, bool> Met);
