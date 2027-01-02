# Run logistic regression from an analysis plan

An [analysis plan](../site/guides/modeling/plan-an-analysis.qmd) says what to estimate before anyone sees the data.
`BayesianLogit.Plan` adds a logistic regression with a prior to a plan. `BayesianLogit.Run` samples the posterior of one
study with those settings. The examples need the `plan` of that section and `using Axiotypic.Statistics.Bayesian;`.

Their study is not the one in that section. It is the first study in the [sample of two
studies](../numerics/samples/PlanComparison), which has 10 trials in each row at ages 8, 10 and 12. Here `data` has the
rows of that study, which the sample calls `first`. `request` is the request of its first run, with the seed 4101.

```csharp
plan = plan.WithMethod(BayesianLogit.Plan("nuts", CoefficientPrior.IndependentNormal(0, 1),
    new NutsRecipe { Chains = 4, Warmup = 1000, Draws = 2000 }, 0.95, "B-A-at-12"));

var bound = plan.Bind(data, request);
var result = BayesianLogit.Run(bound, "nuts");
var run = bound.StartRun();
run.Record(result.Outcome);
var record = run.Finish();

if (result.Check is { Passed: true })
{
    var effect = record.Effect("nuts", "B-A-at-12");
    Console.WriteLine($"{effect.Estimate} from {effect.Lower} to {effect.Upper}");
}
else
{
    Console.WriteLine(result.Check?.ToString() ?? result.Outcome.Reason);
}
```

```fsharp
let plan =
    plan.WithMethod(
        BayesianLogit.Plan(
            "nuts",
            CoefficientPrior.IndependentNormal(0.0, 1.0),
            NutsRecipe(Chains = 4, Warmup = 1000, Draws = 2000),
            0.95,
            "B-A-at-12"
        )
    )

let bound = plan.Bind(data, request)
let result = BayesianLogit.Run(bound, "nuts")
let run = bound.StartRun()
run.Record result.Outcome
let record = run.Finish()

match Option.ofObj result.Check with
| Some check when check.Passed ->
    let effect = record.Effect("nuts", "B-A-at-12")
    printfn $"{effect.Estimate} from {effect.Lower} to {effect.Upper}"
| Some check -> printfn $"{check}"
| None -> printfn $"{result.Outcome.Reason}"
```

Each estimate is the posterior mean of a log odds ratio. Its interval leaves out the same probability at each end. The
estimates of this example are 0.90, from -0.60 to 2.47. The [exact values][replication-reference] are 0.92, from -0.60
to 2.49. The difference is simulation error.

