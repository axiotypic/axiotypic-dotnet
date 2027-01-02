# Check convergence and sampling precision

The sampler runs several chains of draws. This guide shows how to tell whether they agree, and how precise an estimate
from them is. Start with `CheckSampling()` after a fit. It checks the retained draws, and whether
[warm-up had enough steps](#give-warm-up-enough-steps). Here `posterior` is the fit from [Inspect named posterior draws](Posterior-draws.md#inspect-named-posterior-draws).

```csharp
var check = posterior.CheckSampling();
Console.WriteLine(check);
```

```fsharp
let check = posterior.CheckSampling()
printfn "%O" check
```

The first line says whether the check passed. A warning follows for each problem and for each check that could not run
or was incomplete, so a missing record does not look like a clean run. With more than 20 problems, the text shows the
first 20 and counts the others. `Findings` and `Unavailable` hold them all. To show them all,
[write the result](Posterior-draws.md#write-results-with-other-options) with `MaxRows` set to `null`.

`Passed` is true only when every check ran and found no problem. **A pass does not prove that the sampler reached
every region.** For example, all the chains can miss the same mode. Use several chains with different starting points. A
fit with [one chain](#explore-with-one-chain) never passes, and neither does one with
[fewer than 20 warm-up steps](#give-warm-up-enough-steps), unless you turn off `AdaptMass`.

A pass also says nothing about what the check did not compare:

- **A `Deterministic` output that you dropped.** After `Keep`, the check cannot read R-hat and ESS for it, and does not
  say so. A parameter that you dropped does prevent a pass.
- **The log density.** The check reads the energy of each chain, but not the R-hat or ESS of the log density. You can
  [calculate them](#check-the-log-density).

| For each | The default check warns when |
| --- | --- |
| Fit | Each chain has [fewer than 20 warm-up steps](#give-warm-up-enough-steps) and `AdaptMass` is on |
| Chain | Any transition diverges or stops at the depth limit |
| Chain | [E-BFMI](#check-that-the-chains-reach-the-edges) is below 0.3 |
| Quantity | Rank-normalized split R-hat is above 1.01 |
| Quantity | Bulk or tail ESS is below 100 times the number of chains, so below 400 for four chains |

R-hat compares the chains with each other, and is near 1 when they agree. The effective sample size (ESS) estimates how
many independent draws would give similar precision. Bulk ESS is for the center of the distribution, and tail ESS for
the ends of an interval.

A finding gives the `Diagnostic`, the `Quantity` or zero-based `Chain`, the `Value`, the `Limit` and `Advice`. A finding
about the number of warm-up steps applies to every chain, so its `Quantity` and `Chain` are both null. Each
element of a vector counts as a quantity, including deterministic outputs. An undefined estimate also gives a finding.
For example, constant energy gives an E-BFMI of `NaN`. The printed text rounds the value, but keeps enough digits to show
which side of the limit it is on. `Value` holds every digit. To change a limit for one call, use
`posterior.CheckSampling(new SamplingCheckOptions(maxRHat: 1.005))` in C# or
`posterior.CheckSampling(SamplingCheckOptions(maxRHat = 1.005))` in F#.

If a fit that did not pass must stop the work, call `ThrowIfFailed()`. It does nothing after a pass. Otherwise it throws
a `SamplingCheckException` with the text above. This suits a program that runs many fits, such as [a simulation of many
studies](samples/StudyPlanning/README.md), where a study without a sound fit counts as missing:

```csharp
posterior.CheckSampling().ThrowIfFailed();
```

```fsharp
posterior.CheckSampling().ThrowIfFailed()
```

Each check that lacks data appears in `Unavailable` with its `Reason`. For example, a NetMC file records divergences
but omits energies and the reason each trajectory stopped. Reloading those draws cannot restore the missing checks.
Check the original fit before an importance update. Weights change the target, and selection by importance loses the
time order of the draws. Both make the checks unavailable.

**Check the fit before you call `Keep`.** If you drop a parameter, R-hat and ESS cannot cover it. If that parameter did
not converge, the draws of the others can be wrong too. `Unavailable` then lists the three measures as incomplete and
names the parameter, so `Passed` is false. `Findings` still has the problems of the variables that remain. This also
holds for draws that you save after `Keep` and load again. You can drop a `Deterministic` output, because the parameters
determine it.

## Cancel a check

A check copies, sorts and ranks the draws of every quantity, so it can take a while on a fit with many of them. To stop
it early, pass a `CancellationToken` after the limits. Use `null` for the default limits. The call still runs on the
calling thread.

```csharp
var usual = posterior.CheckSampling(null, token);
var strict = posterior.CheckSampling(options: new SamplingCheckOptions(maxRHat: 1.005), cancellationToken: token);
```

```fsharp
let usual = posterior.CheckSampling(null, token)
let strict = posterior.CheckSampling(options = SamplingCheckOptions(maxRHat = 1.005), cancellationToken = token)
```

The call reads the token before any work, before it reads the transitions of each chain, before it copies the draws of
each quantity, between the steps of the ranking and before it returns. A step that has started finishes first. The copy
of one quantity is one step, and so is its sort. If the call sees the request, it throws `OperationCanceledException`
with your token. You get no partial findings, and you can check the same fit again. Without a request, the findings are
the same as those of a call without a token.

The first check that finishes keeps the R-hat and effective sample sizes of the fit, so a later one is quick. A check that
stops early keeps none of them. Checks of the same fit at the same time do not wait for each other, so stopping one does
not affect the others.

## Explore with one chain

With one chain, R-hat compares the two halves of that chain. This can show drift, but not whether a chain from another
start would agree. `Unavailable` then lists R-hat as incomplete, so `Passed` is false. No limit in
`SamplingCheckOptions` changes this. Two chains are enough to compare starts, and four are better. Four is the default.

For example, a posterior with equal peaks at -10 and 10 has a mean of 0. We [fitted it][one-chain-trial] with one chain
and 20 seeds. Each chain stayed at one peak, so its mean was about -10 or 10. In 18 of the 20 fits, the two halves agreed
and nothing else was wrong. With four chains, 16 of 20 fits found both peaks and failed. In the other four, all the
chains had found the same peak. More chains make this less likely, but cannot rule it out.

One chain still helps while you build a model. `Findings` has every problem that it shows, such as divergences, drift or
few effective draws. An R-hat in `Findings` is then called `one-chain rank R-hat`. To find out whether only the comparison
between chains is missing:

```csharp
var draft = model.Sample(new NutsOptions(42) { Chains = 1 }).CheckSampling();
var cleanSoFar = draft.Findings.Count == 0
    && draft.Unavailable.All(missing => missing.Diagnostic == SamplingDiagnostic.RankNormalizedRHat);
```

```fsharp
let draft = model.Sample(NutsOptions(42UL, Chains = 1)).CheckSampling()

let cleanSoFar =
    draft.Findings.Count = 0
    && draft.Unavailable
       |> Seq.forall (fun missing -> missing.Diagnostic = SamplingDiagnostic.RankNormalizedRHat)
```

Up to version 0.27, `Passed` gave this answer for one chain. Run several chains before you report a result.

**Work that needs a pass needs at least two chains.** Each of these uses `Passed`, and with one chain it gives no result:

- [Refits, cross-validation, influence and forecasts](Held-out-data.md). Each fit ends as `CheckFailed`, and the
  printed report says why. `Influence` throws if the full fit has one chain.
- [Comparisons of studies, and of models in analysis plans](Analysis-plans.md). The estimates of each study remain.

## Give warm-up enough steps

Before it keeps any draws, each chain [learns a scale for each parameter](Sampling.md#see-what-warm-up-learned). With
fewer than 20 warm-up steps it cannot, so it uses the same scale for all of them. If the parameters vary by very
different amounts, the chain then moves too slowly along the widest. The other checks can miss this, so the number of
steps is a finding of its own, and `Passed` is false. No limit in `SamplingCheckOptions` changes this.

```csharp
var brief = model.Sample(new NutsOptions(42) { Warmup = 19 }).CheckSampling();
var tooShort = brief.Findings.Any(finding => finding.Diagnostic == SamplingDiagnostic.WarmupSteps);
```

```fsharp
let brief = model.Sample(NutsOptions(42UL, Warmup = 19)).CheckSampling()

let tooShort =
    brief.Findings
    |> Seq.exists (fun finding -> finding.Diagnostic = SamplingDiagnostic.WarmupSteps)
```

The printed check then has this warning:

```text
Warning: Each chain: warm-up steps 19 (minimum 20). With so few steps, the sampler cannot learn a scale for each parameter and uses the same one for all. Raise Warmup, preferably to its default of 500. If you want equal scales, set AdaptMass to false.
```

We [fitted a model][short-warm-up] of two independent normal parameters, with standard deviations of 1 and 100. Each
row is 200 fits with different seeds. A fit is inaccurate if its mean, its 95th percentile or its upper tail misses a
[tolerance][rhat-study] for either parameter. An error equal to the tolerance is accurate. The program in the issue
counts one such fit as inaccurate in each of the last three rows, because it rounds the error up.

| Warm-up steps | Fits that passed the other checks | Inaccurate fits among them |
| ---: | ---: | ---: |
| 5 | 44 | 22 |
| 19 | 41 | 18 |
| 20 | 59 | 6 |
| 50 | 200 | 14 |
| 100 | 200 | 5 |
| 500 | 200 | 3 |

**Twenty steps avoid the finding, but they are not enough for most work.** With 20, the other checks failed 141 of the 200
fits. Keep the default of 500 unless you have tested a shorter warm-up on your model.

**If you want equal scales, set `AdaptMass` to false.** For fewer than 20 steps this gives exactly the same draws, without
the finding. It suits parameters that vary by similar amounts. Warm-up still tunes the step size, and a few steps can leave
it far from its best value. No finding says so directly.

Up to version 0.27, the check did not look at warm-up, so such a fit could pass. Work that needs a pass now gives no
result for it, as [with one chain](#explore-with-one-chain). Draws that you saved with an earlier version get the finding
too, because the file holds the settings. A [NetMC file](Move-from-NetMC.md#import-a-fit-from-netmc) does not give the
number of steps, so the check says nothing about them.

## Choose what to change after a warning

`Advice` depends on the diagnostic and never looks at your model. It names a change that repaired fits with that warning
in our [trial][trial], and then the next one to try.

| Warning | Try first | If that does not apply or help |
| --- | --- | --- |
| Too few warm-up steps | Raise `Warmup`, preferably to 500 | Set `AdaptMass` to false if [you want equal scales](#give-warm-up-enough-steps) |
| Divergences | Group effects in noncentered form, or lighter tails for a prior such as the Cauchy | Raise the [target acceptance](Sampling.md#choose-a-target-acceptance) |
| Low E-BFMI | The same two changes | [See what else can cause it](#check-that-the-chains-reach-the-edges) |
| Depth limit hits | Center a predictor that is far from zero, or merge parameters that the data cannot tell apart | Raise `MaxDepth` |
| High R-hat | Run longer | [Compare the chains](Sampling.md#find-out-why-chains-disagree) and [their starting points](Sampling.md#choose-where-the-chains-start) |
| Low ESS | Run longer | The other form of group effects |

Change one thing at a time. Start with the warm-up if it has a warning, because it can cause the others. For divergences
and depth limit hits, look at the model before you raise a setting. Running longer comes first for R-hat and ESS because
it needs no change to the model. It repaired all 8 runs that were too short, but none of 22 with another fault.

**The warning shows which form of group effects to try.** The *centered* form samples the mean of each group. The
*noncentered* form samples standard normal values, and a scale turns them into deviations. Both have the same posterior.
[`GroupEffects`](Groups.md#choose-what-the-sampler-moves) offers both, and uses the noncentered form by default.
[`Parameter`](Groups.md#make-the-same-choice-for-any-normal-or-student-t-prior) offers both for a normal or Student t
prior, and uses the centered form by default. We [fitted both forms][repairs] to simulated groups, and tried five
changes on each fit that failed. The table counts the fits that then passed.

| Fit that failed | Fits | Another seed | Target 0.95 | Target 0.99 | Four times longer | Other form |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Centered, with divergences | 72 | 3 | 7 | 8 | 4 | 71 |
| Noncentered, with only R-hat or ESS warnings | 61 | 5 | 5 | 6 | 43 | 61 |
| Noncentered, with only divergences | 4 | 4 | 4 | 4 | 3 | 0 |

These are all normal models with one level of groups, so treat the table as a guide. The last row is too small to rank
the changes. Another seed can hide a few divergences without solving their cause, so raise the target acceptance instead.

A [later test][rule-test] added Student t effects and success counts. The other form passed for 99 of 113 centered fits
with divergences, and for 103 of 108 noncentered fits with only R-hat or ESS warnings.

**Slopes with an estimated scale need the target too.** [`Coefficients`](Priors.md#estimate-the-scale-of-several-slopes)
offers both forms. In a [test on slopes][slope-test], 65 noncentered fits had divergences. A target of 0.99 repaired 59,
another seed 21 and the centered form 19.

**Centering a predictor changes the intercept.** Take the predictor minus its mean. The intercept is then the expected
response at the mean, so give it a prior for that value. With the year as a predictor, this repaired 8 of 8 fits.
[Raising the depth limit][depth-limit] from 10 to 12 repaired 6 of the 8. It took 1,030 steps for each draw, against 6
after centering.

**Merging parameters changes the model.** If the data fix only the sum of two parameters, use one parameter for the sum.
If two predictors are nearly equal, keep one. Decide this from what the parameters mean, and not from the warning alone.

## Let the library try the changes

`SampleWithRepairs` fits a model and checks the fit. While a fit fails, it fits again with one change that suits the
warnings. It changes only the sampler's settings and the form in which the sampler moves values. **It never changes the
model.** A change of a prior, a likelihood or the data would give another posterior, so that decision stays with you.

Here eight sites each report an effect and its standard error. The errors are large, and the model declares the form that
suits such weak data badly:

```csharp
double[] effects = [12, 7, -2, 5, 1, 3, 9, 6];
double[] errors = [9, 7, 10, 8, 6, 8, 7, 11];

var model = new Model();
var mean = model.Parameter("mean", new Normal(0, 5));
var spread = model.Parameter("spread", new HalfNormal(5));
var site = model.Parameter("site", new Normal(mean, spread), new Dimension("site", 8));
model.Observe("effect", new Normal(site, Expr.Constant(errors)), effects);

var repaired = model.SampleWithRepairs(new NutsOptions(1));
Console.WriteLine(repaired);
```

```fsharp
let effects = [| 12.; 7.; -2.; 5.; 1.; 3.; 9.; 6. |]
let errors = [| 9.; 7.; 10.; 8.; 6.; 8.; 7.; 11. |]

let model =
    bayes {
        let! mean = parameter "mean" (normal 0. 5.)
        let! spread = parameter "spread" (halfNormal 5.)
        let! site = parameterOn "site" (Dimension("site", 8)) (normal mean spread)
        do! observeValues "effect" (normal site (Expr.Constant errors)) effects
    }
    |> build

let repaired = model.SampleWithRepairs(NutsOptions 1UL)
printfn "%O" repaired
```

```text
Fit 2 passed every check.

Fit  Change                             Warnings                                             Lowest ESS  Leapfrog steps
---  ---------------------------------  ---------------------------------------------------  ----------  --------------
  1  none                               divergences, rank R-hat, bulk ESS, tail ESS, E-BFMI          68         200,320
  2  site as Standardized (from fit 1)  none                                                       1647          71,342

To start from this fit next time, declare site with ParameterCoordinates.Standardized.
```

`repaired.Fit` is the fit that passed. Its draws have the names and values of the model that you declared, whatever form
the sampler used. `repaired.Attempts` records every fit, and `ThrowIfFailed()` stops a program that needs a pass.

**Read `Passed` before you use the fit.** `Outcome` says how the series ended:

| `Outcome` | Meaning | `Passed` |
| --- | --- | --- |
| `Passed` | A fit passed every check | Yes |
| `NoChangeLeft` | No allowed change is left that suits the warnings | No |
| `LimitReached` | The series reached a limit on fits or work | No |
| `RegionMissed` | A fit passed, but a chain of an earlier fit found a region that it never reached | No |

The last three are normal results. They mean that the model needs your attention, so start with [the changes
above](#choose-what-to-change-after-a-warning). `Fit` is then the one that came closest, or the one that missed the
region. It can help you to find the cause. Do not report it.

**The warnings decide the order of the changes:**

1. If warm-up had too few steps, use 500.
2. Use the other form. If the model has several such declarations, change those whose form does not suit how closely the
   data fix the values. If it has one, and standardized values caused divergences, step 3 comes first unless the data fix
   the values closely.
3. For divergences or a low E-BFMI, raise the target acceptance to 0.99.
4. For depth limit hits alone, raise `MaxDepth` to 12.
5. For a high R-hat or a low ESS alone, run four times longer. If the chains stay in separate places, this step is left
   out, because more draws could hide that.
6. Use the other form for one declaration at a time.

Two repairs can need each other. So a change that helps stays, even if the fit still fails. It helps if it clears a
warning and adds none, or if the warnings show no clear gain and the ESS per leapfrog step rises. Every fit has the same
seed, so no fit passes because of another seed alone.

**Set the limits before you see a result.** `RepairPolicy` says which changes are allowed, how many fits may run and how
much work they may do. By default, there are at most six fits. The later ones together may use ten times as many leapfrog
steps as the first. If the first fit is shorter than the default, its work is scaled up to the default length:

```csharp
var policy = new RepairPolicy { AllowSettings = false, MaxAttempts = 3, MaxRelativeWork = 4 };
var repaired = model.SampleWithRepairs(new NutsOptions(1), policy);
```

```fsharp
let policy = RepairPolicy(AllowSettings = false, MaxAttempts = 3, MaxRelativeWork = 4.)
let repaired = model.SampleWithRepairs(NutsOptions 1UL, policy)
```

We [tested this][repair-test] on 800 simulated hierarchies and regressions with many slopes. Half of them started in each
form. The first fit failed for 268, and 263 of those ended in a pass. The later fits usually took less work than the
first. Eight other kinds of fault need a change of the model. They ended without a pass in 75 of 77 series.

**A series of repairs can still mislead you:**

- **All the chains can miss a region.** The checks compare chains with each other, so they pass if every chain misses the
  same region. An ordinary fit has this limit too. Take two equal peaks where each chain finds one of them at random. Four
  chains all find the same one in 1 of 8 fits, and eight chains in 1 of 128. Use more chains if you expect separate
  regions.
- **A later fit can lose a region that an earlier chain had found.** The library compares the fit that passes with the earlier
  chains, one value at a time. It cannot see a region that lies inside the range of the fit for every value. Take a
  posterior with two rings, one inside the other. A fit that stays on the outer ring covers the whole range of both
  values, so the series passes. If the first fit had a high R-hat, compare its chains before you trust the pass. `Sample`
  with the same options gives its draws again.
- **`RegionMissed` can be a false alarm.** A chain that spent part of its time far from the posterior looks like one that
  found a region. This is most likely if the model declares standardized values and the data are extremely precise.
  Compare the chains before you decide.
- **Several tries raise the chance of a pass.** Report the series with the result. `ToString()` gives a table that you
  can keep.
- **A form that you wrote yourself stays as it is.** The library cannot see that `mean + scale * z` has another form. Use
  [`GroupEffects`](Groups.md#choose-what-the-sampler-moves) or
  [`ParameterCoordinates`](Groups.md#make-the-same-choice-for-any-normal-or-student-t-prior) instead.
- **A pass says nothing about the model.** A wrong model can sample well. [Compare its predictions with the
  data](Predictions.md#check-a-statistic-within-and-across-groups).

If you fit the model again, declare it as the report says. The first fit can then pass at once.

## How often good chains raise a warning

Rank R-hat compares variation between half chains with variation within them. It checks the ranks of both the draws
and their distances from the median, so a difference in location or spread can raise a warning. A value above 1.01
calls for investigation. It does not say how far your estimate is from the truth.

If R-hat is the only warning, **run longer first** with several independent starts. Compare chain ranks, estimates
and tail probabilities before and after. If disagreement persists, call [CompareChains][compare-chains], which can help
to say why. Then check the starts, scales and parameterization. Divergences, depth hits and low E-BFMI
[need other changes](#choose-what-to-change-after-a-warning). Even chains that agree can miss the same mode.
Use bulk and tail ESS and Monte Carlo error to assess precision. With more chains the minimum ESS also rises.

Each additional quantity gives another chance to warn. In a [simulation with 1,000 normal quantities][rhat-study],
R-hat warned in 12 of 12 runs with independent quantities and 1 of 12 with correlation 0.9. These small counts
illustrate how dependence matters. They cannot predict the warning rate for your model.

**Keep the [default of 1.01][rhat-decision] for routine use.** Among [256 NUTS controls][rhat-study], raising
the limit to 1.02 cleared warnings on six accurate fits. It also let five more inaccurate fits pass all checks.

A tighter limit can help when small differences between chains matter. For an exploratory comparison, a second check
at 1.02 shows which larger discrepancies remain. Choose a limit in advance, justify it against the precision you need
and keep the default findings visible.

```csharp
var sensitivity = posterior.CheckSampling(new SamplingCheckOptions(maxRHat: 1.02));
```

```fsharp
let sensitivity = posterior.CheckSampling(SamplingCheckOptions(maxRHat = 1.02))
```

The [seeded simulation](samples/SamplingWarnings.cs)
starts four chains of 1,000 draws in the standard normal distribution. Each draw has correlation `r` with the previous
one in a Gaussian AR(1) process. The first column is the approximate ESS of the mean, `4000 × (1 − r) / (1 + r)`.
The first row uses independent draws. The last reaches the default minimum ESS.

| Mean ESS | Warnings in 20,000 trials | 1 quantity | Any of 100 | Any of 1,000 |
| ---: | ---: | ---: | ---: | ---: |
| 4,000 | 0 | 0% | 0% | 0% |
| 1,333 | 12 | 0.060% | 5.83% | 45.13% |
| 1,000 | 184 | 0.920% | 60.32% | 99.99% |
| 706 | 1,119 | 5.595% | 99.68% | >99.99% |
| 444 | 7,610 | 38.050% | >99.99% | >99.99% |
| 400 | 11,919 | 59.595% | >99.99% | >99.99% |

Each trial counts once if rank R-hat, bulk ESS or tail ESS warns. The simulation has no NUTS transitions or energies.
For a measured rate `p`, the chance of at least one warning among `m` independent quantities is estimated by
`1 − (1 − p)^m`. Zero means none observed. Rare warnings are hard to estimate, and quantities in a model often move
together. The last two columns illustrate the effect of checking many quantities under independence.

Run the simulation from the repository root.

```shell
dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release --
```

## Match a prediction to its transition

Choose one scalar from `fit.Quantities` or the expected responses computed from that exact fit. Here `y` is
the response in the [four-site example](samples/Troubleshooting).
Inspect all divergent transitions, then look up a draw by its zero-based chain and draw indices.

```csharp
var predictions = model.PredictExpectedResponse(fit);
var first = predictions.Quantities.First(q => q.Variable.Name == "y");
var trace = fit.Trace(first);
foreach (var row in trace.Rows.Where(r => r.Diverged))
{
    Console.WriteLine($"{row.Chain} {row.Draw} {row.Value} {row.LogDensity} {row.LeapfrogSteps}");
}
var initial = trace[0, 0];
var precise = first.Variable.Summary(first.Element).MeetsMeanTolerance(0.03);
```

```fsharp
let predictions = model.PredictExpectedResponse fit
let first = predictions.Quantities |> Seq.find (fun q -> q.Variable.Name = "y")
let trace = fit.Trace first
for row in trace.Rows |> Seq.filter _.Diverged do
    printfn "%d %d %g %g %d" row.Chain row.Draw row.Value row.LogDensity row.LeapfrogSteps
let initial = trace[0, 0]
let precise = first.Variable.Summary(first.Element).MeetsMeanTolerance 0.03
```

`trace[0, 0]` is the first **retained** value. For a native fit, each row uses the corresponding
`fit.Statistics(chain)[draw]`, including energy, depth and termination. Keep [starts](Sampling.md#record-starts-and-tuning)
separate. A NetMC import has a divergence flag but lacks energy and termination. Those fields are null.
The missing checks appear in `trace.Check.Unavailable` and prevent a pass.

`trace.Check` checks the whole fit and the chosen prediction. Its findings identify a chain or a quantity.
Use the row's `Diverged` flag to locate a particular transition. Equal seeds, names and dimensions cannot
establish identity. Select from the same fit object, even after `Keep` or a reload. Use the original fit
before reweighting or importance selection. Simulated observations add noise to the expected response and
are excluded. Expected responses for new groups still depend on their group seed.

The check runs when you first read `trace.Check`, so a loop that reads only the rows of each quantity does not pay for
it. The fit keeps its R-hat and effective sample sizes after the first check. Tracing or plotting its other quantities
then reuses them, even with other limits. The [timings](benchmarks/TraceChecks/README.md) show the effect.

Set the tolerance for the Monte Carlo standard error of a mean in the quantity's own units. A missing
error cannot meet it. Meeting it says nothing about sampling warnings or predictive fit.

## Check the precision of a reported statistic

Suppose six of nine tosses of a globe landed on water. In the [Globe sample][precision-globe] the probability of
water is `p`. To report the posterior probability that water covers more than half the globe, set an absolute
Monte Carlo error tolerance of one percentage point before fitting.

```csharp
var pDraws = fit["p"];
var aboveHalf = pDraws.ProbabilityPrecision(draw => draw > 0.5);
var median = pDraws.QuantilePrecision(0.5);
var upper = pDraws.QuantilePrecision(0.95);
var spread = pDraws.StandardDeviationPrecision();
var preciseEnough = aboveHalf.MeetsTolerance(0.01);
```

```fsharp
let pDraws = fit["p"]
let aboveHalf = pDraws.ProbabilityPrecision(fun draw -> draw > 0.5)
let median = pDraws.QuantilePrecision 0.5
let upper = pDraws.QuantilePrecision 0.95
let spread = pDraws.StandardDeviationPrecision()
let preciseEnough = aboveHalf.MeetsTolerance 0.01
```

Each result gives the `Estimate`, its `MonteCarloStandardError` (MCSE) and its own `EffectiveSampleSize` (ESS).
For example, `spread.Estimate` describes posterior variation in the water probability. Its MCSE estimates how
much that **standard deviation** would vary across separate runs. The summary table still gives MCSE for the mean.

A quantity from `fit.GetQuantity` has the same methods, and they apply to its own element. The
[Precision sample][precision-sample] checks each number against a tolerance in its own units. A probability can
meet its tolerance while an interval endpoint from the same fit needs a longer run.

```csharp
var selected = fit.GetQuantity("p");
var enough = selected.QuantilePrecision(0.95).MeetsTolerance(0.01);
```

```fsharp
let selected = fit.GetQuantity "p"
let enough = selected.QuantilePrecision(0.95).MeetsTolerance 0.01
```

| Statistic | Values used to estimate ESS | How to read the error |
| --- | --- | --- |
| Probability | One for each draw satisfying the predicate, zero otherwise | Standard deviation of the indicators divided by the square root of their ESS |
| Quantile | One at or below the estimated quantile, zero above | Half the distance between nearby order statistics in the units of the variable |
| Standard deviation | Squared deviations from the pooled mean | Approximate the error of the square root using the slope at the estimated variance |

The calculations split each ordered chain in half for ESS, omitting the middle draw of an odd chain. The point
estimate uses every draw. For a quantile at probability `q`, find the quantiles of Beta(1 + ESS × q, 1 + ESS × (1 − q))
at 0.1586553 and 0.8413447. Convert them to ranks among all draws and round outward.
This local approximation assumes a continuous distribution near the quantile.

Check `Failure` for an unavailable result. The error and ESS are then NaN and `MeetsTolerance` returns false.
Use at least two unweighted chains with twelve or more draws each. Reweighting and selecting particles are
unsupported. For an event, require five observed and five effective occurrences of each outcome. For a quantile,
require the same minimum expected counts in each tail and enough distinct values to resolve the interval.
Zero observed events or a flat stretch of tied values can hide uncertainty.

The [repeated-fit check][precision-check] compares these errors with the spread across fits. Divide that spread by
the square root of the number of fits only for their average. A product of two posteriors needs a separate error
calculation.

## Inspect one quantity

```csharp
var values = new double[posterior.TotalDraws];
var chains = new System.Numerics.Tensors.TensorSpan<double>(
    values, [posterior.Chains, posterior.DrawsPerChain]);
coefficients.CopyDrawsTo(1, chains);
var (rHat, ess) = ChainDiagnostics.Evaluate(chains);
var (rankRHat, bulkEss, tailEss) = ChainDiagnostics.EvaluateRanks(chains);
```

[ChainDiagnostics][chain-diagnostics] takes one scalar quantity across chains. A single chain's `[draw, element]`
view has a different meaning. The methods accept strided `[chain, draw]` views. `ClassicSplitRHat` and
`MeanEffectiveSampleSize` also accept equal-length arrays. Unweighted summaries use sample standard deviation,
linearly interpolated equal-tailed bounds (90% by default) and Monte Carlo standard error of the mean.

`Evaluate` works on the original scale of the draws. It splits each chain in two, omitting the central draw for odd
lengths. Split R-hat compares pooled and within-chain variation. The
[ESS calculation](https://mc-stan.org/docs/2_40/reference-manual/analysis.html#estimation-of-effective-sample-size) uses
paired autocorrelations with Geyer's initial monotone sequence. It stops at the first pair whose sum is zero or negative.
If the autocorrelation at that pair's even lag is positive, it counts once. `ess_mean` in R's `posterior` also stops a
few lags before the end of each half chain, so the two can differ when chains are short or mix slowly. Anticorrelation
can give ESS above the draw count. The cap is N log₁₀ N for N draws after splitting. With weights,
`MeanEffectiveSampleSize` estimates precision for a self-normalized weighted mean using
[Owen's importance sampling analysis](https://artowen.su.domains/mc/), section 9.2. Equal positive weights give the
ordinary split estimate when each chain has at least four draws.

Fewer than four draws per chain, non-finite draws or no variation give undefined unweighted diagnostics. If each half
is constant but the halves disagree, split R-hat is infinite. A single split chain can show drift but cannot demonstrate
agreement between independent starts, so [`CheckSampling` does not pass it](#explore-with-one-chain). Check divergences,
depth limits and several parameters together.

[Rank diagnostics][rank-diagnostics] follow [Vehtari et al. (2021)](https://doi.org/10.1214/20-BA1221).
Use `EvaluateRanks` for all three together, or request each by name. They also appear
on each unweighted chain summary. Weighted draws and particles resampled across chains report
`NaN` for all three. After [resampling and moving](Updates.md#compare-chains-after-moves) or
[importing moved draws](Move-from-NetMC.md#import-a-fit-from-netmc), rank-normalized R-hat is available
if the chains stayed separate. The Monte Carlo standard error of the mean uses mean ESS.

- `RankNormalizedRHat` takes the larger split R-hat from normal scores of the draws and of absolute deviations from the
  pooled median. The second part, called folding, helps detect differences in scale even when chain means agree. In the
  [unequal-spread test][unequal-spread], every half-chain has mean zero. The classic split R-hat is 0.99, and the
  rank-normalized one is 1.87.
- `BulkEffectiveSampleSize` uses the normal scores of the split draws.
- `TailEffectiveSampleSize` takes the smaller ESS for draws at or below the pooled 5th percentile and at or above the
  95th percentile. If one tail indicator is constant, only the other contributes. R's `posterior` 1.8.1 returns `NA`
  then.

The median and quantiles use every draw. Ranks use the retained halves, with ties assigned their average rank.
Both ESS estimates require at least six draws per chain and use the finite-sample autocorrelation truncation of
R's [posterior](https://mc-stan.org/posterior/reference/ess_bulk.html) package. When all folded scores coincide,
`RankNormalizedRHat` uses the unfolded scores alone. This differs from R's `posterior` 1.8.1, which returns `NA`
in this case. It preserves evidence of disagreement for balanced binary outcomes, including infinite R-hat for
chains stuck at different constants. If all retained draws are identical, R-hat is `NaN`. Check that R-hat is finite
before using any convergence threshold.

### Check the log density

The Stan manual calls it [a mistake][stan-global] to say that chains converged if their log density did not. `Statistics`
holds the log density of each retained draw:

```csharp
var logDensities = Enumerable.Range(0, posterior.Chains)
    .Select(chain => Array.ConvertAll(posterior.Statistics(chain).ToArray(), draw => draw.LogDensity))
    .ToArray();
var logDensityRanks = ChainDiagnostics.EvaluateRanks(logDensities);
```

```fsharp
let logDensities =
    Array.init posterior.Chains (fun chain -> posterior.Statistics(chain).ToArray() |> Array.map _.LogDensity)

let logDensityRanks = ChainDiagnostics.EvaluateRanks logDensities
```

Compare the R-hat and both sample sizes with the limits for a quantity in the
[first table](#check-convergence-and-sampling-precision).

**If you need a quantity that depends on many values together, name it as a `Deterministic` output.** Examples are a
total or a sum of squares. The default check then covers it. In [a study of the log density][log-density-study], it
warned on 3 of 4,264 fits of sound models that passed the default check. It warned often in a model where 50 values
shared a scale that had no name. With the sum of squares as an output, the default check gave that warning itself. It
also warned on a third of the passing fits of a model with very long tails, but those were no less accurate than the
others.

## Check that the chains reach the edges

R-hat and the effective sample sizes can look good when the chains rarely visit the edges of a posterior. The energy
shows this problem. NUTS gives each draw a random push. The energy of a draw is the kinetic energy of that push, at the
selected state, minus the log density. If the energy changes little from one draw to the next compared with how much it
varies overall, the chain reaches the edges slowly.

`Ebfmi` gives the energy-based fraction of missing information (E-BFMI) of one chain:

```csharp
for (var chain = 0; chain < posterior.Chains; chain++)
{
    Console.WriteLine($"Chain {chain}: E-BFMI = {posterior.Ebfmi(chain):F2}");
}
```

It is the sum of squared changes in energy between consecutive draws, divided by the sum of squared distances from the
mean energy. The method is from [Betancourt (2016)](https://arxiv.org/abs/1604.00695). Independent normal parameters give
about 1. Following the rule of thumb from [ArviZ](https://python.arviz.org/), `CheckSampling()` warns by default if
E-BFMI is below 0.3. With only one draw the check is unavailable. With constant energy it reports an undefined value.
In both cases `Ebfmi(chain)` returns `NaN`.

If a value is low:

- **Look for normal effects that share a scale.** For effects with a `Normal(mu, scale)` prior, try drawing `z` from a
  standard normal and using `mu + scale * z`. The prior stays the same. The example in
  [Compose a varying intercept](Groups.md#compose-a-varying-intercept) uses `mu = 0`. `GroupEffects` already works this
  way.
- **Look for very long tails.** If a prior allows values that make no sense, choose one with shorter tails, such as a
  normal or half-normal prior.
- **Use more warm-up** if the [step size or the scales][learned] had too little time to adapt. More draws make every
  estimate more precise, but they do not remove the cause.

After an update or a resampling step, `Sampler.Ebfmi(chain)` still describes the original run. The new rows have no
energies. `Sampler` is null for draws that began with the prior. A [saved file](Saved-draws.md) keeps the energies.

[depth-limit]: ../docs/bayesian-diagnosis/README.md#a-higher-depth-limit
[trial]: ../docs/bayesian-diagnosis/README.md
[one-chain-trial]: https://github.com/axiotypic/axiotypic-dotnet/issues/1832
[short-warm-up]: https://github.com/axiotypic/axiotypic-dotnet/issues/2142
[rule-test]: ../docs/bayesian-diagnosis/README.md#do-the-ranges-hold-for-other-data
[slope-test]: ../docs/bayesian-diagnosis/README.md#do-the-ranges-hold-for-the-slopes-of-a-regression
[repairs]: ../docs/bayesian-diagnosis/README.md#which-change-repairs-a-hierarchy
[repair-test]: ../docs/bayesian-diagnosis/README.md#can-the-library-repair-a-fit-by-itself
[compare-chains]: Sampling.md#find-out-why-chains-disagree
[learned]: Sampling.md#see-what-warm-up-learned
[rhat-study]: ../docs/bayesian-rhat/README.md
[log-density-study]: ../docs/bayesian-log-density/README.md
[stan-global]: https://mc-stan.org/docs/2_40/reference-manual/analysis.html#convergence-is-global
[rhat-decision]: https://github.com/axiotypic/axiotypic-dotnet/issues/949
[precision-globe]: samples/Globe/README.md
[precision-sample]: samples/Precision/README.md
[precision-check]: test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#monte-carlo-precision
[chain-diagnostics]: src/Axiotypic.Statistics.Bayesian/ChainDiagnostics.cs
[rank-diagnostics]: src/Axiotypic.Statistics.Bayesian/RankDiagnostics.cs
[unequal-spread]: test/Axiotypic.Statistics.Bayesian.Tests/RankDiagnosticsTests.cs
