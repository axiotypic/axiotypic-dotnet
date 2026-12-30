#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Does each fit agree with an answer that we can work out another way? README.md derives the answers and the limits.
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

const ulong FirstSeed = 826_000;
const int Chains = 4;
// Two or four readings can leave a steep wall beside a long slope. Take smaller steps than the default of 0.9.
const double NoiseTarget = 0.99;
const double Tail90 = 1.6448536269514722; // The 95th percentile of a standard normal distribution.
using var page = new ConsoleContentWriter(Console.Out);

Suppliers();
Batches();
ScalePriors();
Offset("Recovery with a correct gauge", experiment: 1, offset: 0);
Ranks();
Offset("Stress with a gauge that reads 2.5 too high", experiment: 3, offset: 2.5);
Rounding();

// Three suppliers have different rates of faulty parts. A box of ten parts holds three faulty ones.
void Suppliers()
{
    string[] names = ["A", "B", "C"];
    double[] share = [0.6, 0.3, 0.1], faulty = [2, 5, 10], sound = [18, 15, 10];
    var model = new Model();
    var rate = model.Parameter("rate", new Beta(Expr.Constant(faulty), Expr.Constant(sound)), new Dimension("supplier", names));

    // NUTS cannot sample a choice between suppliers. Add up the three possibilities and record each one's share.
    var joint = new Binomial(rate).LogProbabilities(Response.Binomial([3, 3, 3], 10)) + Expr.Constant([.. share.Select(p => Math.Log(p))]);
    model.AddLogDensity(LogSumExp(joint));
    model.Deterministic("supplier", Exp(joint - LogSumExp(joint)));
    var fit = Reference(model, 1);

    // The chance of the counts under a beta prior is a ratio of products of consecutive numbers.
    double[] weight = [.. share.Select((p, i) => p * Rising(faulty[i], 3) * Rising(sound[i], 7) / Rising(faulty[i] + sound[i], 10))];
    page.WriteHeading(1, "Which supplier sent the box?");
    Check(fit);
    page.WriteTable(names.Select((name, i) =>
        {
            var exact = weight[i] / weight.Sum();
            return (Name: name, Prior: share[i], Exact: exact, Fit: fit["supplier"].Summary(i).Mean, Limit: Math.Sqrt(exact * (1 - exact)) / 8);
        }),
        new("Supplier", row => row.Name),
        new("Before", row => row.Prior) { Format = "F4" },
        new("Exact", row => row.Exact) { Format = "F4" },
        new("Fit", row => row.Fit) { Format = "F4" },
        new("Limit", row => row.Limit) { Format = "F4" },
        new("Within", row => Math.Abs(row.Fit - row.Exact) <= row.Limit));

    static double Rising(double start, int count) => Enumerable.Range(0, count).Aggregate(1.0, (product, i) => product * (start + i));
}

// The label says supplier B. Learn its rate from two boxes, one at a time and then together.
void Batches()
{
    var first = Rate([3]);
    var one = Reference(first, 2);
    var next = one.BeginUpdate();
    next.Observe("second", new Binomial(next.Retain("rate")), Response.Binomial([4], 10));
    var updated = next.Update(drawsEach: 1, seed: FirstSeed + 3);
    var both = Reference(Rate([3, 4]), 4);
    (string Data, ElementSummary Fit, double Faulty, double Sound)[] rows =
        [("First box", one["rate"].Summary(), 8, 22), ("Second box as an update", updated["rate"].Summary(), 12, 28),
            ("Both boxes together", both["rate"].Summary(), 12, 28)];
    page.WriteHeading(1, "How often does supplier B send a faulty part?");
    Check(one);
    Check(both);
    page.WriteTable(rows.Select(row =>
        {
            var total = row.Faulty + row.Sound;
            var mean = row.Faulty / total;
            return (row.Data, row.Fit, Mean: mean, Sd: Math.Sqrt(mean * (1 - mean) / (total + 1)));
        }),
        new("Data", row => row.Data),
        new("Exact mean", row => row.Mean) { Format = "F4" },
        new("Mean", row => row.Fit.Mean) { Format = "F4" },
        new("Exact SD", row => row.Sd) { Format = "F4" },
        new("SD", row => row.Fit.StandardDeviation) { Format = "F4" },
        new("Limit", row => row.Sd / 8) { Format = "F4" },
        new("ESS", row => row.Fit.EffectiveSampleSize) { Format = "F0" },
        new("Within", row => Math.Max(Math.Abs(row.Fit.Mean - row.Mean), Math.Abs(row.Fit.StandardDeviation - row.Sd)) <= row.Sd / 8));

    static Model Rate(int[] faulty)
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(5, 15));
        model.Observe("faulty", new Binomial(rate), Response.Binomial(faulty, 10));
        return model;
    }
}

