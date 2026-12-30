#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include LearningModel.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Models of memory, choice and learning. README.md describes each model and explains the output.
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

using var page = new ConsoleContentWriter(Console.Out);
Forgetting();
Detection();
Learning();

// How fast does each person forget a list of 20 words?
void Forgetting()
{
    const int Words = 20, People = 24, Stayed = 16;
    const double Start = 0.95, B = 0.8, Typical = 0.5, Spread = 0.5;
    double[] tests = [1, 2, 4, 7, 14, 28];

    // Simulate one row per person and test. The last eight people leave after two tests, so they have fewer rows.
    var random = new Philox(1432);
    double[] trueRate = [.. Repeat(People, () => Typical * Math.Exp(Spread * NormalDistribution.Standard.Sample(random)))];
    double TrueShare(int i, double time) => Start * Math.Pow((B * time) + 1, -trueRate[i]);
    var rows = (from i in Enumerable.Range(0, People)
                from test in i < Stayed ? tests : tests[..2]
                select (Person: $"P{i + 1:00}", Day: test, Recalled: Repeat(Words, random.NextDouble).Count(u => u < TrueShare(i, test)))).ToArray();
    string[] person = [.. rows.Select(row => row.Person)];
    double[] day = [.. rows.Select(row => row.Day)];
    int[] recalled = [.. rows.Select(row => row.Recalled)];

    // A column of text has no list of its groups, so supply one. Without it, Create throws an exception.
    var people = GroupIndex.Create(Series.Create(person, name: "person"), levels: [.. person.Distinct()]);
    var model = new Model();
    var start = model.Parameter("start", new Beta(4, 1));
    var b = model.Parameter("b", new LogNormal(0, 1));
    var center = model.Parameter("center", new Normal(-1, 1));
    var spread = model.Parameter("spread", new HalfNormal(1));
    var z = model.ParameterBy("z", new Normal(0, 1), people);
    var rate = Exp(center + (spread * z));

    // The power (b t + 1)^-rate, with the rate of the person in each row.
    var share = start * Exp(-rate[people] * Log((b * day) + 1));
    model.Observe("recalled", new Binomial(share), Response.Binomial(recalled, Words));

    // What share would each person recall on day 28? Compare with someone who has the typical rate.
    var typical = model.Deterministic("typical", Exp(center));
    var last = Log((b * tests[^1]) + 1);
    model.Deterministic("own", start * Exp(-rate * last));
    model.Deterministic("anyone", start * Exp(-typical * last));
    var fit = model.Sample(new NutsOptions(1433) { Draws = 2000 });
    Report("Forgetting, with one rate per person", fit, "start", "b", "typical", "spread");
    var own = fit["own"].Summaries();
    var anyone = fit["anyone"].Summary().Mean;
    foreach (var (taken, members) in Enumerable.Range(0, People).GroupBy(i => i < Stayed ? tests.Length : 2, (taken, members) => (taken, members.ToArray())))
    {
        var ownError = members.Average(i => Math.Abs(own[i].Mean - TrueShare(i, tests[^1])));
        var typicalError = members.Average(i => Math.Abs(anyone - TrueShare(i, tests[^1])));
        page.WriteLine($"Mean error on day 28 after {taken} tests: {ownError:F3} with their own rates, {typicalError:F3} with the typical rate");
    }

    // Least squares often uses averages over people. Take those who came to every test.
    LeastSquares(tests, [.. recalled.Take(Stayed * tests.Length).Select(count => (double)count / Words).Chunk(tests.Length)]);
}

// Fit the curve to the average shares, first with the start itself and then with its log odds.
void LeastSquares(double[] tests, double[][] shares)
{
    const int Refits = 200;
    var random = new Philox(1434);
    double[] average = Average(shares);
    double[][] resampled = [.. Repeat(Refits, () => Average([.. Repeat(shares.Length, () => shares[random.NextInt32(shares.Length)])]))];
    (string Fitted, double? Data, double?[] Refits)[] rows =
        [("Start itself", Start(average, 0.9, x => x), [.. resampled.Select(y => Start(y, 0.9, x => x))]),
            ("Log odds of the start", Start(average, 2, LearningModel.Chance), [.. resampled.Select(y => Start(y, 2, LearningModel.Chance))])];
    page.WriteHeading(1, "The start of the same curve by least squares");
    page.WriteTable(rows,
        new("Fitted", row => row.Fitted),
        new("All people", row => row.Data) { Format = "F3" },
        new("Refits", row => row.Refits.Length),
        new("Failed", row => row.Refits.Count(start => start is null)),
        new("Above 1", row => row.Refits.Count(start => start > 1)),
        new("Largest", row => row.Refits.Max()) { Format = "F2" });

    double[] Average(double[][] people) => [.. tests.Select((_, t) => people.Average(person => person[t]))];

    // LevenbergMarquardt has no bounds. Both versions fit the logarithms of b and the rate, so those stay positive.
    // If the solver stops before it converges, its last point is not a fit, so return null.
    double? Start(double[] observed, double first, Func<double, double> toStart)
    {
        var fit = LevenbergMarquardt.Minimize((point, residuals) =>
        {
            for (var t = 0; t < tests.Length; t++)
            {
                var power = Math.Exp(-Math.Exp(point[2]) * Math.Log((Math.Exp(point[1]) * tests[t]) + 1));
                residuals[t] = (toStart(point[0]) * power) - observed[t];
            }
        }, [first, 0, -1], tests.Length);
        return fit.Converged ? toStart(fit.Point.Span[0]) : null;
    }
}

