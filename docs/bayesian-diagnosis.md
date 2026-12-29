# From a failed check to a better model

**Proposal.** Teach the library to name the likely cause of a poor fit, show its evidence and suggest a change. Let it
make a change by itself only when the posterior stays the same. Leave every change to the model with a person, and
record all of them.

`CheckSampling` already finds poor sampling well. The gap is the step from a warning to its cause. Each warning carries
fixed advice that never looks at the model, so the same words serve a badly scaled predictor and a model with too many
parameters.

A [trial](bayesian-diagnosis/README.md) fitted models with known faults to find out what more is possible. Six results
shape this page:

- **The usual first step rarely helped.** Raising target acceptance from 0.9 to 0.99 repaired 3 of 40 fits with
  five faults. The intended change to the model or its coordinates repaired all 40.
- **`GroupEffects` samples slowly when groups have many rows.** With 30 groups of 64 rows, all 6 fits failed the checks
  at the default settings. The same model in its other form passed all 6.
- **Simple rules can name a cause, but less often on new models.** They were right for 86 of 88 fits with the faults
  used to set them. For models written later they were right for 30 of 56, and named a wrong cause for 7.
- **False alarms were rare.** The rules raised one on 2 of 152 fits without a known fault.
- **Some faults leave no sign.** A straight line fitted to a curve passed every check. So did a mixture with two peaks
  when all four chains settled near the same one.
- **Picking the best score misleads.** With 40 useless predictors to choose from, the best looked 2.3 points better
  than no predictor. On new rows it was 3.2 points worse.

So start with the changes that need no diagnosis. Build the diagnosis next, and release it only if it does well on
models that its author did not write.

## Two problems that need different answers

*Poor sampling* means that the draws do not describe the posterior that the model defines. The sampler missed part of
it, or moved too slowly to measure it. *Poor fit* means that the draws are right, but the model does not describe the
data.

Passing one check says nothing about the other. In the trial, a Poisson model of counts that vary too much for it
passed `CheckSampling` in all 8 fits. Fix the sampling first, because a check of the fit uses the draws.

The changes differ too, and this decides how much a program can do alone:

| Kind of change | Example | Same posterior? | How to verify it | Who decides |
| --- | --- | --- | --- | --- |
| Settings | Run longer | Yes | The checks pass | The library, within a budget |
| Coordinates | Sample group deviations in place of group means | Yes | The checks pass, and where both forms pass they agree within Monte Carlo error | The library, if the user allows it |
| Model | A tighter prior, a different likelihood, one term fewer | No | Checks against the data, then new data | A person |

*Coordinates* are the numbers that the sampler moves. A model with group means `θ = μ + τ z` can move `θ`, the
*centered* form, or `z`, the *noncentered* form. The posterior for `θ` is the same. The sampler can find one far easier
than the other.

This gives a check that a change to the model cannot have. In the 65 pairs of the trial where both forms passed, their
estimates of `τ` differed by about one standard error on average, as chance alone predicts.

Some changes look like coordinates and are not. Subtracting the mean year from a predictor changes the meaning of the
intercept. The posterior stays the same only if the prior moves with it.

## Problems, signs and changes

Each row pairs a problem with the sign that separates it from the others. The trial tested the rows marked with a star.

| Problem | Sign that separates it | Test that confirms it | Change | Kind |
| --- | --- | --- | --- | --- |
| Group effects with little data, centered form * | The prior scale of a vector is a parameter, and each group's own data give less than half of what is known about it | The other form passes | Noncentered form | Coordinates |
| Group effects with much data, noncentered form * | The same share is high, and coordinates are strongly correlated | The other form passes | Centered form | Coordinates |
| Predictor far from zero * | Strong correlation along a direction that the data narrowed | Center it and refit | Center the predictor and move the prior | Coordinates or model |
| Data cannot separate two parameters * | Strong correlation along a direction that the data did not narrow | Tighten one prior and see the answer follow it | Combine them, drop one or give a stronger prior | Model |
| Prior with very heavy tails * | A Student t prior with at most two degrees of freedom in the graph | Refit with a normal prior | Lighter tails, if they are plausible | Model |
| Separate peaks * | Each chain settles, but the chains disagree. A product of two parameters whose signs can both flip | Start chains in each region | Order the parts, or fix a sign | Model |
| Run too short * | No other sign, and a good number of effective draws for each draw | Twice the draws give twice the ESS | Run longer | Settings |
| Counts or values that vary too much * | The observed spread is outside nearly all simulated ones | A model with an extra spread parameter covers it | Negative binomial, or group effects | Model |
| Outliers * | The largest or smallest value is outside nearly all simulated ones, but the spread is not | Read the rows behind it | Correct the data, or use a Student t | Model |
| Prior and data disagree * | The data are very unlikely under the prior, and both change the answer | Read the prior on the scale of the data | Correct the prior or the units | Model |
| Missing structure, such as a curve or a time trend | A pattern in errors against a predictor or time | Check a statistic that measures the pattern | Add the term | Model |
| One row controls the answer | High Pareto k for a few rows | Refit without them | Investigate the rows | Model |