// Move a prior on a standard deviation to the variance, with and without the change of variables.
void ScalePriors()
{
    double[] four = [-0.4, 0.8, 1.6, -0.8];
    double[] forty = [.. Enumerable.Repeat(four, 10).SelectMany(x => x)];
    var rows = new List<(int Readings, ScalePrior Prior, ElementSummary Fit, double Exact, double Sd)>();
    page.WriteHeading(1, "What changes when the prior moves to the variance?");
    foreach (var readings in new[] { four, forty })
    {
        foreach (var prior in new[] { ScalePrior.StandardDeviation, ScalePrior.VarianceWithTerm, ScalePrior.VarianceWithoutTerm })
        {
            var fit = Reference(Noise(readings, prior), 5 + rows.Count);
            Check(fit);

            // On the scale of the standard deviation s, leaving out the term multiplies the prior by s.
            var power = (prior == ScalePrior.VarianceWithoutTerm ? 1 : 0) - readings.Length;
            var squares = readings.Sum(y => y * y);
            double Weight(double s) => Math.Exp((power * Math.Log(s)) - (s * s / 2) - (squares / (2 * s * s)));
            var mass = Integrate(Weight, 0, 8);
            var mean = Integrate(s => s * Weight(s), 0, 8) / mass;
            var variance = Integrate(s => (s - mean) * (s - mean) * Weight(s), 0, 8) / mass;
            rows.Add((readings.Length, prior, fit["noise"].Summary(), mean, Math.Sqrt(variance)));
        }
    }

    page.WriteTable(rows,
        new("Prior on", row => row.Prior),
        new("Readings", row => row.Readings),
        new("Exact", row => row.Exact) { Format = "F4" },
        new("Fit", row => row.Fit.Mean) { Format = "F4" },
        new("Limit", row => row.Sd / 8) { Format = "F4" },
        new("ESS", row => row.Fit.EffectiveSampleSize) { Format = "F0" },
        new("Within", row => Math.Abs(row.Fit.Mean - row.Exact) <= row.Sd / 8));
}

