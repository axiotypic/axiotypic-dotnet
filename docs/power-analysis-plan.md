# A plan for power and sample size

**Proposed on 29 December 2026.** Add what someone needs to choose the size of a study before collecting data. It should
serve a study that ends in a p-value and one that ends in a Bayesian analysis. Exact formulas cover common tests.
Simulation covers the rest.

**Power** is the chance that a study finds an effect that is really there. A study with 80% power misses that effect in
one repeat out of five, on average. The calculation needs an assumed effect, because nobody knows the true one before
the study.

This plan adds to the [workplan](workplan.md). It overlaps with [issue
726](https://github.com/axiotypic/axiotypic-dotnet/issues/726), which asks for one simulated study with a known answer.
[Decisions](#decisions) says how the two could fit together.

## Questions to answer

| Question | What answers it |
| --- | --- |
| How likely is this study to find a gain of 5 points? | Power at one size and one effect |
| How many people does it need? | The size that reaches a target power |
| We can recruit only 40 people in each group. What could we find? | The smallest effect that reaches the target. This is often called a sensitivity analysis |
| We are unsure of the effect. How likely is success? | Power averaged over a range of plausible effects |
| Will the estimate be precise enough to use? | The chance that its interval is narrower than a chosen width |
| If a small study finds an effect, how far could it mislead us? | The chance that the estimate has the wrong sign, and how much it exaggerates on average |
| What if no formula fits the design or the analysis? | Many simulated studies, each analyzed as the real one will be |

## Two choices to keep apart

A plan makes one choice about the truth and another about the analysis. They are independent, so there are four cases.

| Assumption about the effect | The study ends in a p-value | The study ends in a posterior probability |
| --- | --- | --- |
| One value | Power | How often the Bayesian rule claims an effect at that value |
| A range of plausible values | Probability of success | How often it claims one over the range, and how often it claims one that is real |

A probability distribution describes the range. This page calls it the **planning distribution**. A Bayesian analysis
also has a prior, called the **analysis prior** here. The two can differ. A team may expect a gain of about 5 points and
still analyze the data with a prior centered on zero, so that the data must persuade a skeptic. [Draft guidance from the
FDA][fda] in January 2026 also separates them.

The choice changes the answer. Take 63 people in each group, a known standard deviation of 1 and an analysis prior of
Normal(0, 0.5). The study claims a gain if the posterior probability of one is above 0.975. It does so in 76.6% of
studies if the effect is exactly 0.5. It does so in 64.4% if the effect follows a planning distribution of Normal(0.5,
0.3).

A claim can be wrong. This page calls the rate of all claims the **decision rate**, and the rate of claims that are
right the **probability of success**. Both are shares of all studies, not of the claims. In the last case they are
64.449% and 64.420%. They are close because few studies claim a gain where there is none. With a planning distribution
of Normal(0, 0.3) they are 14.40% and 14.24%, so 98.9% of the claims are right.

## What the sources say

| Source | What it shows | What follows here |
| --- | --- | --- |
| [Cohen (1988)][cohen] | Power, size, effect and significance level are linked, so any three give the fourth. The labels "small", "medium" and "large" are "for use only when no better basis" exists | Solve for power, size or effect. Do not solve for the level, which Cohen calls very uncommon. Offer no labels |
| [Correll and others (2020)][correll] | The labels disagree between tests. A "medium" effect needs 128 people as a t test and 82 as a regression, for the same two groups | Take effects and standard deviations in the units of the measurement. Test that both routes give the same power |
| [Gelman and Carlin (2014)][gelman] | When power is low, a significant estimate is too large on average and can have the wrong sign. The assumed effect must come from outside the study | Report both risks beside power. Allow the same calculation for a published study, with an effect from elsewhere |
| [Kruschke and Liddell (2018)][kruschke] | A plan can average over a distribution of effects, often the posterior from earlier data. It can check several goals at once, such as a narrow interval | Accept a planning distribution or posterior draws. Check any number of goals on one set of simulated studies |
| [Vankelecom and others (2025)][vankelecom] | Of 173 psychology articles with a power analysis, 46.2% gave enough detail to repeat it. The significance level was missing from 49.1% | Keep every input in the results, and print them |

The sources disagree on two points.

- **Which effect to assume.** Vankelecom and others recommend the smallest effect that would matter, because the study
  then has enough power for every larger one. Gelman and Carlin warn that an effect worth finding can be larger than any
  plausible one. Code cannot settle this. The guide should explain both views and show power over several effects.
- **How to measure an effect.** Correll and others want one standard measure, the share of variation explained.
  Vankelecom and others prefer the original units. The calls here take original units. A regression result also reports
  the share.

A planning distribution from earlier results needs care too. In the trial below, studies of 20 people in each group
looked for a true effect of 0.5. Those that reached significance overestimated it by a factor of 1.67 on average. If
only such studies are published, a plan built on them expects too much.

## Results of a trial

Throwaway programs tested the design against the source in this repository, with fixed seeds. They are not part of the
test suite. The first task in each step is to reproduce its results from committed code. Effects are in units of a
standard deviation of 1 unless a row says otherwise.

| Check | Result |
| --- | --- |
| Tail of the noncentral t distribution, against a 40-digit integral at 96 points | The largest relative difference is 2 × 10⁻¹³. One reference value was itself wrong until the program split its integral around the narrow part |
| Five examples in Gelman and Carlin | Wrong-sign rates agree within 0.6 of a percentage point and exaggeration within 3%, for the standard error of 3.3 that the paper prints. The paper rounds its inputs and simulates the exaggeration |
| First page of Cohen's Table 2.3.5, with 367 powers | All agree within 1.7 percentage points. Cohen states an accuracy of one or two |
| The same two groups as a t test and as a regression | Both give 0.801459557922 |
| Power averaged over Normal(0.5, 0.3), one-sided at 2.5% | 64 people in each group give 80.1% power at 0.5, but a 66.7% probability of success. A target of 80% needs 148 people, not 64. A target of 90% needs 651, not 86. No size reaches 96%, because 4.8% of the distribution lies below zero |
| Two proportions, over 667 random searches | In 63, a larger size fell below the target again. For 0.41 and 0.62, 86 people in each group give 80.8%, 90 give 79.7%, and every size from 91 to 500 stays above 80% |
| False positives of the pooled test of two proportions at a level of 5% | With 10 to 100 people in each group, up to 7.6%. That is at 13 people and proportions of 0.5. With 50 to 100, up to 6.2%. Very small groups can be worse. With two people in each and proportions of 0.5, it is 12.5% |
| Regression with 40 rows, ten covariates and an f² of 0.15 | The shortcut that multiplies Cohen's f² by the number of rows gives 65.7%. Simulation with new covariates each time gives 51.4%. For one fixed set of rows, the proposed calculation gives 56.1%, as does simulation |
| A standard deviation of 12 where the plan assumed 10 | Power for a gain of 5 falls from 80% to 65% |
| 3,000 simulated studies with 40 people in each group and 3,000 with 63, analyzed with NUTS, the library's Bayesian sampler | The rule claims a gain in 53.9% (95% interval 52.1% to 55.7%) and 76.7% (75.2% to 78.2%). The exact values are 53.5% and 76.6% |
| 9,000 simulated studies with 63 people in each group and effects drawn from an earlier fit, analyzed both with NUTS and with the exact posterior | The rule claims a gain in 48.7% and 48.9%. The two disagreed on 1.3% of studies, because sampling gives a slightly different probability each time |

The time decides what simulation can do. On four cores, 100,000 simulated t tests took 0.4 seconds. A Bayesian fit with
one unknown took about 4 ms for each study, and a model of 126 rows with unknown noise took 34 ms. Ten sizes with 1,000
studies each would take about 45 seconds and 6 minutes. These are single runs. The trial did not time models with
groups.

The trial has limits. It checked Bayesian results only where the answer has a formula, which means a normal model with
known noise. It checked regression with normal errors only.

## Design choices

- **No default effect.** The caller always supplies it. No method takes an estimate and returns the power to find that
  estimate. [Hoenig and Heisey (2001)][hoenig] show that such a number only restates the p-value. The documentation of
  `FromStandardError` must say that its effect comes from other evidence, not from the study.
- **Power counts both directions.** A two-sided test can reject in the wrong direction. `GetPower` includes that, as
  statsmodels does. The result also gives the share of significant estimates with the wrong sign.
- **Success counts one direction.** The probability of success requires a one-sided test. It counts a study only if the
  test rejects and the effect really has that direction. With 100 people in each group and a planning distribution of
  Normal(0, 0.3), success is 19.9%. A two-sided count would report 40.1%, and half of it would be in the unwanted
  direction.
- **A target for success is not a target for power.** Success is never more likely than an effect that counts, so 80%
  can need a far larger study than it does for power, or be out of reach. With Normal(0.5, 0.3), a success of 80% needs
  148 people in each group and 90% needs 651. An average power of 80% over the gains alone needs 111, and 90% needs 277.
  With Normal(0.2, 0.3) no study reaches 80% success, because only 74.8% of the distribution is above zero. The guide
  must explain this, show the highest probability that any size could reach, and say how to plan for the average power
  instead. [Kunzmann and others (2021)][kunzmann] call that expected power.
- **The caller can ask for an effect that matters.** An optional `relevant` value counts success only when the true
  effect is at least that large. [Kunzmann and others (2021)][kunzmann] compare this definition with others that share
  its name, so the documentation must state the formula.
- **A search can fail for two reasons.** No size may reach the target, as with 96% in the trial. The result then gives
  the highest probability that any size could reach. Or no size up to the largest one that the caller allowed reaches
  the target and holds it, but a larger one might. For 0.41 and 0.62, a search for 80% power up to 90 people finds none.
  Sizes 86 to 88 reach it, but 89 and 90 fall below it again. A search up to 500 finds 91. The result says which reason
  applies.
- **The exact t test assumes equal variances.** `TTest.TwoSample` runs Welch's test unless the caller sets
  `equalVariances`. Welch's test gets its degrees of freedom from the data, so it has less power even when the variances
  are equal. With 5 people in each group and an effect of 0.2, its power is 5.2% and that of the test with equal
  variances is 5.9%. At a level of 5%, the largest loss is 2.9 points with 5 in each group, 0.6 with 10 and 0.13 with 20.
  Smaller groups lose more. The guide should say this.
- **Exaggeration needs one effect that is not zero.** It is a multiple of the true effect, so it has no value at zero.
  Its average over a normal planning distribution is infinite, because some significant estimates come from true effects
  very close to zero. A result gives it only for a single nonzero effect.
- **A size must hold.** Counts are whole numbers, so power for proportions can fall as a study grows. `FindSize` returns
  the first size from which every larger size also reaches the target. It does not check them all. A bound shows that
  every size from some point on reaches the target, and the search checks the sizes below that point. A lower limit from
  the caller can therefore hide the answer, but cannot change it. The search does a limited amount of work. If that is
  not enough, it says that the answer is undecided and gives no size. In the same example, a search up to 88 people
  finds no size, although 88 reaches 80%, because 89 does not.
- **Regression plans start from rows.** The caller supplies the planned rows, the mean expected in each and the standard
  deviation around it. The calculation then allows for unequal groups and for predictors that overlap. A search for a
  size repeats all the rows, so its answer is a number of copies of the plan. It does not accept f², which the trial
  shows is easy to misuse. The answer holds for the planned rows, and covariates that differ will change it.
- **A result can be repeated.** `GetResult` and `FindSize` return the test, direction, level, standard deviation,
  effect, sizes and target with the answer, and their text gives them. For an uncertain effect the result also holds the
  planning distribution, but its text names only the kind. The guide must tell users to report its parameters. Methods
  that answer with one number, such as `GetPower`, hold no inputs.
- **Simulation runs the caller's code.** One function makes the data and another analyzes them. A caller can include
  dropouts, unequal variances or a rule for stopping early without a new feature here.
- **The analysis does not see the truth.** The runner keeps the assumed effect. After the run, a goal can use the result
  alone, which gives the decision rate. It can also use the result and the assumed effect, which gives the probability
  of success.
- **Goals come after the run.** The analysis returns numbers, and the caller asks how often they meet a goal. A second
  goal needs no second run.
- **Failures stay in the count.** If any study failed, the rate is `NaN` with bounds that treat each failure first as a
  miss and then as a success. Studies that never finished because the run was canceled are missing in the same way.
  `ParametricBootstrapTest` already works like this for failures. The report names these bounds apart from the Wilson
  interval, because they describe missing studies and the interval describes random error. The caller decides whether a
  fit that fails its sampler checks counts as a failure. A long Bayesian run will probably have a few, so the guide
  should show how to report the bounds in place of a rate. The runner never tries again with another seed.
- **Each study has its own random numbers.** They depend on the seed, the size and the number of the study. Adding a
  size or changing the number of workers changes no other result.
- **No automatic search by simulation.** Each rate has random error, so a search would tend to stop at a size that was
  lucky. The caller chooses the sizes and sees the whole curve with its intervals.

### What a caller might write

The names are proposals. The trial compiled and ran these calls against a prototype. The comments give its results.

```csharp
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

// Scores have a standard deviation of 10 points. A size is the number of people in each group.
var test = PlannedTTest.TwoSample(standardDeviation: 10);
double power = test.GetPower(size: 64, effect: 5);                    // 0.801
int? people = test.FindSize(target: 0.9, effect: 5).Size;             // 86
double detectable = test.FindEffect(size: 40, target: 0.8);           // 6.34 points
double narrow = test.GetProbabilityOfWidth(size: 71, width: 7);       // 0.828

// A small study of a small effect.
var small = test.GetResult(size: 20, effect: 2);
double found = small.Power;                                           // 0.095
double wrongSign = small.WrongSignRate;                               // 0.053
double exaggeration = small.Exaggeration;                             // 3.77

// The gain could be anywhere around 5 points.
var upward = PlannedTTest.TwoSample(10, AlternativeHypothesis.Greater, level: 0.025);
var plausible = new NormalDistribution(5, 3);
double success = upward.GetProbabilityOfSuccess(64, plausible);       // 0.667
int? larger = upward.FindSize(0.8, plausible).Size;                   // 148
var unreachable = upward.FindSize(0.96, plausible);                   // Size is null and Ceiling is 0.952

// A published study with a standard error of 8.1 points, if the true effect is 2 points.
var published = PlannedTTest.FromStandardError(effect: 2, standardError: 8.1);   // wrong sign 0.240
```

```csharp
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

var control = new NormalDistribution(50, 10);
var treated = new NormalDistribution(55, 10);

var curve = StudySimulation.Run(
    sizes: [40, 64, 80],
    replicates: 10_000,
    seed: 42,
    generate: (size, random) => new SimulatedStudy<(double[] Control, double[] Treated)>(
        (control.Sample(size, random), treated.Sample(size, random)), Truth: 5),
    // The exact calculation assumes equal variances. The default here is Welch's test.
    analyze: (data, study, cancellationToken) =>
        TTest.TwoSample<double, double>(data.Treated, data.Control, equalVariances: true));

foreach (var report in curve)
{
    var significant = report.GetRate(result => result.PValue <= 0.05);
    var precise = report.GetRate(result => Width(result) <= 7);
    Console.WriteLine($"{report.Size}: {significant.Rate:P1} ({significant.Lower:P1} to {significant.Upper:P1}), {precise.Rate:P1}");
}

static double Width(TTestResult result)
{
    var (lower, upper) = result.GetConfidenceInterval(0.95);
    return upper - lower;
}
```

```fsharp
open System
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions

let test = PlannedTTest.TwoSample(standardDeviation = 10.0)
let power = test.GetPower(64, 5.0)
let people = test.FindSize(0.9, 5.0).Size
let upward = PlannedTTest.TwoSample(10.0, AlternativeHypothesis.Greater, level = 0.025)
let success = upward.GetProbabilityOfSuccess(64, NormalDistribution(5.0, 3.0))

let curve =
    StudySimulation.Run(
        [| 40; 64; 80 |],
        10_000,
        42UL,
        (fun size random ->
            let control = NormalDistribution(50.0, 10.0).Sample(size, random)
            let treated = NormalDistribution(55.0, 10.0).Sample(size, random)
            SimulatedStudy(struct (control, treated), 5.0)),
        (fun (struct (control, treated)) _ _ ->
            // The exact calculation assumes equal variances. The default here is Welch's test.
            TTest.TwoSample(ReadOnlySpan<float> treated, ReadOnlySpan<float> control, equalVariances = true))
    )

for report in curve do
    let significant = report.GetRate(fun result -> result.PValue <= 0.05)
    printfn $"{report.Size}: {significant.Rate:P1}"
```

A Bayesian plan changes only the analysis. This example draws the true gain from an earlier fit. It assumes a known
standard deviation of 1, so the observed difference between the groups holds all the information.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

double[] earlierGains = Fit(difference: 0.5, size: 20, seed: 7, CancellationToken.None)["gain"].Draws();

var bayesian = StudySimulation.Run(
    sizes: [63],
    replicates: 1_000,
    seed: 42,
    generate: (size, random) =>
    {
        double gain = earlierGains[random.NextInt32(earlierGains.Length)];
        return new SimulatedStudy<double>(new NormalDistribution(gain, Math.Sqrt(2.0 / size)).Sample(random), gain);
    },
    analyze: (difference, study, cancellationToken) =>
    {
        var gain = Fit(difference, study.Size, study.AnalysisSeed, cancellationToken)["gain"];
        return gain.Probability(value => value > 0);
    });

var claims = bayesian[0].GetRate(probability => probability > 0.975);                      // Every claim of a gain.
var right = bayesian[0].GetRate((probability, gain) => probability > 0.975 && gain > 0);  // Only where it is real.

static Posterior Fit(double difference, int size, ulong seed, CancellationToken cancellationToken)
{
    var model = new Model();
    var gain = model.Parameter("gain", new Normal(0, 0.5));
    model.Observe("difference", new Normal(gain, Math.Sqrt(2.0 / size)), [difference]);
    return model.Sample(new NutsOptions(seed) { MaxDegreeOfParallelism = 1 }, cancellationToken: cancellationToken);
}
```

## Where each part goes

| Project | Additions |
| --- | --- |
| `Axiotypic.Statistics`, namespace `Distributions` | `NoncentralStudentTDistribution` and `NoncentralFDistribution`. They describe a t or F statistic when the effect is not zero |
| `Axiotypic.Statistics` | `PlannedTTest` and `PlannedProportionTest`, with their results. `StudySimulation`, with its reports |
| `Axiotypic.Statistics.Regression` | `PlannedTermTest`, for one term of a regression with normal errors |
| `Axiotypic.Statistics.Bayesian` | No new type. A sample in C# and F# shows the use of `StudySimulation` |

The runner goes in `Axiotypic.Statistics` because t tests, regressions and Bayesian models can all use it there. The
names avoid the word "design", which Modeling already uses for the matrix of predictors.

## Work in priority order

**S** is one pull request. **M** is two to four. Steps 1 and 2 do not depend on each other. Step 3 needs step 2.

### 1. Exact calculations (M)

Add each distribution with the test that needs it. The noncentral t distribution comes first, with `PlannedTTest` for
one sample, pairs and two independent samples. `PlannedProportionTest` can follow in a separate pull request, and so can
`PlannedTermTest` with the noncentral F distribution. Each kind of test has its own type, because each needs different
inputs.

`PlannedTermTest` gives power, size and the share of variation explained. It gives a wrong-sign rate and an exaggeration
only for a term with one coefficient, because several coefficients have no single sign.

`PlannedProportionTest` takes both proportions, because its power depends on where they are and not only on the
difference. It also asks whether the test pools the groups, as `CompareProportions` does, so that the plan and the
analysis use the same test. It gives power, size, wrong sign and exaggeration for one assumed pair. It cannot give a
probability of success at first, because that needs a one-sided test and the library's test of two proportions is
two-sided. A normal planning distribution could also reach below 0 or above 1. Add the one-sided test before that.

**Method.** The distribution of t under an effect is an average of normal tails over the uncertainty in the standard
deviation. The trial computed that average with `Integrate.GaussKronrod` on a logarithmic scale and split the range
where the normal tail changes. Without the scale and the split, one degree of freedom with a far critical value gave
almost zero instead of 0.0005. For a regression term, the calculation fits the model without the term to the expected
means. The squared error that remains, divided by the noise variance, says how far the F statistic moves from its usual
distribution. An error follows if the full model cannot reproduce the expected means. A plan lists the rows of a small
study, and a size is a number of copies of them, so groups keep their ratio. The noncentral F tail is a weighted sum of
beta tails. For two proportions, the calculation adds up the probability of every pair of counts that the library's own
test rejects. It therefore plans for the test that the user will run.

**Tests.** Use the [reference values](#reference-values). Compare the regression term with the t test for the same
groups. Compare each calculation with simulation of the library's own test, with `equalVariances: true` for two groups.
For proportions, run that test on every pair of counts in small groups instead, because this covers every decision.
Compare each size that a search finds with a scan of every size. Check that power equals the level when the effect is
zero, except for proportions. Check a planning distribution with a tiny spread against power at its center. Check a
large study with a wide one against an independent integral, because the power then climbs within a tiny part of the
range, where an integral can miss it. Require an error for a two-sided test in `GetProbabilityOfSuccess`. Search for
0.41 against 0.62 with a largest size of 90 and then 500, and for the 96% target of the trial. The first and last must
give different reasons for finding no size. Require `NaN` for exaggeration at an effect of zero.

**Guide.** Explain how to choose an effect, with both views from the sources. Show power over several effects and
several standard deviations, because both are guesses. Say that `GetPower` for two proportions with no difference gives
the real rate of false positives.

### 2. Simulated studies (M)

Add `StudySimulation`. Follow the rules in the [Bayesian workflow
plan](bayesian-workflow-plan.md#schedule-fits-and-retain-failures) for the order of jobs, seeds and failures, and [the
shared rules](cancellation-and-progress.md) for cancellation and progress.

- Reserve a permanent number in `RandomStreamOperation`. Take the next free one when the work starts, because open pull
  requests also add numbers.
- Derive the seed of each fit from the seed, size and number of the study. Neighboring seeds must not share fits.
- Report the rate for a goal with a Wilson interval, the numbers scheduled, completed, failed and canceled, and each
  exception.
- Report bias, interval coverage and mean width for an estimate and an interval that the caller selects. Wrong sign and
  exaggeration are averages over the studies that make a claim, so for those the caller also gives the rule for a claim.
  Report exaggeration only if every study assumes the same nonzero effect.
- Return a partial report after cancellation, as a batch of Bayesian refits already does.
- Say in the documentation how precise the rate is. At a true rate of 80%, the 95% margin is about 2.5 points with 1,000
  studies and 0.8 with 10,000. [Morris and others (2019)][morris] give the wider guidance for simulation studies.

Issue 726 has a batch model and a tutoring model. Run both through `StudySimulation` before making any other part of the
scheduling public. The [decision](#decisions) is to add nothing.

**Tests.** Match the exact power of the t test with equal variances within four standard errors. With 100,000 studies of
5 people in each group and an effect of 0.2, that allows 0.30 points. Welch's test is 0.66 points away, so the wrong
test would fail. Run on one worker and on many. Run one size alone and with others. Make one analysis throw, and cancel
in the middle. Check that the bounds contain the rate of the full run.

### 3. Bayesian planning (S)

Add a sample in C# and F# with four goals: a posterior probability above a threshold, the same where the true effect is
a gain, an interval narrower than a width, and the first and third together. The goals with a width need a model that
estimates the noise. If the noise is known, the exact width is the same in every study of one size, so the goal is
always met or never. Run the sample with one assumed effect, with a planning distribution and with draws from an earlier
fit.

**Tests.** The [closed form](#reference-values) gives the decision rate for a normal model with known noise. With 8,000
simulated studies, the standard error at 76.6% is 0.47 points. Four standard errors allow 1.9 points. The test can fail,
because a flat analysis prior would give 80.1%, which is 3.5 points away. Mark it as slow. A sharper test applies the
exact posterior to the same simulated data and compares the two decisions for each study. Allow them to differ in up to
3% of studies, because they did in 1.3% of the trial's. Also simulate a true effect of zero and report how often the
rule claims a gain. In the closed form that is 1.9% for this rule with 63 people in each group.

Test that the probability of success leaves out wrong claims. The two rates are too close to show it on their own, so
count the claims of a gain in studies whose true effect is zero or less. With 63 people in each group, a planning
distribution of Normal(0, 0.3) and 100,000 studies analyzed with the exact posterior, expect 156. Four standard errors
allow 50. A goal that ignored the true effect would leave out none.

Test the width with a model that estimates the noise and has wide priors. The share of narrow intervals should then be
close to `GetProbabilityOfWidth` for the same size.

**Then decide** whether models with groups are fast enough for this approach. Measure one before promising it in the
guide.

## Reference values

Use an exact value where there is one, and otherwise two independent programs if they exist, as the [validation
rules](numerical-validation.md#rules-for-every-reference) ask. The values below agree between the prototype, a 40-digit
integral or enumeration, and statsmodels 0.15.0 or SciPy 1.18.1. The value for Welch's test comes from two different
integrals in SciPy.

| Calculation | Value |
| --- | --- |
| Two-sided t test at 5%, 64 in each group, effect 0.5 | 0.801459557922 |
| The same with 20 in each group and an effect of 1 | 0.868953027724 |
| The same with 5 in each group and an effect of 0.2 | 0.059042634254 |
| The last one with Welch's test | 0.052431562414 |
| F test at 5% for four equal groups, 180 people, f = 0.25 | 0.803986912865 |
| Pooled z test of 0.2 and 0.4 at 5%, 80 in each group | 0.8009468753 |
| The same test of 0.5 and 0.5, 13 in each group | 0.0756 |
| The same test of 0.5 and 0.5, 2 in each group | 0.125 |

Printed sources give a check that shares no code with ours. Use Gelman and Carlin's examples for wrong sign and
exaggeration, and Cohen's Table 2.3.5 for t tests. Allow for their rounding.

For the Bayesian rule, let the estimate have variance *v* and the analysis prior be Normal(0, *s*²). The posterior mean
is *k* times the estimate, with *k* = *s*² / (*s*² + *v*), and the posterior variance is *kv*. The rule with a threshold
of 0.975 claims a gain when the estimate is above 1.96 × √(*v* / *k*). If the planning distribution is Normal(*m*,
*t*²), the estimate is Normal(*m*, *t*² + *v*), which gives the decision rate. For 63 people in each group, *s* = 0.5,
*m* = 0.5 and *t* = 0, the rate is 0.7659. With *t* = 0.3 it is 0.6445. Twenty million simulated estimates gave 0.7660
and 0.6446. The probability of success adds up the same chance only over true effects above zero. With *t* = 0.3 it is
0.6442.

## Later or elsewhere

| Topic | Where it belongs |
| --- | --- |
| Exact test of one proportion | Add the test first. The library should not plan a test that it cannot run |
| Welch's test, and t tests with unequal variances | Simulation in step 2 |
| Unequal groups with equal variances | `PlannedTermTest` in step 1, with rows in the ratio of the groups |
| Updating the size when early data show the real standard deviation | A later design. Vankelecom and others describe an internal pilot study |
| Boundaries for stopping early | A later design. Step 2 can measure how a chosen rule performs, but it does not choose the rule |
| Showing that an effect is too small to matter | A goal in step 2, that the interval lies inside a chosen range. An exact form can follow once the library has the test |
| Saving simulated studies and reading them again | `StudySimulation.Save` and `Load`, for [issue 726](https://github.com/axiotypic/axiotypic-dotnet/issues/726) |
| Spreading simulations over several computers | Outside this plan |

## Decisions

| Decision | Proposal | Reason and alternative |
| --- | --- | --- |
| Order | Exact calculations first | They are fast, have published answers and give simulation something to match. If users mainly plan studies of pupils in classes, or with more than two measurements of each person, start with step 2, because no formula here covers those |
| Public runner | Yes, in `Axiotypic.Statistics` | Issue 726 waits until a second model needs a runner, and names Modeling and Bayesian as its home. In the trial, t tests and Bayesian fits used the same one. The alternative is to keep it inside a sample |
| Other parts of the scheduling | Keep them in the [Simulations sample][simulations] | The [tutoring models][tutoring-test] and the [batch models][batch-test] need only `StudySimulation`. For the same data and seed, a tutoring fit gives the same numbers with it as with the scheduler of the sample. Two models of the same data get one run each with the same seed, so a failure of one cannot hide a result of the other. To repeat one study, a caller makes its data again from its random stream. The sample also plans second attempts, marks data that cannot be analyzed, and refuses seeds that two fits share. A caller can use another seed for the first and throw an exception for the second. The third matters when someone reads saved runs again, so `Save` and `Load` refuse two reports with the same size and seed. Within one simulation, each study has a seed of its own. Two models of one study share it, which does no harm because each rate comes from the fits of one model |
| Issue 726 | Its known-answer experiment becomes the test in step 3 | It also asks for saving and reading runs again, which `StudySimulation.Save` and `Load` do |
| Two-sided tests with a planning distribution | Refuse them | A caller can use one side at half the level. The alternative is to accept them and count only the direction that the caller names |
| A failed study | The rate becomes `NaN`, with bounds | The alternative is a rate over completed studies, which can mislead if hard datasets fail more often |

[cohen]: https://doi.org/10.4324/9780203771587
[correll]: https://doi.org/10.1016/j.tics.2019.12.009
[fda]: https://www.fda.gov/media/190505/download
[gelman]: https://doi.org/10.1177/1745691614551642
[hoenig]: https://doi.org/10.1198/000313001300339897
[kruschke]: https://doi.org/10.3758/s13423-016-1221-4
[kunzmann]: https://doi.org/10.1080/00031305.2021.1901782
[morris]: https://doi.org/10.1002/sim.8086
[simulations]: ../bayesian/samples/Simulations/README.md
[tutoring-test]: ../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/Samples/TutoringStudiesTests.cs
[batch-test]: ../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/BatchStudiesTests.cs
[vankelecom]: https://doi.org/10.5334/pb.1318