Divergences can appear in several rows, which is why advice for each diagnostic alone cannot work. A divergence is a
step where the simulated path became inaccurate. It says that some region is hard to enter. It does not say why.

A high Pareto k is also a sign and not a verdict. In the trial, 26 to 30 of 30 rows had one in a sound model that
gave each row its own parameter.

## Design

### Check the model before sampling

Read the model graph and report patterns that often cause trouble. This costs no fit. Report a prior scale that is a
parameter, a prior with very heavy tails, parameters that enter only as a sum or a product, and a predictor whose mean
is far from zero compared with its spread. The trial's rules missed a product that the graph would show at once.

Stan's [pedantic mode][pedantic] does this from the program text and says that it can give false positives. Report
these as notes. They never fail a model.

### Name causes after sampling

The calls below are a sketch, and the names are open.

```csharp
var fit = model.Sample(new NutsOptions(42));
var diagnosis = model.Diagnose(fit);
Console.WriteLine(diagnosis);

foreach (var cause in diagnosis.Causes)
{
    // cause.Kind        GroupEffectsNeedNoncenteredForm
    // cause.Parameters  theta, tau
    // cause.Evidence    each signal with its value and limit
    // cause.Changes     each with its kind: Settings, Coordinates or Model
}
```

```fsharp
let diagnosis = model.Diagnose fit

for cause in diagnosis.Causes do
    printfn $"{cause}"
```

The output could read:

```text
Group effect 'theta' is centered, and its groups have little data.
  Share of information from each group's own rows: 0.31 (limit 0.5).
  Divergences sit where 'tau' is small: 8th percentile on average.
Try: sample 'theta' in noncentered form. The posterior stays the same.
Raising target acceptance is unlikely to help.
```

- List every cause that matches, in a fixed order, with its evidence. Give no probability, because nothing has measured
  one.
- Say "no known cause" when no rule matches or a signal could not be computed. With two nearly equal predictors the
  trial's rules guessed in that case, and guessed wrong in 4 of 8 fits.
- Suggest a longer run only after looking for separate peaks. In 3 of 8 fits the rules said "run longer" for a model
  with two peaks, where more draws from one side would hide the other.
- When everything passes, list what was *not* checked. The missed curve shows why.
- Return data as well as text, so that a report, a user interface or an assistant can read it.
- Keep `CheckSampling` and its limits. `Diagnose` explains its findings and does not replace them.

### Let the user keep one model and change its coordinates

Add an option to a parameter in place of a second way to write the model. The name, the prior and the output stay the
same, so a comparison of two plans shows a change to the sampler and nothing else.

```csharp
var theta = model.Parameter("theta", new Normal(mu, tau), schools, Coordinates.Noncentered);
var u = model.GroupEffects("school", block, prior, Coordinates.Centered);
```

The trial suggests how to choose. Call the *data share* the part of what is known about a group that comes from its own
rows, and not from the other groups. Centering above a share of 0.7 picked the faster form for 103 of 108 datasets, and
for 100 of 108 new ones. It kept 97% of the best efficiency on average on the new datasets. In its worst case it kept
11%, so between 0.5 and 0.9 fit both forms briefly and keep the faster. Always using one form kept 49% or 70%.
[Gorinova, Moore and Hoffman][reparam] automate this choice and also search between the two forms.

### Keep what warm-up learned

An ordinary fit drops its step sizes, scales and warm-up divergences. Keep them. They cost little memory, and without
them nobody can ask later whether tuning failed. The trial did not use them, so test their value before adding a rule.

## How a model could evolve

The library can run this loop with a person at the marked steps:

1. Read the model graph. Simulate data from the prior and check that they are plausible.
2. Fit, then run `CheckSampling`.
3. If sampling failed, diagnose. Apply an allowed change to settings or coordinates and return to step 2.
4. If no allowed change remains, stop and show the evidence. **A person decides.**
5. When sampling passes, check the fit against the data.
6. If the fit is poor, suggest changes to the model. **A person picks one and gives a reason.** Return to step 1.
7. Compare the models that remain, on data that played no part in the choices.

The trial gives reasons for these rules:

- **Never return to a form that was tried.** With two faults in one model, fixing the groups led the rules to advise
  undoing it in 3 of 8 fits. A loop without memory might never end.
- **Measure progress by effective draws for each gradient.** In the same model, neither fix alone passed the checks.
  One of them still raised efficiency about 280 times. A loop that keeps only changes that pass would discard it.