// Measure the same part, with true value 3, in many datasets. The model always assumes a correct gauge.
void Offset(string heading, int experiment, double offset)
{
    const int Datasets = 200, Readings = 4;
    const double Truth = 3, Noise = 2, PriorSd = 2;
    var attempts = InParallel(Datasets, i =>
    {
        var seed = Block(experiment, i);
        double[] y = [.. Normals(new Philox(seed), Readings).Select(z => Truth + offset + (Noise * z))];
        var model = new Model();
        model.Observe("reading", new Normal(model.Parameter("value", new Normal(0, PriorSd)), Noise), y);
        return (Average: y.Average(), Fit: Fit(model, "value", i, seed + 1, 0.9));
    });

    // Four readings carry 0.8 of the precision. The prior mean of zero carries the rest.
    const double Precision = (Readings / (Noise * Noise)) + (1 / (PriorSd * PriorSd));
    const double Weight = Readings / (Noise * Noise) / Precision;
    var posteriorSd = Math.Sqrt(1 / Precision);
    var half = Tail90 * posteriorSd;
    var bias = ((Weight - 1) * Truth) + (Weight * offset);
    var spread = Weight * Noise / Math.Sqrt(Readings);
    var coverage = NormalProbability((-half - bias) / spread, (half - bias) / spread);
    var sampling = 5 * posteriorSd / Math.Sqrt(400.0 * Datasets);

    page.WriteHeading(1, heading);
    page.WriteLine($"True value {Truth}, {Readings} readings per dataset. {Seeds(experiment)}");
    if (!Report(attempts.Select(x => x.Fit), "one model"))
    {
        return;
    }

    var fits = attempts.Select(x => x.Fit.Summary!).ToArray();
    var means = attempts.Select(x => Weight * x.Average).ToArray();
    (string Measure, double Fits, double Same, double All, double Limit)[] rows =
        [("Bias", fits.Average(x => x.Mean) - Truth, means.Average() - Truth, bias, 5 * spread / Math.Sqrt(Datasets)),
            ("Width", fits.Average(x => x.Upper - x.Lower), 2 * half, 2 * half, 3 * sampling),
            ("Coverage", fits.Count(x => x.Lower <= Truth && Truth <= x.Upper) / (double)Datasets,
                means.Count(x => Math.Abs(x - Truth) <= half) / (double)Datasets, coverage,
                5 * Math.Sqrt(coverage * (1 - coverage) / Datasets))];
    page.WriteTable(rows,
        new("Measure", row => row.Measure),
        new("Fits", row => row.Fits) { Format = "F4" },
        new("Exact, same data", row => row.Same) { Format = "F4" },
        new("Exact, all data", row => row.All) { Format = "F4" },
        new("Limit", row => row.Limit) { Format = "F4" },
        new("Within", row => Math.Abs(row.Fits - row.All) <= row.Limit));
    page.WriteLine($"On the same data the bias may differ by {sampling:F4}. Within: {Math.Abs(rows[0].Fits - rows[0].Same) <= sampling}");
    page.WriteLine($"Known bias: {(Weight - 1) * Truth:F4} from the prior and {Weight * offset:F4} from the gauge.");
}

// Draw the noise from its prior, then two readings. The rank of the truth among four draws should be uniform.
void Ranks()
{
    const int Datasets = 500, Bins = Chains + 1;
    ScalePrior[] priors = [ScalePrior.StandardDeviation, ScalePrior.VarianceWithTerm, ScalePrior.VarianceWithoutTerm];
    var attempts = InParallel(Datasets, i =>
    {
        // The absolute value of a normal draw has the half-normal law. No model or library prior enters here.
        var seed = Block(2, i);
        double[] z = [.. Normals(new Philox(seed), 3)];
        var truth = Math.Abs(z[0]);
        double[] y = [truth * z[1], truth * z[2]];
        var squares = (y[0] * y[0]) + (y[1] * y[1]);
        double LogLikelihood(double s) => (-2 * Math.Log(s)) - (squares / (2 * s * s));
        return priors.Select((prior, c) =>
        {
            var fit = Fit(Noise(y, prior), "noise", i, seed + 1 + (ulong)c, NoiseTarget);
            var ties = seed + 4 + (2 * (ulong)c);
            return (Fit: fit, Noise: Rank(truth, fit.Last, ties),
                Likelihood: Rank(LogLikelihood(truth), [.. fit.Last.Select(LogLikelihood)], ties + 1));
        }).ToArray();
    });

    // Two tails, five ranks, two quantities and three priors share a chance of 0.001 of any false alarm.
    const double Tail = 0.001 / (2 * Bins * 2 * 3);
    var count = new BinomialDistribution(Datasets, 1.0 / Bins);
    var (lower, upper) = (count.Quantile(Tail), count.Quantile(1 - Tail));
    page.WriteHeading(1, "Simulation-based calibration of the noise");
    page.WriteLine($"Two readings per dataset. {Seeds(2)}");
    page.WriteLine($"Each rank count should be from {lower} to {upper}.");
    var rows = new List<(ScalePrior Prior, string Quantity, int[] Counts)>();
    for (var c = 0; c < priors.Length; c++)
    {
        var group = attempts.Select(x => x[c]).ToArray();
        if (Report(group.Select(x => x.Fit), $"{priors[c]}"))
        {
            page.WriteLine($"Lowest bulk ESS: {group.Min(x => x.Fit.Summary!.BulkEffectiveSampleSize):F0}");
            rows.Add((priors[c], "Noise", Histogram(group.Select(x => x.Noise))));
            rows.Add((priors[c], "Log likelihood", Histogram(group.Select(x => x.Likelihood))));
        }
    }

    page.WriteTable(rows,
        new("Prior on", row => row.Prior),
        new("Quantity", row => row.Quantity),
        new("Rank 0", row => row.Counts[0]),
        new("Rank 1", row => row.Counts[1]),
        new("Rank 2", row => row.Counts[2]),
        new("Rank 3", row => row.Counts[3]),
        new("Rank 4", row => row.Counts[4]),
        new("Limits", row => row.Counts.All(n => lower <= n && n <= upper) ? "inside" : "outside"));

    static int[] Histogram(IEnumerable<int> ranks)
    {
        var bins = new int[Bins];
        foreach (var rank in ranks)
        {
            bins[rank]++;
        }

        return bins;
    }

    static int Rank(double truth, double[] draws, ulong seed) =>
        draws.Count(x => x < truth) + new Philox(seed).NextInt32(draws.Count(x => x == truth) + 1);
}

