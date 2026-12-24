// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How much do success rates differ between groups, and what is each group's rate?
//
// A small group's own rate is a noisy estimate. This model also learns how far groups vary, and uses that to pull
// each estimate toward the average: a long way for small groups, hardly at all for large ones.

using System.Globalization;
using Axiotypic.Bayesian;
using Axiotypic.Modeling;

int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];

// The average is on the log odds scale, where 0 means a rate of one half. The spread says how far groups vary.
var model = new Model();
var average = model.Parameter("average", new Normal(0, 1.5));
var spread = model.Parameter("spread", new HalfNormal(1));

// Each group gets a standard normal deviation. Multiplying by the shared spread gives its effect on the log odds.
// The sampler finds this form easier than a prior on the effect itself when the spread is small.
var deviation = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", trials.Length));
var rate = model.Deterministic("rate", Functions.Logistic(average + (spread * deviation)));
model.Observe("successes", BinomialLikelihood.FromProbability(rate), Response.Binomial(successes, trials));

// A higher target acceptance makes the sampler take smaller steps, which can prevent divergences.
var fit = model.Sample(new NutsOptions(Seed: 1) { Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.95 });
var prediction = PredictNewGroup(fit);
Print([.. fit.Summary(), .. prediction.Summary()]);
Console.WriteLine($"{fit.Chains} chains of {fit.Draws} draws, {fit.Divergences} divergences");

// Save the draws, so that another program can use them without fitting again.
var path = Path.GetTempFileName();
using (var file = File.Create(path))
{
    fit.Save(file);
}

using (var file = File.OpenRead(path))
{
    var loaded = ParameterDraws.Load<Posterior>(file);
    var same = loaded.Summary().SequenceEqual(fit.Summary())
        && PredictNewGroup(loaded).Summary().SequenceEqual(prediction.Summary());
    Console.WriteLine($"Same answers from the saved file: {same}");
}

File.Delete(path);

// A new group has no data, so its deviation comes from the prior. Each draw pairs a new deviation with the average and
// the spread of one draw from the fit. The result covers both what the fit does not know and how groups differ.
static UpdatedPosterior PredictNewGroup(Posterior fit)
{
    var next = fit.BeginUpdate();
    var deviation = next.Parameter("newDeviation", new Normal(0, 1));
    next.Deterministic("newRate", Functions.Logistic(next.Fitted("average") + (next.Fitted("spread") * deviation)));
    return next.Update();
}

// R-hat compares the chains, and should be close to 1. The new group has none, because its draws are not a chain.
static void Print(IEnumerable<ElementSummary> rows)
{
    Console.WriteLine("variable           mean       sd       5%      95%      ess   r-hat");
    foreach (var row in rows)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{row.Name,-14} {row.Mean,8:F4} {row.StandardDeviation,8:F4} {row.Lower,8:F4} {row.Upper,8:F4} {row.EffectiveSampleSize,8:F0} {row.RHat,7:F3}"));
    }
}