// Someone said "yes" in 60 of 100 trials with a signal, and in 11 of 100 trials without one. Two models can explain it.
void Detection()
{
    Report("Signal detection", SignalDetection(1).Sample(new NutsOptions(1435)));
    Report("Threshold", Threshold().Sample(new NutsOptions(1436)));

    var other = Threshold().Compile().EstimateEvidence(1 << 20, 1437, "identity");
    (double Sd, ModelEvidence Evidence)[] rows =
        [(1, SignalDetection(1).Compile().EstimateEvidence(1 << 20, 1438, "identity")),
            (2, SignalDetection(2).Compile().EstimateEvidence(1 << 20, 1439, "identity"))];
    page.WriteHeading(1, "Signal detection against the threshold model");

    // ProbabilityAgainst throws if the labels differ, and returns null if either estimate failed a check.
    page.WriteTable(rows.Select(row => (row.Sd, row.Evidence, Factor: Math.Exp(row.Evidence.LogEvidence - other.LogEvidence))),
        new("Prior SD of d", row => row.Sd) { Format = "F0" },
        new("Log evidence", row => row.Evidence.LogEvidence) { Format = "F4" },
        new("Threshold", _ => other.LogEvidence) { Format = "F4" },
        new("Bayes factor", row => row.Factor) { Format = "F3" },
        new("Error", row => row.Factor * double.Hypot(row.Evidence.LogEvidenceStandardError, other.LogEvidenceStandardError)) { Format = "F3" },
        new("Probability", row => row.Evidence.ProbabilityAgainst(other, priorProbability: 0.5)) { Format = "F3" });

    // A larger d separates the two kinds of trial better. A larger b means fewer answers of "yes" to both.
    static Model SignalDetection(double sd)
    {
        var model = new Model();
        var d = model.Parameter("d", new Normal(1, sd));
        var b = model.Parameter("b", new Normal(0, 1));
        Answers(model, hit: Phi((d / 2) - b), falseAlarm: Phi((-d / 2) - b));
        return model;
    }

    // The person notices a signal with chance t. Otherwise they guess, and say "yes" with chance g.
    static Model Threshold()
    {
        var model = new Model();
        var t = model.Parameter("t", new Uniform(0, 1));
        var g = model.Parameter("g", new Uniform(0, 1));
        Answers(model, hit: t + ((1 - t) * g), falseAlarm: g);
        return model;
    }

    static void Answers(Model model, Expr hit, Expr falseAlarm)
    {
        model.Observe("hits", new Binomial(hit), Response.Binomial([60], 100));
        model.Observe("falseAlarms", new Binomial(falseAlarm), Response.Binomial([11], 100));
        model.Deterministic("hit rate", hit);
        model.Deterministic("false alarm rate", falseAlarm);

        // EstimateEvidence needs a label for each row. Both models get the same labels, because they have the same data.
        model.IdentifyObservations(new("hits", ["trials with a signal"], "count", "none"));
        model.IdentifyObservations(new("falseAlarms", ["trials without one"], "count", "none"));
    }
}

// How fast does each person learn which of two options pays more often? The better option changes every 20 trials.
void Learning()
{
    const int People = 20, Trials = 60;
    const double Typical = 0.3, Spread = 0.8, Sensitivity = 4;
    var random = new Philox(1440);
    var center = Math.Log(Typical / (1 - Typical));
    double[] trueRate = [.. Repeat(People, () => LearningModel.Chance(center + (Spread * NormalDistribution.Standard.Sample(random))))];
    double[] firstPays = [.. Enumerable.Range(0, Trials).Select(t => t / 20 % 2 == 0 ? 0.8 : 0.2)];
    var model = LearningModel.Build(LearningModel.Play(trueRate, Sensitivity, firstPays, random));
    var fit = model.Sample(new NutsOptions(1441));
    Report("Learning from rewards", fit, "typical", "spread", "sensitivity");

    var rates = fit["rate"].Summaries();
    var held = Enumerable.Range(0, People).Count(i => rates[i].Lower <= trueRate[i] && trueRate[i] <= rates[i].Upper);
    page.WriteLine($"Mean error of the learning rates: {Enumerable.Range(0, People).Average(i => Math.Abs(rates[i].Mean - trueRate[i])):F3}");
    page.WriteLine($"90% intervals that contain the true rate: {held} of {People}");

    // The model calculates the log likelihoods. fit.LogLikelihood returns only those that you have added to the fit.
    var scores = model.LogLikelihood(fit, "tookFirst").Loo().Pointwise;

    // Loo leaves out one choice at a time, but that choice still changes the values behind the person's later choices. Only
    // the last trial has none after it, so score that one.
    PointwiseScore[] last = [.. scores.TakeLast(People)];
    page.WriteLine($"Last choices with an unreliable score: {last.Count(choice => choice.HasWarning)} of {People}");
    page.WriteLine($"Average chance that the model gave to a last choice it had not seen: {Math.Exp(last.Average(choice => choice.Elpd)):F3}");
}

void Report(string heading, Posterior fit, params string[] shown)
{
    page.WriteHeading(1, heading);
    page.WriteLine($"Divergences: {fit.Divergences}");
    page.Write((shown.Length == 0 ? fit : fit.Keep(shown)).Summary());
    page.Write(fit.CheckSampling());
}

static IEnumerable<T> Repeat<T>(int count, Func<T> next) => Enumerable.Range(0, count).Select(_ => next());