// The gauge rounds to whole units, so four readings of a quiet part can all be zero.
void Rounding()
{
    const int Datasets = 32;
    const double Truth = 0.5;
    ScalePrior[] priors = [ScalePrior.FlatLogVariance, ScalePrior.StandardDeviation];
    var attempts = InParallel(Datasets, i =>
    {
        var seed = Block(4, i);
        double[] y = [.. Normals(new Philox(seed), 4).Select(z => Math.Round(Truth * z))];
        return (Zero: y.All(x => x == 0), Fits: priors.Select((prior, c) => Fit(Noise(y, prior), "noise", i, seed + 1 + (ulong)c, NoiseTarget)).ToArray());
    });

    page.WriteHeading(1, "Stress with a gauge that rounds");
    page.WriteLine($"True noise {Truth}, 4 readings per dataset. {Seeds(4)}");
    page.WriteLine($"Chance that every reading is zero: {Math.Pow(NormalProbability(-0.5 / Truth, 0.5 / Truth), 4):F4}");
    page.WriteLine($"Datasets with every reading zero: {string.Join(' ', Enumerable.Range(0, Datasets).Where(i => attempts[i].Zero))}");
    for (var c = 0; c < priors.Length; c++)
    {
        var fits = attempts.Select(x => x.Fits[c]).ToArray();
        Report(fits, $"{priors[c]}");
        var failed = fits.Count(x => x.Problem.Length > 0);
        var hopeless = Enumerable.Range(0, Datasets).Count(i => attempts[i].Zero && fits[i].Problem.Length > 0);
        page.WriteLine($"No average is reported. Of the {failed} failed fits, {hopeless} have only zero readings and so no posterior.");
    }
}

// One model for the noise of a gauge that reads zero on average, with four choices of prior.
static Model Noise(double[] readings, ScalePrior prior)
{
    var model = new Model();
    Expr noise;
    switch (prior)
    {
        case ScalePrior.StandardDeviation:
            noise = model.Parameter("noise", new HalfNormal(1));
            break;
        case ScalePrior.FlatLogVariance:
            // This prior has no finite integral, so the readings must supply what it lacks.
            noise = model.Deterministic("noise", Exp(model.FreeParameter("logVariance") / 2));
            break;
        default:
            // HalfNormal(1) has density proportional to exp(-s²/2). In terms of the variance v = s² that is exp(-v/2).
            var variance = model.Parameter("variance", new Exponential(0.5));
            if (prior == ScalePrior.VarianceWithTerm)
            {
                // The change of variables is ds/dv = 1 / (2 sqrt(v)). The constant 2 does not matter here.
                model.AddLogDensity(-0.5 * Log(variance));
            }

            noise = model.Deterministic("noise", Sqrt(variance));
            break;
    }

    model.Observe("reading", new Normal(0, noise), readings);
    return model;
}

