# Reference values for the samples

[`QuickStartTests`](../QuickStartTests.cs) runs the [C#](../../../samples/Axiotypic.Bayesian.Samples.QuickStart/Program.cs)
and [F#](../../../samples/Axiotypic.Bayesian.Samples.QuickStart.FSharp/Program.fs) samples and compares what they print
with `quickstart.json`. The .NET build and tests only read the file, so they do not need NetMC. All the data are made up.

## Origin

The model and the data come from the NetMC sample
[QuickStart](https://github.com/frankbuckley/netmc/blob/8ab0ff35f58d/samples/QuickStart/Program.cs) at commit
`8ab0ff35f58d`. NetMC has another license. Its author
[agreed](https://github.com/axiotypic/axiotypic-dotnet/issues/52) that this repository can use its samples under the MIT
license.

NetMC wrote the file at the same commit, on 24 December 2026, with SDK 11.0.101 on Linux x64. It fitted the model 200
times, with the settings of the sample: four chains, 1,000 warm-up steps, 1,000 draws per chain and a target acceptance
of 0.95. The seeds were 1 to 200. After each fit it predicted the rate of a new group, `newRate`, which the NetMC sample
does not do.

For each row that the sample prints, the file has the mean, the standard deviation, the 5% quantile and the 95% quantile:

- `average` is the average of the 200 runs.
- `error` is the standard deviation between the 200 runs. It is the Monte Carlo error of one run.

In the 200 NetMC runs, the highest R-hat was 1.012, and there was one divergence.

## Bounds

These rules were committed before the first run of the samples here.

- **One run.** A printed number must lie within 5√(1 + 1/200) times `error` of `average`. The 1 is for the error of the
  run here, and assumes that a run here is as precise as a run of NetMC. The 1/200 is for the error of the average. A
  random error this large is rare: less than one in a million for each number, if the errors are normal.
- **R-hat** must be below 1.05.
- **Many runs.** The tests do not do this. To compare more closely, fit the model here with the seeds 1 to 200 too. Each
  average must lie within 5√((a² + b²)/200) of the NetMC average, where a and b are the standard deviations between runs
  in the two libraries.

The bounds for one run can catch a wrong model. NetMC itself falls outside them if the prior scale of the spread is 1.5
instead of 1, or if the prior standard deviation of the average is 0.5 instead of 1.5.

## What more runs showed

These figures came after the bounds, and did not change them.

- **200 seeds here.** All 76 averages agree within 2.5 standard errors of the difference. The bound is 5.
- **1,000 seeds in each library.** Five runs of each fell outside the bounds for one run. The errors are therefore not
  quite normal. Now and then a chain stays in one place for many draws, which often shows as divergences. Of the 1,000
  runs, 28 had a divergence in NetMC and 26 here.

A new platform, or a change to the sampler, can give other draws for seed 1. If the test then fails, look at the
divergences and R-hat, and try other seeds. A wrong result fails for nearly every seed, and a stuck chain for about one
in 200.

## The program

Save this as a sample in NetMC, run it in the Release configuration, and send its output to `quickstart.json`:

```csharp
using System.Text.Json;
using NetMC;
using static NetMC.Functions;

const int Runs = 200;
int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];
var runs = Enumerable.Range(1, Runs).Select(Run).ToArray();
var rows = runs[0].Select((row, i) => new
{
    name = row.Name,
    average = Columns(i).Select(values => Math.Round(values.Average(), 6)),
    error = Columns(i).Select(values => Math.Round(Deviation(values), 6)),
});
Console.WriteLine("[\n  " + string.Join(",\n  ", rows.Select(row => JsonSerializer.Serialize(row))) + "\n]");

ElementSummary[] Run(int seed)
{
    var model = new Model();
    var group = new Dimension("group", trials.Length);
    var average = model.Normal("average", 0, 1.5);
    var spread = model.HalfNormal("spread", 1);
    var deviation = model.Normal("deviation", 0, 1, group);
    var rate = model.Deterministic("rate", Sigmoid(average + (spread * deviation)));
    model.Binomial("successes", trials, rate, observed: successes);
    var fit = model.Sample(draws: 1000, tune: 1000, chains: 4, targetAccept: 0.95, seed: (ulong)seed);

    var next = new Model(fit);
    var newDeviation = next.Normal("newDeviation", 0, 1);
    next.Deterministic("newRate", Sigmoid(next.Fitted("average") + (next.Fitted("spread") * newDeviation)));
    var prediction = next.Update(drawsEach: 1, seed: (ulong)seed);
    Console.Error.WriteLine($"{seed} {fit.Divergences} {fit.Summary().Max(row => row.RHat)}");
    return [.. fit.Summary(), prediction["newRate"].Summary(0)];
}

// The four estimates in row i of the table, each with one value per run.
double[][] Columns(int i) =>
[
    [.. runs.Select(run => run[i].Mean)], [.. runs.Select(run => run[i].StandardDeviation)],
    [.. runs.Select(run => run[i].Lower)], [.. runs.Select(run => run[i].Upper)],
];

double Deviation(double[] values) =>
    Math.Sqrt(values.Sum(value => Math.Pow(value - values.Average(), 2)) / (values.Length - 1));
```
