# Control the sampler

Start with the default settings. The first sections change the target acceptance, explain chains that disagree, choose
where the chains start, keep a record of a run, follow its progress and refit a failed model to simulated data. The next
four use the parts of the No-U-Turn Sampler (NUTS) directly. The last says which random numbers each operation uses.

## Choose a target acceptance

`NutsOptions.TargetAcceptance`, `NutsWarmup.Run` and `NutsWarmup.RunAdaptive` default to **0.9**. This is a target
for adapting the step size. The mean acceptance of the retained draws can differ. At the default 500 warm-up
transitions, diagonal mass adaptation ends after transition 450. The last 50 adjust only the step size.

Start with 0.9 and [check the retained draws](Convergence.md). If a transition diverges, [look at the model
first](Convergence.md#choose-what-to-change-after-a-warning). In our [trial][repairs], 0.99 repaired 8 of 72 centered
hierarchies with divergences, and the noncentered form repaired 71. If the group effects are already noncentered and no
prior has very heavy tails, try 0.95. In 144 fits of a [noncentered model][acceptance-first], it cut the fits with
divergences from 15 to 3. Smaller steps usually cost more gradient evaluations and may hit the depth limit more often.
For a consistently reliable fit, try 0.8 if speed matters. Change just the target for each comparison.

```csharp
var baseline = new NutsOptions(Seed: 412) { TargetAcceptance = 0.9 };
var original = model.Sample(baseline);
var trial = model.Sample(baseline with { TargetAcceptance = 0.95 });
var before = original.CheckSampling();
var after = trial.CheckSampling();
```

Repeat with several seeds, matching the seed, starts, warm-up and draw counts within each pair. Inspect both
`Findings` and `Unavailable`. Look for fewer divergences without new depth, energy, R-hat or ESS warnings.
Compare estimates and tail probabilities against a reference when available, allowing for Monte Carlo error.
Compare bulk and tail ESS per second for the quantities you report on reliable fits.

If chains disagree, tails move substantially or trajectories keep hitting the depth limit, check the model. Center and
scale predictors with very different units. For weakly informed groups, [sample standardized
values](Groups.md#make-the-same-choice-for-any-normal-or-student-t-prior), which the group scale multiplies. In the
[comparison across datasets][acceptance-study], changing to this noncentered form helped more than raising the target.
Even a fit with zero divergences can miss a tail.

Set the target yourself in an analysis that you will repeat. Changing it can change the draws for the same seed. Saved
fits keep their recorded target.

## Find out why chains disagree

A high R-hat says that the chains of a fit disagree. It does not say why, and each reason needs a different repair. Run
longer first. If R-hat stays high, call `CompareChains` on the model. It reads the draws of the fit and does not sample
again.

Here the data settle only the product of `a` and `b`. Both can change sign together without any effect on the fit. Some
chains find two positive values and others find two negative ones.

```csharp
var model = new Model();
var a = model.Parameter("a", new Normal(0, 2));
var b = model.Parameter("b", new Normal(0, 2));
model.Observe("y", new Normal(a * b, 1), [3.8, 4.4, 4.1, 3.6, 4.2, 4.0, 3.9, 4.3]);
var fit = model.Sample(new NutsOptions(2));
var comparison = model.CompareChains(fit);
Console.WriteLine(comparison.Disagreement); // RowsAgree
Console.WriteLine(comparison);              // The measures, their limits and the advice
```

```fsharp
let model = Model()
let a = model.Parameter("a", Normal(0., 2.))
let b = model.Parameter("b", Normal(0., 2.))
let product = a * b
model.Observe("y", Normal(product, 1.), ReadOnlySpan [| 3.8; 4.4; 4.1; 3.6; 4.2; 4.0; 3.9; 4.3 |])
let fit = model.Sample(NutsOptions 2UL)
let comparison = model.CompareChains fit
printfn "%O" comparison.Disagreement // RowsAgree
printfn "%O" comparison              // The measures, their limits and the advice
```

| `Disagreement` | What the measures show | What to do |
| --- | --- | --- |
| `None` | The largest R-hat is at most 1.1 | Read the warnings from `CheckSampling`, whose limit is stricter |
| `RowsAgree` | The chains stayed apart, and they fit every observed row equally well | Run longer first, then see below |
| `Stuck` | At least one chain stayed in a region that is far less probable than another | [Start from better points](#choose-where-the-chains-start), or use a prior that rules the region out |
| `RowsDiffer` | The chains stayed apart, and their regions explain the rows differently | Report each answer, or add what the model leaves out |
| `Unknown` | The measures do not show why, or they conflict | Check for slow movement first. Run longer, or write the model in another form |

**When the rows agree, run longer first.** Chains that move slowly can stay apart for a while. The method checks this.
It compares the two halves of each chain, and gives no reason if more than a quarter of the chains are still moving. The
check can miss slow movement in a short run.

**If they still stay apart, do not assume that the regions mean the same.** Put parts in order or fix a sign only if you
know that this does not change what the model means. `ExpectedRHat` can rule it out. It compares the mean that each
chain expects for each row.

- At 1.05 or above, the chains expect different new data. A fixed sign would discard an answer.
- Below 1.05, the available means show little disagreement. The chains can still disagree about how two measurements
  vary together. Check `Rows` to see which observations have a comparison of means.
- If it is null, no observation has a comparison of means. For example, the model may give only log likelihoods.

**The result holds the numbers behind the name**, so that you can judge a value near a limit.

| Property | Meaning | Limit |
| --- | --- | --- |
| `RHat` | The largest R-hat over all quantities. `Quantity` says which one | 1.1 |
| `LogProbabilities` | The estimated log probability of the region of each chain, relative to the most probable one | ln(1/10,000), about −9.2 |
| `RowRHat` | The largest R-hat over the log likelihoods of the observed rows | 1.05 |
| `ExpectedRHat` | The largest R-hat over the expected values of those rows | 1.05 |

**A probability needs a height and a width.** A narrow region can have a high density and hold little probability. So
the method takes the mean log density of a chain, which is the height, and adds how widely its draws spread in all
directions, which is the width. It treats each region as a normal distribution, so the estimate is rough for other
shapes. Each chain in the estimate needs at least two draws per unconstrained coordinate and variation in every
direction. If either is missing, `LogProbabilities` is empty and the disagreement remains `Unknown`.

`SeparatedQuantity` is a quantity that keeps the chains apart. Without one the result is `Unknown`. `Rows` gives both
R-hats for each named observation. A model that has only `AddLogDensity` has no rows, so the only reason it can get is
`Stuck`. With 4,000 draws, the call took about a second for each 1,000 rows on one computer.

Five cautions apply:

- **Chains that agree can all be wrong.** They can all have missed another answer. No comparison between chains can show
  this.
- **The number of chains in a region does not measure its probability.** It depends on where the chains started. Use
  `LogProbabilities` as a rough guide, and do not add the values of chains in the same region.
- **The name is a hint, not proof.** It has not passed our [tests on other models][chain-test]. It can be wrong when
  chains are slow or a region is far from normal.
- **Look at a chain that was left out.** Its value in `LogProbabilities` is NaN, because its two halves disagree. It can
  be the only chain that found the most probable region.
- **It never drops or reweights a chain.** Neither should you, unless you know why the chain is wrong.

## Choose where the chains start

Each chain starts at its own random point. If the answer lies far from all of these points, a chain can stop in a region
that explains the data badly and never leave it. `CompareChains` then says `Stuck`. If you know roughly what a parameter
must be, give the chains that value.

Suppose 60 people try to recall a list on each of five days. A share `start` of them recall it at once, and the share
then falls at a constant `rate` per day. The counts are invented. On day 0, 51 of 60 people recalled the list, which is
0.85. After a week 22 did, which is fewer than half of the 51. So the share falls by about a tenth per day.

```csharp
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

double[] days = [0, 1, 3, 7, 14];
var model = new Model();
var start = model.Parameter("start", new Uniform(0, 1));
var rate = model.Parameter("rate", new Exponential(1));
model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial([51, 44, 35, 22, 12], 60));

var first = new Dictionary<string, double[]> { ["start"] = [0.85], ["rate"] = [0.1] };
var fit = model.Sample(new NutsOptions(1), [first]);
```

```fsharp
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

let days = [| 0.; 1.; 3.; 7.; 14. |]
let model = Model()
let start = model.Parameter("start", Uniform(0., 1.))
let rate = model.Parameter("rate", Exponential 1.)
let share = start * Exp(-rate * days)
model.Observe("recalled", Binomial share, Response.Binomial([| 51; 44; 35; 22; 12 |], 60))

let first = readOnlyDict [ "start", [| 0.85 |]; "rate", [| 0.1 |] ]
let fit = model.Sample(NutsOptions 1UL, [| first |])
```

**Give each chain its own values if you can.** One set, as here, starts every chain at the same point. R-hat compares
chains that began apart. If they all begin together, it is less able to show that they missed a region. To give each
chain its own set, pass one per chain:

```csharp
var apart = new[] { 0.05, 0.1, 0.15, 0.2 }
    .Select(value => new Dictionary<string, double[]> { ["rate"] = [value] }).ToArray();
var spread = model.Sample(new NutsOptions(1) { Chains = 4 }, apart);
```

```fsharp
let apart = [| for value in [ 0.05; 0.1; 0.15; 0.2 ] -> readOnlyDict [ "rate", [| value |] ] |]
let spread = model.Sample(NutsOptions(1UL, Chains = 4), apart)
```

**Name only the parameters that need a start.** Here the sampler draws `start` at random. If the density is not finite at
a start, the chain keeps your values and draws the others again, up to 100 times. A set that names every parameter gets
one try.

**Write each value as you would read it from the draws.** The library converts it to the scale of the sampler.

| Parameter | Values |
| --- | --- |
| A single number | An array with that number |
| A vector, or one value per group | One value for each element, in the order of its dimension |
| Coefficients | One value for each column of the design, on the scale of the prior |
| Proportions | Shares above 0 that add up to 1, one group after another |

A calculation has no start of its own. Group effects are often calculations. Set the parameters that they come from, which
the `Parameters` of a compiled model list. A name that is not a parameter, a wrong number of values or a value outside the
range of the parameter throws before sampling.

**Use what you know, not a random range.** The library has no setting for a narrower range of random starts. In our
[trial][start-trial], a narrower range repaired the fit of a planet's orbit in one unit of time, and never in two other
units. Values near the answer repaired it in all three.

To keep the starts, use `NutsSampler.SampleRecorded(model.Compile(), options, apart)` and read the first position of each
chain in the [record](#record-starts-and-tuning). The record shows them on the scale of the sampler.

## See what warm-up learned

Before it keeps any draws, each chain tunes itself. It learns two things:

- The **step size** says how far the chain moves in one leapfrog step.
- A **scale** for each coordinate says how widely the coordinate varies. The chain takes longer steps along a wide one.

Every fit keeps both for each chain, with the divergences and depth limit hits of its warm-up. Here one prior is a
hundred times as wide as the other:

```csharp
var model = new Model();
model.Parameter("narrow", new Normal(0, 1));
model.Parameter("wide", new Normal(0, 100));
var compiled = model.Compile();
var fit = compiled.Sample(new NutsOptions(42));
for (var chain = 0; chain < fit.Chains; chain++)
{
    var warm = fit.Warmup(chain)!;
    Console.WriteLine($"Chain {chain}: step size {warm.StepSize:F2}, {warm.Divergences} divergences in warm-up");
    foreach (var parameter in compiled.Parameters)
    {
        for (var i = 0; i < parameter.Length; i++)
        {
            var scale = Math.Sqrt(warm.InverseMass[parameter.Offset + i]);
            Console.WriteLine($"  {parameter.Name}[{i}] has scale {scale:F1}");
        }
    }
}
```

```fsharp
let model = Model()
model.Parameter("narrow", Normal(0., 1.)) |> ignore
model.Parameter("wide", Normal(0., 100.)) |> ignore
let compiled = model.Compile()
let fit = compiled.Sample(NutsOptions 42UL)

for chain in 0 .. fit.Chains - 1 do
    let warm = nonNull (fit.Warmup chain)
    printfn $"Chain {chain}: step size {warm.StepSize:F2}, {warm.Divergences} divergences in warm-up"

    for parameter in compiled.Parameters do
        for i in 0 .. parameter.Length - 1 do
            let scale = sqrt warm.InverseMass[parameter.Offset + i]
            printfn $"  {parameter.Name}[{i}] has scale {scale:F1}"
```

This prints:

```text
Chain 0: step size 0.82, 3 divergences in warm-up
  narrow[0] has scale 1.0
  wide[0] has scale 101.8
Chain 1: step size 0.81, 4 divergences in warm-up
  narrow[0] has scale 0.9
  wide[0] has scale 111.3
Chain 2: step size 0.66, 2 divergences in warm-up
  narrow[0] has scale 1.1
  wide[0] has scale 104.5
Chain 3: step size 0.72, 3 divergences in warm-up
  narrow[0] has scale 1.0
  wide[0] has scale 115.2
```

- **A few divergences in warm-up are normal.** While a chain looks for a good step size, it tries some that are far too
  large. This model has no fault, yet with `Chains = 200` warm-up had at least one divergence in 199 of the chains.
  `CheckSampling` counts only the divergences after warm-up.
- **A scale is close to a standard deviation.** `InverseMass` holds its square, the variance that the chain
  [estimated in its last window](#adapt-the-diagonal-mass-and-run-independent-chains). It applies to the coordinate that
  the sampler moves. For a positive parameter, that is the logarithm. After
  [`SampleWithRepairs`](Convergence.md#let-the-library-try-the-changes), it can be the other form of a declaration.
- **Every scale is 1 if warm-up did not learn them.** This happens with fewer than 20 warm-up steps or with
  `AdaptMass = false`. If `AdaptMass` is true and there are fewer than 20 steps,
  [`CheckSampling` does not pass](Convergence.md#give-warm-up-enough-steps).
- **No limit says which values are bad.** We have not tested one, and `CheckSampling` does not use these numbers.
  Compare the chains with each other. They sample the same model, so one that learned very different values deserves a
  look. Expect some spread: here the largest step size is 1.2 times the smallest.
- **`Warmup` returns null if the draws come from a file without these results.** Package versions up to 0.27.0 did not
  save them. For updated or resampled draws, `Sampler.Warmup(chain)` describes the original fit and leaves out the new
  parameters.

## Record starts and tuning

`Sample` throws if a chain stops with an error, so you get neither draws nor warm-up results. Use
`NutsSampler.SampleRecorded` in `Axiotypic.Statistics.Bayesian.Sampling` to keep the starting points that each chain
tried, and the warm-up results of each chain that got that far. The record contains private unconstrained coordinates,
including rejected points. Store it separately from the posterior.

```csharp
var run = NutsSampler.SampleRecorded(compiled, options);
run.Record.Save(destination);
if (run.Succeeded)
{
    var posterior = run.Sample.ToPosterior();
}
else
{
    Console.Error.WriteLine(run.Failure.Message);
}
```

```fsharp
let run = NutsSampler.SampleRecorded(compiled, options)
run.Record.Save(destination)
let result =
    if run.Succeeded then Ok ((nonNull run.Sample).ToPosterior())
    else Error (nonNull run.Failure)
```

Exactly one of `Sample` and `Failure` is present. The saved flag `run.Record.Succeeded` agrees with `run.Succeeded`.
Success means all chains finished. Check the diagnostics before you use the draws. Cancellation throws without returning
partial draws.

`SamplingRecord.Load(source)` checks each random start against its stream, including rejected points. Chains try their
starts in order. Warm-up can begin only after every chain has a valid start. With mass adaptation off or fewer than
20 warm-up steps, a completed warm-up must report unit mass and no mass updates. Otherwise it must report at least
one update. Loading cannot verify the target or its evaluations. Check the cost of the settings before replaying a
record from someone else.

`record.Replay(compiled)` requires the same target. It checks only the number of coordinates, and another target can have
the same number. For a run of an analysis plan, [`BayesianLogit.Replay`](Analysis-plans.md#replay-a-saved-sampling-record)
checks the target first. The record of such a run has a hash of its rows, its formula and its prior, so the saved file
says `derived` in [`trainingData`](../docs/saved-files.md#training-data).

A replay regenerates random starts so that warm-up continues at the same point in the stream. It copies supplied
positions without drawing any random numbers for them. If you [named only some parameters](#choose-where-the-chains-start),
the record says which coordinates the sampler drew, and a replay draws them again.

Use `first.Streams.Intersect(second.Streams)` on two records to find shared children. Changing the worker limit or the
starting positions leaves the assignment unchanged.

## Follow a recorded fit

Give `NutsSampler.SampleRecorded` a fresh `SamplingProgress` for each run. The call stays synchronous. If your
application needs to stay responsive, queue the call once and read the monitor on a display timer. The overload
requires all five arguments. Pass `null` for random starts and `CancellationToken.None` if you do not need to stop.

Here `starts` is an array of vectors, one per chain. Copy both levels before queuing if the caller may change them
while the job waits. The sampler takes its own copy when the call starts. Keep the compiled model available until
the task ends. A custom target must support concurrent evaluation if several workers can run.

```csharp
var progress = new SamplingProgress(options.Chains);
var owned = Array.ConvertAll(starts, row => (double[])row.Clone());
var work = Task.Run(() => NutsSampler.SampleRecorded(compiled, options, owned, progress, token),
    CancellationToken.None);
var snapshot = progress.Read(); // A display timer can repeat this call.
var run = await work;
```

In an F# task expression:

```fsharp
let progress = SamplingProgress(options.Chains)
let owned = Array.map Array.copy starts
let sample () = NutsSampler.SampleRecorded(compiled, options, owned, progress, token)
let work = Task.Run(sample, CancellationToken.None)
let snapshot = progress.Read() // A display timer can repeat this call.
let! run = work
```

The examples pass the caller's `token` to the sampler. They let the queue start the call even if the caller has
already requested a stop. Otherwise the queue could skip the call and leave the monitor in `Waiting`. To stop,
cancel the source of `token` and await the original task. A target evaluation already in progress can delay the stop.

`snapshot.Chains[i]` gives the latest `Phase`, completed `Warmup` transitions and `Retained` draws for chain `i`.
Chains start in `Waiting`, then report `Warmup`, `Sampling` and `Completed`. They publish in batches. Reads can miss
updates and counts can lag a stop. A count tells you neither whether the chains have converged nor when they will
finish. The monitor keeps no draws or starting positions and stays out of the record and replay.

`snapshot.Status` describes the whole run. It changes from `Waiting` to `Running` during setup. The sampler waits
for all workers before reporting `Completed`, `Failed` or `Canceled`. A rejected start or an exception from the target
returns a failed run. Cancellation throws `OperationCanceledException` with the caller's token. The last counts remain
readable in either case. Reusing the monitor throws `InvalidOperationException`.

## Refit a failed model to simulated data

When a fit fails `CheckSampling`, either the data do not suit the model, or something else is wrong. Data that the model
itself simulates suit it by design. If a fit to simulated data fails too, the model has trouble even without a poor
match.

First run longer. A short run can fail with nothing wrong. The test below shortened the runs of 11 sound models until
about half of the fits failed. With the default 500 warm-up steps and 1,000 draws, the same models failed 7 of 264 fits.

**Use at least two chains.** A fit with [one chain](Convergence.md#explore-with-one-chain) never passes, and neither does
a fit to simulated data with the same settings. If the failed fit had one chain, repeat it with more before you go on.

If the longer fit also fails, take these steps:

1. Fit the same data again with another seed. If this fit passes, chance decided at least one of the two results.
2. Find the chain with the highest mean log density. A stuck chain gives poor values.
3. Take three draws from that chain, spread evenly. A draw is one set of values for the parameters.
4. Simulate one dataset from each draw. Fit the same model to it, with the same settings and the same kind of starts.

Write a function that builds the model from data, because `Observe` stores the data in the model. Here `build` is that
function, `model` is `build(readings)`, and `original` is the failed fit. The name of the observed variable is `y`. In F#,
`optionsFor` is the function that made the options of the failed fit from its seed.

```csharp
var chain = Enumerable.Range(0, original.Chains)
    .MaxBy(c => original.Statistics(c).ToArray().Average(d => d.LogDensity));
for (var i = 1; i <= 3; i++)
{
    var draw = (i * original.DrawsPerChain / 3) - 1;
    var (dataSeed, fitSeed) = (100 + (ulong)i, 200 + (ulong)i);
    var simulated = model.Simulate(original, dataSeed);
    var row = simulated.GetDraw(chain, draw);
    double[] y = [.. Enumerable.Range(0, simulated["y"].ElementCount).Select(e => row["y", e])];
    var check = build(y).Sample(original.Options with { Seed = fitSeed }).CheckSampling();
    Console.WriteLine($"Chain {chain}, draw {draw}, seeds {dataSeed} and {fitSeed}: {check}");
}
```

```fsharp
let logDensity chain = original.Statistics(chain).ToArray() |> Array.averageBy _.LogDensity
let chain = Seq.maxBy logDensity (seq { 0 .. original.Chains - 1 })
for i in 1..3 do
    let draw = i * original.DrawsPerChain / 3 - 1
    let dataSeed, fitSeed = 100UL + uint64 i, 200UL + uint64 i
    let simulated = model.Simulate(original, dataSeed)
    let row = simulated.GetDraw(chain, draw)
    let y = Array.init simulated["y"].ElementCount (fun e -> row["y", e])
    let check = (build y).Sample(optionsFor fitSeed).CheckSampling()
    printfn $"Chain {chain}, draw {draw}, seeds {dataSeed} and {fitSeed}: {check}"
```

Change only the seed. A longer run than the failed fit can pass for that reason alone. If you gave starting points, give
new ones in the same way. If you gave `CheckSampling` limits of your own, give the same ones here. Report the draw, the
seeds and each new check beside the original one. The [C# and F# programs](samples/SimulatedRefits/README.md) do this
for one failure of each kind.

**What the result tells you.** Say that the failure *did not recur* if at least two of the three new fits pass.

- **It came back.** The model has trouble even with data that suit it. Look at its form, its priors and its starting
  points. The data may not suit it either.
- **It did not recur.** This does not show why the first fit failed. Check the fit against the data, for example with
  [predictive checks](Predictions.md#check-each-observed-response).

Never use a fit to simulated data as an answer about the real data.

**How far to trust it.** A [test on published models][refit-test] used 384 failed fits of models that other people
wrote. In 12 of them, all from one more model with another fault, the simulation failed and nothing was refitted. The
table leaves those out.

| Why the original fit failed | Failed fits | Did not recur | And the second fit of the same data also failed |
| --- | --- | --- | --- |
| Unknown. The data were made for another model | 96 of 4 models | 32 | 25 |
| Another fault, in the form, the priors or the starts | 109 of 10 models | 3 | 2 |
| No fault, mostly with a short run | 167 of 11 models | 63 | 35 |

- **A failure that did not recur was about as common in sound models as with data made for another model.** At
  least one of those datasets suits the model. So the recipe cannot show that data are unsuitable. A second failure on
  the same data did not help much.
- **A failure that came back does not clear the data.** It came back in 64 of the 96 fits in the first row. One model
  had trouble with the simulated data every time. Those data keep the original predictors, which may be what does not
  suit it.
- **The library has no method for this.** The recipe missed two of the three marks that we set before the test.

`Simulate` needs each measurement to come from `Observe`. If the model uses `AddLogDensity` for the likelihood, simulate
the data yourself from `original.GetDraw(chain, draw)`. Do the same if earlier outcomes predict later ones, as in a time
series. `Simulate` keeps the real earlier outcomes as predictors. Generate each value from the simulated values before
it.

`Simulate` also simulates every draw of the fit. It throws if a stuck chain has values that cannot give data, such as a
rate that is too large.

## Take a leapfrog step

This section and the next three use the parts of the sampler directly. They are in the namespace
`Axiotypic.Statistics.Bayesian.Sampling`. You need them only to sample a density of your own, or to control each step.
For a model, call [`Model.Sample`](Posterior-draws.md#inspect-named-posterior-draws). It and `NutsOptions` are in
`Axiotypic.Statistics.Bayesian`.

[LeapfrogIntegrator][leapfrog] advances a position and momentum for any [ILogDensity][log-density]. It uses the two half
momentum updates and full position update in
[Neal, MCMC Using Hamiltonian Dynamics, equations 2.28–2.30](https://arxiv.org/abs/1206.1901). The example uses the
compiled [Gaussian regression](src/Axiotypic.Statistics.Bayesian/README.md#compile-gaussian-regression), `target`, with
a diagonal inverse mass. Omitting the second constructor argument gives unit mass.

```csharp
using Axiotypic.Statistics.Bayesian.Sampling;

var integrator = new LeapfrogIntegrator(target, [0.25, 1.0 / 3]);
var start = integrator.CreateState([1, 2], [0.5, -1]);
var endpoint = start.Copy();
bool advanced = integrator.TryStep(endpoint, stepSize: 0.05);
double energyChange = (endpoint.KineticEnergy - start.KineticEnergy) - (endpoint.LogDensity - start.LogDensity);
```

For position q, momentum p and inverse mass W, the Hamiltonian is ½ pᵀ W p − log π(q). The gradient is that of the log
density. The momentum updates therefore add half the signed step times this gradient. Position advances by the full
step times W p using the intermediate momentum. The example estimates the energy change from the two components. The
Hamiltonians can round to the same value at a large offset, and the changes in the components can also round to the same
value. NUTS keeps the rounding error of each Hamiltonian to handle both cases. In a custom target, omit constants large
enough to hide changes in the log density itself.

If a custom target sets the gradient to zero before it loops over the data, use `gradient.Fill(0)`, not
`gradient.Clear()`. Call `Math.Exp` and `Math.Log` directly, not through a delegate made from them. On .NET 11.0.1,
`Clear` or a delegate can slow every such call. With the default JIT settings, a delegate did so even after `Fill(0)`.
The [slow runs](../numerics/Optimization.md#set-the-gradient-to-zero-with-fill) took about five times as long. Models
that you build with `Model` do not need this.

- `CreateState` copies the coordinates and evaluates the initial density and gradient once. Inverse masses must be
  finite and positive. Position, momentum and inverse mass have the target's unconstrained dimension.
- `TryStep` accepts either direction. Each completed step uses one new target evaluation. A non-finite
  proposal returns false and leaves the previous state intact. Invalid arguments and target exceptions
  propagate. During a sampling trajectory, treat `false` as a divergence and stop. Choosing a smaller
  step in response to a failure can break reversibility. Retry only outside the sampling trajectory,
  for example when searching for an initial step size during warm-up.
- State views are borrowed until the next step. Use `Copy()` to retain or branch from an endpoint. Start a new
  trajectory with `endpoint.Copy(newMomentum)` to reuse the position, gradient and log density. Only the kinetic energy
  and Hamiltonian need recalculation. Keep each mutable state on one trajectory. Independent states can share the
  integrator if the target supports concurrent evaluation.

## Build a No-U-Turn trajectory

Use the same integrator for successive [NUTS transitions][trajectory]. The starting state
owns a cached evaluation of the same target. Each `Transition` samples fresh Gaussian
momentum with covariance equal to the mass, then reuses that evaluation.

```csharp
var nuts = new NutsTrajectory(integrator, stepSize: 0.4, maxDepth: 8);
var rng = new Axiotypic.Numerics.RandomNumbers.Philox(17);
var draw = nuts.Transition(start, rng);
var next = nuts.Transition(draw.State, rng);
var position = next.State.Position.ToArray();
```

For a caller that has already drawn the initial momentum, `nuts.Build(start, rng)` uses it directly.
Both methods preserve their input, including on divergence. Keep one generator per independent chain
and advance it across transitions. Use the selected position, log density and gradient together.
The state owns its buffers. Copy a span if its contents must survive later in-place leapfrog steps.

Each doubling chooses a direction and attempts 1, 2, 4, … new steps. Inside each proposed half the
algorithm selects a state in proportion to exp(H₀ − H). When appending a complete half, it replaces
the current selection with probability min(1, new weight / old weight). The computation uses log
weights relative to the initial energy. See [Betancourt, Appendix A.3](https://arxiv.org/abs/1701.02434)
and [Hoffman and Gelman, Algorithm 3](https://jmlr.org/papers/v15/hoffman14a.html).

| Termination | What happens to the selection |
| --- | --- |
| `Turning` | Stop when the displacement from left to right has a nonpositive dot product with either endpoint momentum. Each join is checked end to end, then from each end to the nearest state of the other half. A turn inside the new half discards that half. A turn of the full joined tree retains the completed doubling. |
| `Divergence` | Discard the proposed half on a failed step, non-finite energy change or increase above `maxEnergyIncrease` (default 1000). Stop immediately. |
| `MaximumDepth` | Keep the selection after `maxDepth` complete doublings, at most 2^maxDepth − 1 steps. The default depth is 10. |

We use Hoffman and Gelman's displacement test, but also stop when a dot product is zero and check across each join.
[Stan][stan-turn] also does both, but replaces the displacement with the sum of the momenta at every state on the path,
weighted by the inverse mass. Multiplied by the step size, that weighted sum is close to the displacement plus half a
step at each end. The two rules therefore agree closely when steps are small. With larger steps they can stop at
different points, so step counts can differ from Stan's even at the same step size and mass.

Keep the default energy limit. It detects numerical failure and is measured from the start of each
trajectory, so where a trajectory stops depends on where it starts. At 1000 the effect is negligible.
A limit near one biases the draws, even for a standard normal target.

`Depth` counts incorporated doublings. `LeapfrogSteps` and `MeanAcceptance` include attempts in discarded
subtrees. A path of depth d therefore takes from 2^d − 1 to 2^(d + 1) − 1 steps. It takes the fewest when its last
doubling was kept. The [Stan manual](https://mc-stan.org/docs/2_40/reference-manual/mcmc.html) gives 2^d − 1 as the
most, which leaves out the steps of a discarded doubling.

A failed step contributes zero acceptance and an infinite `MaximumEnergyIncrease`. Warm-up uses the mean acceptance to
adjust the next step size. There is no additional accept/reject draw.

## Adapt the step size during warm-up

For a new chain, start from a finite state and use a fresh generator. Continue that same stream
for sampling. The returned trajectory already uses the **smoothed** step size.

```csharp
var stream = new Axiotypic.Numerics.RandomNumbers.Philox(412);
var warm = NutsWarmup.Run(start, stream, iterations: 500);
double stepSize = warm.Trajectory.StepSize;
var first = warm.Trajectory.Transition(warm.State, stream);
var second = warm.Trajectory.Transition(first.State, stream);
```

[Warm-up][warmup] leaves the caller's state and diagonal mass unchanged. It retains only
the last endpoint and aggregate diagnostics. Exclude that endpoint and all adaptation transitions
from posterior summaries. To skip adaptation entirely, construct a fixed-step trajectory directly.

- Unless you pass `initialStepSize`, draw momentum once and try one leapfrog step of size 1. Double or halve the step
  until acceptance crosses 0.5. Every trial reuses the initial position and momentum. A non-finite proposal triggers a
  smaller step. The search fails if the step leaves the representable range before finding a crossing.
- During warm-up each transition gets fresh momentum. One update uses its `MeanAcceptance`, giving each trajectory
  equal weight regardless of the number of leapfrog steps attempted. Dual averaging uses γ = 0.05, t₀ = 10, κ = 0.75
  and center log(10 ε₀). See [Hoffman and Gelman, Algorithms 4 and 6](https://jmlr.org/papers/v15/hoffman14a.html).
- `InitialStepSize` records the first step size. `Divergences`, `MaximumDepthHits`, `LeapfrogSteps` and `MeanAcceptance`
  cover only the requested warm-up iterations. Inspect these diagnostics and monitor sampling transitions separately. A
  completed warm-up alone cannot establish convergence. Check scaling and the starting point when divergences persist.
  Cancellation takes effect before the next leapfrog step.

## Adapt the diagonal mass and run independent chains

```csharp
var settings = new NutsOptions(Seed: 412)
{
    Chains = 4, Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 2
};
var sample = NutsSampler.Sample(target, settings);
var chain = sample.Chains[0];
double firstCoordinate = chain.Positions[0, 0];
var firstTransition = chain.Diagnostics[0];
var buffer = new double[settings.Chains * settings.Draws * sample.CoordinateCount];
sample.CopyDrawsTo(new System.Numerics.Tensors.TensorSpan<double>(
    buffer, [settings.Chains, settings.Draws, sample.CoordinateCount]));
```

A [chain][sample] owns the retained unconstrained positions. Its read-only tensor view has axes
`[draw, coordinate]`. Use `Parameters` of the compiled model to interpret coordinates, including any transformations.
`CopyDrawsTo` writes a caller-owned `[chain, draw, coordinate]` tensor, including the final axis for a scalar. Every
retained transition has a log density, energy, termination reason, depth, leapfrog count, mean acceptance and maximum
energy increase. Inspect divergences and depth limits separately during warm-up and sampling. These diagnostics
alone cannot establish convergence.

[NutsSampler][sampler] starts each chain at its own random point, so that R-hat can show when chains disagree. It draws
every unconstrained coordinate uniformly between −2 and 2. If the log density or its gradient is not finite there, the
chain tries another point. After 100 tries, sampling stops with an error that names the chain and says which of the two
was not finite. To choose the starting points yourself, [name values on the scale of the
model](#choose-where-the-chains-start), or pass one finite vector per chain as `initialPositions`. Vectors are used
exactly as given. Do so when the posterior lies far outside this range on the unconstrained scale. A compiled model
supports concurrent evaluation. Use a worker limit of one for a custom target that requires serial evaluation. The seed
and chain index determine each Philox stream. One stream per chain supplies its random start, its warm-up and its draws,
in that order. Each chain takes one worker. If the limit is higher than the number of running chains, a compiled model
with many rows shares the other workers between the chains and uses them inside each evaluation. By default the
scheduler decides how many chains run at once, which can be more than the number of processors. The number of processors
then sets how many workers the rows can use. Set a positive limit to cap both. Changing the worker limit preserves chain
ordering and results for a deterministic target on the same runtime and hardware. Pass a cancellation token to stop
between leapfrog steps. A canceled run returns no partial sample. An exception thrown while a chain runs stops the other
chains and arrives inside an `AggregateException`.

During warm-up and sampling, each active chain can reuse up to 16 states between transitions. Each state needs
48 bytes per unconstrained coordinate for numeric buffers. The sampler allocates states as needed and keeps only
whole states whose buffers fit within 16 MiB per chain. At 4,096 coordinates, all 16 fit in 3 MiB. At 32,768
coordinates, ten fit in 15 MiB. Changing the mass matrix starts a fresh set.

The limit applies only to buffers kept for reuse. A trajectory can need extra states while it runs. The model,
stored draws, diagnostics and named outputs also take space. Reducing `MaxDegreeOfParallelism` can reduce temporary
memory use. It leaves the number of stored draws unchanged.

`NutsWarmup.RunAdaptive` exposes the same warm-up on one starting state. It estimates the diagonal
**inverse mass** from the marginal variances of unconstrained positions. A wider coordinate gets a
larger entry. The schedule follows the [Stan warm-up description](https://mc-stan.org/docs/reference-manual/mcmc.html).

- At 150 or more iterations, reserve 75 initial and 50 final transitions for step-size adaptation
  alone. Start with a 25-transition window, double its length and combine the remainder into the
  last window when another doubling would overrun the final buffer. From 151 to 199 iterations this
  gives one window. Stan ends the first after 25 transitions and uses the few that remain as a second.
- From 20 to 149 transitions, reserve 15% initially and 10% at the end, rounding down. Use one
  window in between. Shorter runs keep the initial mass. Use `AdaptMass = false` for fixed unit
  mass throughout the chain driver, or `NutsWarmup.Run` to keep a supplied diagonal mass.
  Stan 2.40.0 plans the same three stages, but with its default settings it never ends the window, so its mass
  stays fixed. Stan's [pull request 3441](https://github.com/stan-dev/stan/pull/3441) describes the fault and a fix.
- Within each window, update the mean and sum of squared deviations online. For a window of n
  positions, shrink each sample variance v to `(n v + 0.005) / (n + 5)` as in
  [Stan's variance adaptation](https://github.com/stan-dev/stan/blob/develop/src/stan/mcmc/var_adaptation.hpp).
  Reset the moments, bracket a new step size and restart dual averaging at the same position.
  The terminal buffer adapts the step size to the final mass. Both stay fixed during sampling.

## Random streams

[InferenceStreams][streams] constructs a fresh Numerics Philox generator for each logical
stream. Record the scheme `philox4x64-10-v1` and the four fields below. Bits are numbered from the
least significant bit. Pack the fields numerically, independent of machine byte order.

| Field | Location | Meaning |
| --- | --- | --- |
| Seed | Bits 0–63 | Unsigned 64-bit user seed |
| Update | Bits 64–95 | Zero for the original fit, then the cumulative update number |
| Operation | Bits 96–127 | Fit 1, update 2, move 3, prior 4, prediction 5, resample 6, update prediction 7, new groups 8, new group observations 9, Gaussian process prediction 10 |
| Stream | Philox child index | Unsigned 32-bit zero-based chain or joint draw index |

A chain's fit stream, operation 1, supplies its random starting point before its warm-up. Each try takes one 64-bit word
u per unconstrained coordinate, in position order, and gives 4(u >> 11)/2⁵³ − 2. A rejected point uses up its words. A
coordinate of a named starting value uses up its word too, so the other parameters start where they would without it. A
chain with a value for every parameter, or with given `initialPositions`, takes no words for a start, so warm-up begins
at the first word. Record the library version, or the commit if you build from source, with the scheme and the seed. The
scheme does not identify the rule for starting points, and a change to that rule changes the draws.

Prior draws and the new parameters of an update take their words in declaration order, then element order. A normal,
half-normal or log-normal element takes one normal value. A `Uniform` element takes one uniform value, redrawing zero.

A beta element takes one gamma value for α and then one for β. A Student t or half-Student t element takes a normal
value and then a gamma value of shape ν/2. An exponential element takes a gamma value of shape one.
An inverse gamma element takes one gamma value of its shape.

Each gamma value uses [Marsaglia and Tsang's method](https://doi.org/10.1145/358407.358414). Every try takes a normal
value and then a uniform one. A shape below 1 takes one more uniform value after the accepted try. A uniform value of 0
is drawn again.

A correlation prior draws one logit per partial correlation in element order. Each logit takes two uniform values per
try and one more for its sign after the accepted try. A continuous outcome uses the same draws per row as its prior.
A beta-binomial outcome takes a beta draw and then a binomial count for each row. A negative binomial outcome with a
positive mean takes a gamma draw and then a Poisson count. A multivariate normal row takes one normal value per
measurement, in column order. A Dirichlet-multinomial row takes one beta-binomial draw for each category except the
last, with the trials that are left. A custom distribution takes the values that its draw function reads.

`ResampleAndMove` gives the recorded sweeps of chain c the child index c of operation 3. Tuning uses the next index,
which is the number of chains. It takes one value to pick its starts, then the values of its transitions.

Global resampling uses child zero of operation 6. For moves, chain c uses child c. `MixPredictions` uses child zero of
operation 6 with update zero, which no resampling uses. Update prediction uses the declaring batch's update number. For
`OutcomeWithNewGroups`, operations 8 and 9 use a separate stream per joint draw, with child index
`chain * drawsPerChain + draw`. Allocate deviations in outcome declaration order, then block order, first occurrence of
the new key and local column order. Matching keys in the same block reuse the original slots. Operation 8 supplies only
new deviations. Operation 9 supplies observation noise for all rows of these outcomes, including fitted keys.

For `PredictGaussianProcess`, operation 10 uses the same joint draw index. Advance the Philox counter by the zero-based
observation declaration index times 2¹²⁸ blocks before drawing the curve and its observation noise. This separates
processes under a common seed and makes predictions independent of call order.

Generate once per stream and pass the generator through successive samples. Creating it again with the
same tuple replays the words from the start. Reject unknown operations and indices outside the unsigned
32-bit range. For exact replay of runs made with NetMC's xoshiro256++ generator, use
[NetMC and its saved-fit examples](https://github.com/frankbuckley/netmc/tree/main/test/NetMC.Tests/Migration).

[repairs]: ../docs/bayesian-diagnosis/README.md#which-change-repairs-a-hierarchy
[start-trial]: ../docs/bayesian-diagnosis/README.md#a-value-or-a-narrower-range
[acceptance-first]: ../notes/performance/nuts-target-acceptance/README.md
[acceptance-study]: ../notes/performance/nuts-target-acceptance/Replication.md
[chain-test]: ../docs/bayesian-diagnosis/README.md#a-test-on-models-from-other-people
[refit-test]: ../docs/bayesian-diagnosis/refit-test/README.md
[leapfrog]: src/Axiotypic.Statistics.Bayesian/Sampling/LeapfrogIntegrator.cs
[log-density]: src/Axiotypic.Statistics.Bayesian/Sampling/ILogDensity.cs
[stan-turn]: https://github.com/stan-dev/stan/blob/v2.40.0/src/stan/mcmc/hmc/nuts/base_nuts.hpp
[trajectory]: src/Axiotypic.Statistics.Bayesian/Sampling/NutsTrajectory.cs
[warmup]: src/Axiotypic.Statistics.Bayesian/Sampling/NutsWarmup.cs
[sample]: src/Axiotypic.Statistics.Bayesian/Sampling/NutsChain.cs
[sampler]: src/Axiotypic.Statistics.Bayesian/Sampling/NutsSampler.cs
[streams]: src/Axiotypic.Statistics.Bayesian/InferenceStreams.cs