**A successful method can have draws that you should not use.** If the draws fail [their check](Convergence.md), the
outcome is still `Succeeded` and has the estimates. Its detail `samplingCheck` is then `failed`, and `samplingProblems`
says what was wrong. Look at `Check`, or at that detail in a saved record, before you use an estimate. The plan holds
the limits of the check, which `NutsRecipe.Checks` sets, so that nobody can choose them after seeing the draws. With
`Chains = 1` the draws [cannot pass](Convergence.md#explore-with-one-chain), whatever the limits are. The same is true of
`Warmup` [below 20](Convergence.md#give-warm-up-enough-steps), unless `AdaptMass` is false.

**An older record can say `passed` for one chain or a short warm-up.** Up to version 0.27, the check could pass such draws.
Loading a record does not check them again. So look at the settings of the method in the plan of the record too. Run the
study again before you report the estimate if `chains` is 1, or if `warmup` is below 20 and `adaptMass` is true.

**One prior serves every coefficient, and this includes the intercept.** That is rarely what you know. The intercept is
the log odds at the center of each number and the reference of each category. A slope is a change for each unit of its
input, so the same prior says something else about a slope for each month than about one for each year. Choose units and
centers that make one prior reasonable. The details `impliedPriorMean` and `impliedPriorStandardDeviation` say what the
prior of the coefficients means for the estimate. With a standard deviation of 1 for each coefficient, it is √5, or
about 2.2, in this example. To give each column its own prior, build a model with
[`CoefficientsByColumn`](../docs/statistical-modelling.md#assign-a-prior-to-a-design-column).

**The prior fills in what the study does not say.** A study with no rows in group C can still compare A with B, and
`BayesianLogit` runs where `WaldLogit` refuses the design. The coefficients of C then come from the prior alone. Do not
report them as results of the study.

| `Outcome.Status` | Cause | `Sampling` | `Posterior` and `Check` |
| --- | --- | --- | --- |
| `Succeeded` | The sampler finished. The draws can still fail their check. | The record of the starts and the warm-up | The draws and their check |
| `Failed` | There are no draws, or they are too large to summarize. `Outcome.Reason` says why. | The record, or null if the plan asks for too many draws | Null, unless the draws are too large |
| `Blocked` | The check of the plan blocked the method, for example because an earlier study used the same seed. Or a [replay](#replay-a-saved-sampling-record) got the sampling record of another run. The sampler never starts. | Null | Null |
| `Canceled` | The caller canceled the token. | Null | Null |

The posterior has the variable `coefficients`, and the variable `estimands` with one element for each estimand of the
method. A saved run holds neither the draws nor the starts. [Save them](Saved-draws.md) as files of their own. The
detail `orderedDrawsSha256` of the outcome is a fingerprint of `estimands`, so that a
[comparison](#compare-a-study-with-its-replication) can tell whether a file belongs to the record. The detail
`samplingRecordSha256` does the same for the starts and the warm-up, and a failed run has it too.

Each effect has these details. A number that cannot be calculated is text that says why.

| Detail | Meaning |
| --- | --- |
| `probabilityPositive` | The share of the draws above zero |
| `posteriorStandardDeviation` | How uncertain the quantity is, given the data and the prior |
| `estimateSimulationError`, `lowerSimulationError`, `upperSimulationError`, `probabilitySimulationError` | The Monte Carlo standard error of each reported number. More draws make it smaller. |
| `rHat`, `bulkEss`, `tailEss` | The measures of convergence of the draws of this quantity. Here `rHat` matches the printed `rank R-hat` and the `rankNormalizedRHat` column of [the data frame returned by `SummaryTable.ToDataFrame()`](Posterior-draws.md#read-a-summary-table). The frame's `rHat` column holds classic split R-hat. With one chain, rank R-hat compares only its two halves. |
| `impliedPriorMean`, `impliedPriorStandardDeviation` | What the prior says about the quantity before any data |

## Compare a study with its replication

A [replication](../site/guides/modeling/replicate-a-study.qmd) asks the same question of new,
independent data. `BayesianComparison.Independent` says how much the effect changed. It needs the two saved records and
the draws of both studies, and no rows.

```csharp
using var first = File.OpenRead("original.posterior");
using var second = File.OpenRead("replication.posterior");
var comparison = BayesianComparison.Independent(
    original, ParameterDraws.Load<Posterior>(first),
    replication, ParameterDraws.Load<Posterior>(second), "nuts", "B-A-at-12");
if (comparison.Change is { } change)
{
    Console.WriteLine($"{change.Estimate} from {change.Lower} to {change.Upper}");
}

Console.WriteLine(comparison); // both estimates, the change and each issue
```

```fsharp
let load path =
    use file = File.OpenRead path
    ParameterDraws.Load<Posterior> file

let comparison =
    BayesianComparison.Independent(
        original,
        load "original.posterior",
        replication,
        load "replication.posterior",
        "nuts",
        "B-A-at-12"
    )

match Option.ofObj comparison.Change with
| Some change -> printfn $"{change.Estimate} from {change.Lower} to {change.Upper}"
| None -> ()

printfn $"{comparison}" // both estimates, the change and each issue
```

The change is the effect in the replication minus that in the first study. The two posteriors are independent, so the
comparison takes every draw of one minus every draw of the other. Suppose that the first study has the draws 0 and 2,
and the replication 0 and 10. The four differences are -2, 0, 8 and 10. Their mean is 4, and half of them are above
zero. The position of a draw in its file has no meaning here, so never subtract the first draw from the first, the
second from the second, and so on.

The change has the details `probabilityPositive`, `posteriorStandardDeviation` and the four simulation errors, with the
same meanings as for one study. The errors of the limits and of the probability come from leaving out one chain at a
time, as in [`StudyPrecision`][study-precision].

**The interval is right only if the two studies are independent.** Nothing can check that. `Evidence` has the reason that
the person gave for it in the request, so report it with the change.

**An interval that contains zero does not show that the effects are equal.** The studies can also be too small to tell.

If `Change` is null, an item of `Issues` with `IsBlocking` says why. The two estimates are still in `OriginalEffect` and
`ReplicationEffect`, if the studies have them. Another method of the same plan can still have a change.

| Code | What it means |
| --- | --- |
| `NotAReplication` | The second record names no earlier run, or names another run than the first record. |
| `SuspectedReuse` | The two studies have the same counts. One can be a copy of the other. |
| `PlanChanged` | The two plans differ in something that can change this estimate or its meaning, such as the prior. Any other setting of the method counts too, such as [its score](#record-a-score-and-what-it-left-out). |
| `EstimateUnavailable` | The method gave no estimate for one of the studies. Its draws are then ignored. |
| `EstimateNotComparable` | The draws of a study did not pass their check, have only one chain or had too few warm-up steps to learn the scales, its recorded estimate is not the one that they give, or the numbers are too large. |
| `StreamOverlap` | The two samplers have some of the same random numbers. Run the replication again with another seed. |
| `StreamIdentityUnknown` | A plan does not name the random numbers of its method. |
| `DrawsUnavailable` | You passed null for the draws of a study, or draws that are not those of its record. |

`ReuseNotChecked` and `PlanChanged` can also be notes that do not stop the comparison, as in
[`FrequentistComparison`][frequentist-comparison].

The posterior needs only the variable `estimands`. To save a smaller file, call `Keep("estimands")` first. Weighted and
resampled draws are of another type, and the comparison does not take them.

The [replication sample](samples/Replication/README.md) does all of this in C# and F#. It saves the files of two studies
in a folder that either program can check. The [sample for reports](samples/PublicReports/README.md) then makes a file from
each record that other people can read.

## Compare two models of one study

Would a simpler model predict new rows of this study as well? Give each model its own plan, and bind both to the same
rows. The plans can have different inputs, or the same inputs and different priors. Here `simpler` is a plan without the
product of age and group, with the same response, sample rule and method.

```csharp
var full = BayesianLogit.Run(plan.Bind(data, request), "nuts");
var small = BayesianLogit.Run(simpler.Bind(data, request), "nuts");
var comparison = ModelComparison.Compare(small.LogLikelihood().Loo(), full.LogLikelihood().Loo());
Console.WriteLine(comparison);
```

```fsharp
let full = BayesianLogit.Run(plan.Bind(data, request), "nuts")
let small = BayesianLogit.Run(simpler.Bind(data, request), "nuts")
let comparison = ModelComparison.Compare(small.LogLikelihood().Loo(), full.LogLikelihood().Loo())
printfn $"{comparison}"
```

To record why you tried the second model, bind it with the request that
[`RunRequest.Reanalyze`](../site/guides/modeling/record-a-run.qmd#analyze-the-same-study-again) makes from the first
record.

`LogLikelihood` gives one term for each row, with the row keys of the study. A positive difference favors the second
score. In this example the difference is -1.9, with a standard error of 0.6, so the smaller model predicts better. Treat
that as rough. The score of the full model has a warning for one of the nine rows, and for five of them with another
seed. The [exact difference][held-out-reference] is -2.2. [Compare models](Model-comparison.md) explains the scores,
their warnings and how to leave out a whole group. To keep a score in the record, [ask for it in the
plan](#record-a-score-and-what-it-left-out).

`Compare` throws an exception that says what is wrong in each of these cases. The results of both methods stay valid.

- The two plans were bound to different studies, or to different versions of one study.
- The row keys, the successes or the trials differ, or their order does. Two rows with the same counts are not
  interchangeable.
- The plans take the row keys, the successes or the trials from columns with different names.
- The scores leave out different rows together, or one is LOO and the other WAIC.
- The draws of a method did not pass their check, or a part of the check could not run.
- You put a value of your own into a score with [`WithExactRefits`](Held-out-data.md#score-an-entire-new-group).
  Nothing shows which row it is for. `RefitFlagged` takes the held-out rows from the score, so you can compare its result.
- A score comes from a model that no plan was bound for. [Keys that you supply](Model-comparison.md#explain-a-score-difference-by-unit)
  cannot show which study its rows are from.
- A score comes from a file. The file does not hold the rows.

In the last case, bind the saved run to its rows again. `Bind` throws if a row differs. Then repeat the method, which
gives the same draws in the same environment.

```csharp
var again = BayesianLogit.Run(record.Plan.Bind(data, RunRequest.Replay(record)), "nuts");
var score = again.LogLikelihood().Loo();
```

```fsharp
let again = BayesianLogit.Run(record.Plan.Bind(data, RunRequest.Replay record), "nuts")
let score = again.LogLikelihood().Loo()
```

The names of the study and its version are the ones that you gave to `StudyData.FromFrame`. The comparison cannot tell
whether a name is true. To compare a study with its replication, use [the change in the effect](#compare-a-study-with-its-replication)
instead. Two studies have no rows in common, so their scores cannot be paired.

## Record a score and what it left out

A score depends on what the model did not see. Leave out one row, and the model still knows the group from its other
rows. Leave out a whole group, and it has to predict that group from the others and the prior. Say in the plan which one
you want, and the record keeps the score with it.

```csharp
var scoredPlan = plan.WithMethod(BayesianLogit.PlanWithScore("nuts-by-group", CoefficientPrior.IndependentNormal(0, 1),
    new NutsRecipe { Chains = 4, Warmup = 1000, Draws = 2000 }, 0.95, HeldOutUnit.Group("group"), "B-A-at-12"));
var scoredStudy = scoredPlan.Bind(data, request);
var scored = BayesianLogit.Run(scoredStudy, "nuts-by-group");
Console.WriteLine(scored.Score);
```

```fsharp
let scoredPlan =
    plan.WithMethod(
        BayesianLogit.PlanWithScore(
            "nuts-by-group",
            CoefficientPrior.IndependentNormal(0.0, 1.0),
            NutsRecipe(Chains = 4, Warmup = 1000, Draws = 2000),
            0.95,
            HeldOutUnit.Group "group",
            "B-A-at-12"
        )
    )

let scoredStudy = scoredPlan.Bind(data, request)
let scored = BayesianLogit.Run(scoredStudy, "nuts-by-group")
printfn $"{scored.Score}"
```

The plan already has the method `nuts`, so this one needs another name. Record its outcome in the same way.

`HeldOutUnit.Row` leaves out one row at a time. `HeldOutUnit.Group` leaves out all rows with the same key in a column.
The column must be a categorical input of the formula. `Run` puts the score in `BayesianLogitResult.Score`, and the
outcome gets these details.

| Detail | Meaning |
| --- | --- |
| `elpd` | The sum of the log probability of each unit, as if the fit had not seen it. A higher value is better. |
| `elpdStandardError` | How much that sum would vary with other units like these |
| `heldOutUnits` | The number of rows or groups that have trials |
| `heldOutWarnings` | The number of units whose estimate is not reliable |

These are the totals for the two models above, with two seeds. Another processor [can give other
draws](#repeat-the-draws-of-a-plan). The exact values come from a [calculation on a grid][held-out-reference] without
random numbers.

| Model | Left out | Seed 4101 | Seed 4102 | Exact |
| --- | --- | ---: | ---: | ---: |
| Without the product | One row | −15.07, 0 warnings | −15.16, 0 warnings | −15.16 |
| With the product | One row | −17.02, 1 warning | −17.08, 5 warnings | −17.40 |
| Without the product | One group | −16.36, 3 warnings | −16.87, 3 warnings | −17.36 |
| With the product | One group | −18.14, 3 warnings | −18.35, 3 warnings | −20.24 |

- **Read the warnings first.** The method fits all the rows once, and then gives the draws new weights as if some rows
  were not there. That fails if the rows changed the fit a lot, as a whole group does. Every group here has a warning,
  and every total for the groups is too high. [Fit again without each of them](#fit-again-without-the-flagged-units).
- **Ask for the same score in a study and in its replication.** The score is a setting of the method. If only one plan
  has it, [`BayesianComparison`](#compare-a-study-with-its-replication) gives no change, although the score changes no
  draw. If the first study has no score, put the new one in a second method of the replication's plan, and compare the
  first method. The sampler then runs once for each method.
- **Do not subtract the score of a row from that of a group.** They answer different questions.
  `ModelComparison.Compare` refuses the scores of two results that leave out different rows.
- **You cannot compare two saved records.** A record has the total and not the score of each unit, so nothing gives the
  standard error of a difference. Bind each record to its rows again, and compare the two values of `Score`.
- **A row is the smallest unit.** A row with 3 successes in 10 trials is left out as a whole. A row with no trials
  predicts nothing. Its score is always 0, so it leaves `elpd` as it is. It changes neither `elpdStandardError` nor
  `heldOutUnits`. The same holds for a group if none of its rows has trials.
- **If you change the unit later, the history shows it.** It is a setting of the plan, so
  [`StudyHistory`](../site/guides/modeling/record-a-run.qmd#analyze-the-same-study-again) lists the change with its
  reason. An older version of this library refuses a plan that asks for a score.

### Fit again without the flagged units

`RefitFlagged` of the score fits the model again without each unit that has a warning. It asks you for a function that
builds the model for one set of training rows. Give that model the formula and the prior of the plan. The design keeps
the centers and scales of the whole study. Those come from the inputs and not from the successes.

```csharp
var spec = scoredStudy.Specification;
var report = scored.Score!.RefitFlagged(new NutsOptions(7150), split =>
{
    var model = new Model();
    var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1)); // the prior of the plan
    return split.Prepare(model, Chance(split.TrainingRows), Chance(split.HeldOutRows));

    Binomial Chance(IReadOnlyList<int> rows) =>
        new(Functions.Logistic(Functions.Dot(spec.SelectRows([.. rows]).Design, beta)));
});
Console.WriteLine(report);
```

```fsharp
let spec = scoredStudy.Specification

let rebuild (split: RefitSplit) =
    let model = Model()
    let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0.0, 1.0)) // the prior of the plan

    let chance (rows: int seq) =
        let design = spec.SelectRows(System.ReadOnlySpan(Seq.toArray rows)).Design
        Binomial(Functions.Logistic(Functions.Dot(design, beta)))

    split.Prepare(model, chance split.TrainingRows, chance split.HeldOutRows)

let report = (nonNull scored.Score).RefitFlagged(NutsOptions 7150UL, rebuild)
printfn $"{report}"
```

With seed 4101 the totals for the groups become −17.45 without the product and −20.22 with it. The exact values are
−17.36 and −20.24.

Use the method of the score and not [`Model.RefitFlagged`](Held-out-data.md#refit-warned-loo-units). That one takes only
a score of the same `Model`, and the model of a planned score is inside `BayesianLogit`. The new score is not in the
record. You can compare it with the score of another model of the study.

## See how much the prior matters

`Sensitivity` shows whether a slightly stronger or weaker prior would move the estimates. It gives the draws of one fit
new weights, so it is quick. It answers the same question for the likelihood, which is what the rows say.

```csharp
var sensitivity = result.Sensitivity();
Console.WriteLine(sensitivity); // the four weight checks, then a row for each coefficient and estimand
```

```fsharp
let sensitivity = result.Sensitivity()
printfn $"{sensitivity}" // the four weight checks, then a row for each coefficient and estimand
```

[Priors](Priors.md#how-much-does-the-prior-matter) explains the weight checks and the two sensitivities. The four changes
are small. With a prior standard deviation of 1, they are those of about 0.995 and 1.005. To know what a standard
deviation of 0.5 or 2 would give, make a plan for each and fit it. Record each fit with
[`RunRequest.Reanalyze`](../site/guides/modeling/record-a-run.qmd#analyze-the-same-study-again), so that a reader sees all
that you tried.

The [sample with four priors](samples/PriorScales/README.md) does both in C# and F#. It keeps one attempt that failed and
one that nobody had planned.

## Repeat the draws of a plan

The plan and the seed of the request decide the draws. The number of workers does not, so it is a parameter of `Run` and
the plan leaves it out. The draws are the same if `RunRecord.Environment` is the same.

Another processor can round the last digit in another way, and each draw depends on the one before. A chain can then
take another path, and the rest of its draws are new. We fitted the two studies in the [design][replication-design] on
one computer, and let .NET use vectors of 512, 256 and 128 bits and none. Of five fits with different seeds, four hardly
changed. Their means moved by less than 1e-7 and their limits by less than 1e-4. In the fifth, the mean moved by up to
0.010 and the lower limit by up to 0.040. That is what another seed would do.

When you [replay a run](../site/guides/modeling/record-a-run.qmd#replay-a-run) on another computer,
compare each change with the simulation error of that number. Two sets of draws seldom differ by more than five times
that error. The largest of the errors of the estimate and its two limits, times five, is therefore a reasonable
tolerance. It cannot find a fault that is smaller than that. In the same environment the draws must be equal.

### Replay a saved sampling record

`BayesianLogit.Run` repeats the draws of a replay from the plan and the seed alone. If you also have the file of
`Sampling`, `BayesianLogit.Replay` checks that it belongs to the run before it samples. A file from another target can
have the same number of coefficients, the same settings, the same random starts and even the same warm-up. The file
therefore names its target with a hash of the ordered rows, the formula and the prior. It does so even if the run found
no valid start.

Here `original` is the saved record of the first study and `data` has its rows.

```csharp
using var file = File.OpenRead("original.sampling");
var sampling = SamplingRecord.Load(file); // using Axiotypic.Statistics.Bayesian.Sampling;
var again = original.Plan.Bind(data, RunRequest.Replay(original));
var replay = BayesianLogit.Replay(again, original, "nuts", sampling);
Console.WriteLine($"{replay.Outcome.Status} {replay.Outcome.Reason}");
```

```fsharp
let sampling =
    use file = File.OpenRead "original.sampling"
    SamplingRecord.Load file // open Axiotypic.Statistics.Bayesian.Sampling

let again = original.Plan.Bind(data, RunRequest.Replay original)
let replay = BayesianLogit.Replay(again, original, "nuts", sampling)
printfn $"{replay.Outcome.Status} {replay.Outcome.Reason}"
```

`Bind` throws if the plan, the study or a row differs from those of the first run. `Replay` throws if `original` is not
the record that the study was bound with. That includes a record with another grid, or one that replicates another study.
`Replay` builds the target from what `Bind` checked, and takes no target from you or from the file. The outcome is
`Blocked` in these cases:

- The file has another seed, other settings or another number of coefficients than the run.
- The file names another target.
- The starts and the warm-up in the file do not give the fingerprint `samplingRecordSha256` of the saved run.
- The saved run has no such fingerprint, because an older version made it or the method never finished.
- The file names no target, because an older version made it or it comes from `NutsSampler` alone.

In the last two cases nothing can verify the file. Use `Run` to repeat the draws without it. The checks find a wrong file
or an accidental change. Someone who can change both files can also change the hashes.

Keep the file private. If a study has few rows, someone could guess them and check each guess against the hash.

Record the outcome in each case, and compare the two runs with `ReplayComparison.Compare`.

## Settings in the plan

The kind of the method is `BayesianLogit.Kind`, and its version is 1. The plan has every setting, also those that you
leave at their defaults. The two settings for a score are there only if you ask for one. `Run` throws
`NotSupportedException` if one is missing or not valid, or if the plan has a version or a setting that this library does
not know.

| Setting | Value |
| --- | --- |
| `level` | The level of each interval, between 0 and 1 |
| `priorMean`, `priorStandardDeviation` | The normal prior of each coefficient |
| `chains`, `warmup`, `draws` | The number of chains, and of transitions in each |
| `start` | How a chain starts. It is always `uniform-minus2-plus2-v1`, which draws each start at random. |
| `adaptMass`, `targetAcceptance`, `maxDepth`, `maxEnergyIncrease` | The settings of [NUTS](Sampling.md) with these names |
| `initialStepSize` | The first step size, left out if the sampler looks for one |
| `maxRHat`, `minEssPerChain`, `minEbfmi`, `maxDivergencesPerChain`, `maxDepthHitsPerChain` | The limits of the check, as in `SamplingCheckOptions` |
| `heldOut` | What a score leaves out at one time, `row` or `group`. Left out if the plan asks for no score. |
| `heldOutColumn` | The column of the groups, only if `heldOut` is `group` |

[frequentist-comparison]: ../site/guides/regression/run-an-analysis-plan.qmd#compare-a-study-with-its-replication
[study-precision]: ../docs/statistical-replication.md#measure-monte-carlo-error-for-a-study-and-its-replication
[replication-design]: ../docs/statistical-replication.md#2-the-worked-study
[held-out-reference]: test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#scores-of-rows-that-a-fit-did-not-see
[replication-reference]: test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/README.md#grouped-binomial-replication