// A longer fit for each table with an exact answer.
static Posterior Reference(Model model, int run) =>
    model.Sample(new NutsOptions(FirstSeed + (ulong)run) { Chains = Chains, Warmup = 1000, Draws = 2500 });

void Check(Posterior fit) =>
    page.WriteLine($"Fit with seed {fit.Options.Seed}: {(fit.CheckSampling() is { Passed: false } check ? Problems(check) : "sampling check passed")}");

// Keep every attempt. A fit fails if the sampler stops or if any sampling check fails or cannot run.
static Attempt Fit(Model model, string quantity, int dataset, ulong seed, double target)
{
    var options = new NutsOptions(seed)
    {
        Chains = Chains,
        Warmup = 500,
        Draws = 1000,
        TargetAcceptance = target,
        MaxDegreeOfParallelism = 1
    };
    var run = NutsSampler.SampleRecorded(model.Compile(), options);
    if (!run.Succeeded)
    {
        return new(dataset, null, [], run.Failure.GetBaseException().Message);
    }

    // Neighboring draws are related, so take one draw from each independent chain for the ranks.
    var fit = run.Sample.ToPosterior();
    var draws = fit[quantity].Draws();
    double[] last = [.. Enumerable.Range(1, Chains).Select(chain => draws[(chain * options.Draws) - 1])];
    return new(dataset, fit[quantity].Summary(), last, Problems(fit.CheckSampling()));
}

static string Problems(SamplingCheck check) =>
    string.Join(", ", check.Findings.Select(x => x.Diagnostic).Concat(check.Unavailable.Select(x => x.Diagnostic)).Distinct());

// Returns false if a fit has no draws, because an average over the rest would describe different datasets.
bool Report(IEnumerable<Attempt> attempts, string label)
{
    var all = attempts.ToArray();
    var stopped = all.Count(x => x.Summary is null);
    var problems = all.Where(x => x.Problem.Length > 0).ToArray();
    page.WriteLine($"Fits with {label}: {all.Length} attempted, {stopped} stopped, {problems.Length - stopped} failed a sampling check.");
    if (problems.Length > 0)
    {
        page.WriteTable(problems.GroupBy(x => x.Problem),
            new("Fits", group => group.Count()),
            new("Problem", group => group.Key),
            new("Datasets", group => string.Join(' ', group.Select(x => x.Dataset))));
    }

    if (stopped > 0)
    {
        page.WriteLine("The comparison is unresolved, because a fit has no draws.");
    }

    return stopped == 0;
}

// Each experiment gets 100,000 seeds and each dataset ten of them: the data, up to three fits and six for ties.
static ulong Block(int experiment, int dataset) => FirstSeed + (100_000 * (ulong)experiment) + (10 * (ulong)dataset);

static string Seeds(int experiment) =>
    $"Data seeds are {Block(experiment, 0)} plus ten times the dataset number. Each fit adds one more.";

static T[] InParallel<T>(int datasets, Func<int, T> run) =>
    [.. Enumerable.Range(0, datasets).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(run)];

static double[] Normals(Philox random, int count)
{
    var values = new double[count];
    for (var i = 0; i < count; i++)
    {
        var radius = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble()));
        values[i] = radius * Math.Cos(2 * Math.PI * random.NextDouble());
    }

    return values;
}

static double NormalProbability(double lower, double upper) =>
    Integrate(x => Math.Exp(-x * x / 2) / Math.Sqrt(2 * Math.PI), lower, upper);

static double Integrate(Func<double, double> f, double lower, double upper)
{
    const int Cells = 4000;
    var width = (upper - lower) / Cells;
    return width * Enumerable.Range(0, Cells).Sum(i => f(lower + ((i + 0.5) * width)));
}

internal enum ScalePrior { StandardDeviation, VarianceWithTerm, VarianceWithoutTerm, FlatLogVariance }

internal sealed record Attempt(int Dataset, ElementSummary? Summary, double[] Last, string Problem);