- **Diagnose again after each change.** One intended fix in the trial removed a second peak, and all 8 fits still
  failed because of another fault.
- **Set the budget first.** Limit attempts and gradients. Stop with "not solved" as a normal result.
- **Keep every failure, and never change the seed to pass.** The [workflow plan][seeds] already says this.

### Why the model step needs a person

Automatic search over models answers a different question from the one the user asked. It finds the model that scores
best on these rows. The trial tried this with a response of pure noise. The best of 40 predictors beat the baseline on
the leave-one-out score in 120 of 120 searches, and was worse on new rows in all 120.

[McLatchie and Vehtari][selection] describe this bias. They find it negligible for a few models and growing with their
number. A strict rule helps. Only 1 of the 120 gains exceeded two standard errors. The estimated gain is still wrong
after the search, so report a score from new data or from cross-validation that repeats the whole search.

A language model can suggest changes in step 6, and work such as [BoxLM][boxlm] has tried this. Treat it as one more
source of suggestions. The library's checks, the budget and the person stay the same.

### How this meets replication

A plan can state the *policy* before anyone sees an outcome: which changes are allowed, in what order, with which limits
and budget. Then a change inside the policy is part of the plan. A change outside it is an `ExploratoryAnalysis` with a
reason, as [replication records][replication] already require.

This also gives a strong test of an evolved model:

- **Replicate the result.** Fit the final model unchanged to the new study.
- **Replicate the search.** Run the same policy on the new study and see whether it reaches the same model. If it does
  not, the choice depends on the sample, and the report should say so.

## What to change in the current plan

The [workflow plan][scope] puts "automatic model search" out of scope. Keep that rule. Add that the library can change
settings and coordinates within a stated policy, because those keep the posterior.

This automates less than it may seem. Of the 11 known faults in the trial, 3 need only new settings or coordinates. A
fourth, the year that was not centered, joins them if the library also moves the prior. The other 7 need a change to the
model, so most of the help must come from a good explanation and not from the loop.

## Limits of the evidence

- One author wrote the faults, the fixes and the rules. Real models fail in ways that nobody planned.
- Each fault has 8 datasets. A count of 8 of 8 still allows a true rate as low as 63% (95% exact interval).
- The models are small, with at most 32 parameters. There is no Gaussian process, time series, ordinal model or
  correlated group effect.
- One signal had an error in the first evaluation. The trial corrected it and scored new datasets. The unseen models
  were no longer unseen for that signal.
- The limits suit these cases. Treat them as a start and measure them again on models from users.

## Proposed tasks

Each row can be a task of its own. The first three help users without a new concept.

| Order | Work | Check |
| --- | --- | --- |
| 1 | Centered form for `GroupEffects`, with the present form as the default | The 64-row case passes, and both forms agree where both pass |
| 2 | Better fixed advice: look at the form before raising target acceptance, and name centering a predictor for depth limit hits | Each text names a change that works in the trial |
| 3 | A library of known faults as slow tests, each with its fix | Every fault is found and every fix passes on fixed seeds |
| 4 | Step sizes, scales and warm-up divergences on every fit | They survive saving and loading |
| 5 | `Diagnose` for the starred rows | Hit and false alarm rates on models that its author did not write |
| 6 | Notes on the model before sampling | No note on the models in the samples, or a reason for each |
| 7 | `Coordinates` for any normal or Student t prior with a location and scale | Log densities agree after the change of variables, and draws agree with the present form |
| 8 | The loop for settings and coordinates, with a policy and a budget | A hierarchy in the slower form ends in a pass, and an unknown fault ends in "not solved" |
| 9 | Policies and attempts in the replication records | After [#725](https://github.com/axiotypic/axiotypic-dotnet/issues/725) |

Stop after task 5 if the rules do poorly on models from other people. Tasks 1 to 4 keep their value.

## Alternatives

| Choice | Benefit | Cost |
| --- | --- | --- |
| Better fixed advice only | A small change | One diagnostic has several causes, so the advice stays vague |
| Diagnosis without a loop | Most of the help, with every step visible | The user still applies each change |
| Diagnosis and a loop for the same posterior (proposed) | Repairs some sampling faults without help | A policy, a budget and records to design |
| Automatic search over models | No work for the user | Biased scores, and a result that answers no stated question |

[boxlm]: https://proceedings.mlr.press/v235/li24v.html
[pedantic]: https://mc-stan.org/docs/stan-users-guide/using-stanc.html
[reparam]: https://proceedings.mlr.press/v119/gorinova20a.html
[replication]: statistical-replication.md
[scope]: bayesian-workflow-plan.md#schedule-fits-and-retain-failures
[seeds]: bayesian-workflow-plan.md#schedule-fits-and-retain-failures
[selection]: https://arxiv.org/abs/2309.03742
