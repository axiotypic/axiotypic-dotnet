# Can simple rules name the cause of a poor fit?

This trial supports the [proposal for diagnosis](../bayesian-diagnosis.md). It fits models with one known fault, reads
signals from each fit and its model graph, and applies a fixed set of rules. It then asks whether the rules name the
fault, whether the usual first step repairs it, and whether the intended fix does.

**Result.** The rules named the cause in 86 of 88 faulty fits of the kind used to set them. On models written later they
named it in 30 of 56. On examples from a published article they were right for 33 of 88, and for none of the 44 that
failed the sampling checks. The rules are good enough to show that the signals exist. They are not good enough to ship.
Two checks that need no rule for the kind of model did better.

## Run it

```shell
dotnet run --file docs/bayesian-diagnosis/Trial.cs -c Release -- known 201 8
```

Replace `known 201 8` with one of these to write the other files. `tables docs/bayesian-diagnosis` prints the tables
on this page. Most commands take one to four minutes on four cores. `published`, `chains` and `pilot` take longer.

| Arguments | File |
| --- | --- |
| `known 201 8` | [known.csv](known.csv) |
| `unseen 201 8` | [unseen.csv](unseen.csv) |
| `published 201 8 golf_data_new.txt` | [published.csv](published.csv) |
| `golf 201 20 golf_data_new.txt` | [golf.csv](golf.csv) |
| `chains 201 8 golf_data_new.txt` | [chains.csv](chains.csv) |
| `pilot 201 8 golf_data_new.txt` | [pilot.csv](pilot.csv) |
| `forms 1 6` and `forms 101 6` | [forms-first.csv](forms-first.csv) and [forms-fresh.csv](forms-fresh.csv) |
| `library 1 6` | [library.csv](library.csv) |
| `selection 1 120` | [selection.csv](selection.csv) |

The last argument is the path to a copy of the larger golf dataset from the [Stan case study][golf]. This folder does
not copy it, because our [rule on real data](../numerical-validation.md#where-real-data-comes-from) asks for agreement
first. Without the path the golf experiment stops, and the others leave out the model of angle and distance.

Each fit uses four chains, 500 warm-up steps, 1,000 draws for each chain and the default target acceptance of 0.9,
unless its row says otherwise. *Passed* means that `CheckSampling` found nothing at its default limits. *ESS per 1,000
gradients* is the lowest bulk effective sample size over all quantities, divided by the number of leapfrog steps after
warm-up. It measures the information that each unit of work buys, and does not depend on the speed of the
computer. The tables show the median over the fits of a row.

The trial reads the model graph through library internals, because no public call returns it.

## How the rules were set

1. Three datasets for each [known fault](Faults.cs) set the signals and limits in [Signals.cs](Signals.cs).
2. The [unseen models](UnseenFaults.cs) were written before the rules read any of them.
3. A first evaluation used datasets 101 to 108. The rules named 86 of 88 known faults and 39 of 56 unseen ones.
4. That run exposed an error in one signal, the share of a correlated direction that the data narrowed. The twin
   predictors should give about 0.05 and gave 0.13 to 0.83. A separate exact calculation showed that the sampler was
   right and the signal was wrong.
5. The signal was corrected, no limit changed, and datasets 201 to 208 gave the tables below.

The unseen models are therefore no longer unseen for that one signal. The rules were not tuned further, because each
repair would fit them to these models.

## Known faults

*Target 0.99* raises target acceptance. *Longer* uses four times as many steps and draws.

| Fault | Change | Passed | ESS per 1,000 gradients | Causes named |
| --- | --- | --- | --- | --- |
| None | | 8 of 8 | 142 | none 8 |
| Centered groups, weak data | | 0 of 8 | 0.837 | noncenter 8 |
| | Target 0.99 | 0 of 8 | 0.301 | noncenter 8 |
| | Noncentered | 8 of 8 | 37.7 | none 8 |
| Noncentered groups, strong data | | 0 of 8 | 0.0922 | center 8 |
| | Longer | 0 of 8 | 0.189 | center 8 |
| | Centered | 8 of 8 | 125 | none 8 |
| Year as a predictor, not centered | | 0 of 8 | 0.135 | correlated 8 |
| | Target 0.99 | 0 of 8 | 0.0309 | correlated 8 |
| | Year minus its mean, new prior | 8 of 8 | 118 | none 8 |
| Only the sum of two parameters matters | | 0 of 8 | 0.133 | not identified 8 |
| | Target 0.99 | 0 of 8 | 0.0455 | not identified 8 |
| | One parameter | 8 of 8 | 114 | none 8 |
| A predictor separates all outcomes, Cauchy priors | | 0 of 8 | 0.829 | heavy prior 8 |
| | Target 0.99 | 0 of 8 | 0.548 | heavy prior 8 |
| | Normal priors | 8 of 8 | 89.8 | none 8 |
| Mixture of two groups with free labels | | 0 of 8 | 0.369 | separate modes 8 |
| | Longer | 0 of 8 | 0.0966 | separate modes 8 |
| | Ordered means | 8 of 8 | 62.1 | none 8 |
| Cauchy prior, little data | | 1 of 8 | 6.67 | heavy prior 7, none 1 |
| | Target 0.99 | 3 of 8 | 4.13 | heavy prior 5, none 3 |
| | Normal prior | 8 of 8 | 219 | none 8 |
| 100 steps and 100 draws | | 0 of 8 | 20.4 | run longer 8 |
| | Default length | 8 of 8 | 24.7 | none 8 |
| Poisson for counts that vary more | | 8 of 8 | 106 | wrong spread 8 |
| | Negative binomial | 8 of 8 | 144 | none 8 |
| Normal for data with four outliers | | 8 of 8 | 134 | extreme values 7, none 1 |
| | Student t | 8 of 8 | 104 | none 8 |
| Prior ten standard deviations from the data | | 8 of 8 | 106 | prior conflict 8 |
| | Prior near the data | 8 of 8 | 108 | none 8 |

Raising target acceptance made 3 of 40 fits pass. All three had a Cauchy prior and little data. Running four times
longer made none of 16 pass. The intended fix made 88 of 88 pass.

The mixture shows a danger. In the first evaluation all four chains of one fit settled near the same peak. The fit
passed every check, and running longer could not show the other peak.

## Unseen models

| Fault | Change | Passed | ESS per 1,000 gradients | Causes named |
| --- | --- | --- | --- | --- |
| Success rates in 12 small groups, centered | | 0 of 8 | 1.55 | noncenter 6, unknown 2 |
| | Noncentered | 7 of 8 | 20.8 | none 6, unknown 1, wrong spread 1 |
| 100 rows in each group, noncentered | | 0 of 8 | 0.456 | center 8 |
| | Centered | 8 of 8 | 173 | none 8 |
| Two predictors that are nearly equal | | 0 of 8 | 0.351 | correlated 4, not identified 4 |
| | One predictor | 8 of 8 | 137 | none 8 |
| Only the product of two parameters matters | | 0 of 8 | 0.0801 | unknown 5, run longer 3 |
| | One of them positive | 0 of 8 | 3.85 | unknown 5, run longer 3 |
| Centered groups and a year, both faults | | 0 of 8 | 0.00754 | noncenter+correlated 4, correlated 3, noncenter+not identified 1 |
| | Year fixed only | 0 of 8 | 2.11 | noncenter 5, unknown 2, run longer 1 |
| | Groups fixed only | 0 of 8 | 0.0211 | center 3, correlated 3, not identified 2 |
| | Both fixed | 8 of 8 | 39.2 | none 8 |
| Straight line for a curve | | 8 of 8 | 154 | none 8 |
| | Squared term | 8 of 8 | 65.8 | none 8 |
| Poisson for counts with extra zeros | | 8 of 8 | 105 | wrong spread 8 |
| | Negative binomial | 8 of 8 | 120 | none 8 |
| None, Poisson regression | | 8 of 8 | 98 | none 8 |

The 56 faulty fits split into 30 right, 4 right about one of two faults, 7 "unknown", 7 with the wrong cause and 8 where
the rules found nothing.

- **Curve.** The checks look at the spread, the largest and the smallest value. None of them can see a curve. This miss
  was expected.
- **Product of two parameters.** Both signs can flip together, so there are two peaks. In five fits R-hat was above 1.5,
  but single chains had not settled, and the rule asks for that. In the other three R-hat was below 1.03, as when all
  chains stay on one side. The rules then said "run longer", which would hide the second peak.
- **The fix for that product was wrong.** Making one parameter positive removed a peak. The data still fix only the
  product, so sampling stayed slow. One parameter for the product should work, but the trial did not test it.
- **Nearly equal predictors.** The right answer is "not identified". The signal could not be computed in four fits,
  because the scale parameter joined the correlated direction. The rule then fell back to "correlated".
- **Two faults.** After the groups were fixed, three fits led to the advice "center", which undoes the fix.

Over both tables 152 fits had no known fault. The rules raised two alarms, both for success rates in small groups. One
fit failed `CheckSampling` for no known reason. The other had a spread that only 0.7% of simulated datasets fell below.

[Power-scaling sensitivity](../../bayesian/Priors.md) alone would not find a conflict between prior and data. Both of
its numbers were above 0.05 in 49 of the 143 sound fits that had them, because many small models depend on their priors.
The rule also asks whether the observed mean is extreme under the prior.

## Examples from "Bayesian workflow"

[Gelman and colleagues][article] describe models that fail and say why. We wrote these models after the rules were
fixed, and we changed no rule. The faults come from people who never saw the rules, but we chose which to include and
wrote the code. We also changed one case after a first look. Data simulated from the article's last golf model had two
real peaks, unlike the published data, so that case reads the published file instead.

| Fault and section | Change | Passed | ESS per 1,000 gradients | Causes named |
| --- | --- | --- | --- | --- |
| Straight line in log odds for putts by distance (10.1) | | 8 of 8 | 29.9 | wrong spread 8 |
| | Angle only | 8 of 8 | 111 | none 8 |
| Angle only, when distance errors matter too (10.2) | | 8 of 8 | 114 | wrong spread 8 |
| | Angle and distance | 8 of 8 | 32.8 | none 8 |
| Angle and distance on the published putts (10.4) | | 2 of 8 | 0.204 | correlated 4, unknown 2, wrong spread 2 |
| | Target 0.99 | 1 of 8 | 0.0641 | correlated 4, unknown 3, wrong spread 1 |
| | Longer | 2 of 8 | 0.0449 | unknown 4, correlated 2, wrong spread 2 |
| | Starts from the prior | 1 of 8 | 0.0648 | unknown 6, correlated 1, wrong spread 1 |
| | Starts near the answer | 7 of 8 | 27 | wrong spread 7, unknown 1 |
| | Extra error for each distance | 8 of 8 | 34.1 | none 8 |
| Planet's orbit, default starts (11.2) | | 0 of 8 | 0.812 | separate modes 6, unknown 2 |
| | Starts from the prior | 0 of 8 | 1.08 | unknown 4, separate modes 4 |
| | Starts within ±0.5 on the log scale | 8 of 8 | 116 | none 8 |
| None: two exponentials with rates 0.1 and 2 (5.9) | | 8 of 8 | 21.9 | none 8 |
| Rates 0.1 and 0.2, wide priors (5.9) | | 2 of 8 | 17.8 | unknown 6, none 2 |
| | Target 0.99 | 0 of 8 | 1.35 | unknown 7, run longer 1 |
| | Normal(0, 1) priors | 0 of 8 | 0.139 | unknown 6, run longer 2 |
| Two values for a mean and a spread (5.10) | | 0 of 8 | 0.421 | unknown 8 |
| | Target 0.99 | 0 of 8 | 0.0732 | unknown 8 |
| | Eight values | 8 of 8 | 68.6 | none 8 |
| An effect for each row (5.1) | | 0 of 8 | 0.219 | unknown 6, noncenter 2 |
| | Target 0.99 | 0 of 8 | 0.0786 | unknown 5, noncenter 3 |
| | No row effects | 8 of 8 | 131 | none 8 |
| Normal for skewed values (6.1) | | 8 of 8 | 138 | extreme values 7, none 1 |
| | Log-normal | 8 of 8 | 137 | none 8 |
| One rate for batches that vary (6.1) | | 8 of 8 | 105 | wrong spread 8 |
| | Beta-binomial | 8 of 8 | 136 | none 8 |
| Two groups that the model leaves out (6.1) | | 8 of 8 | 108 | none 8 |
| | A rate for each group | 8 of 8 | 162 | none 8 |
| Two clusters and a Student t (book) | | 0 of 8 | 0.536 | separate modes 8 |

The faulty originals make 88 fits. The rules were right for 33 of them. For 14 they said "separate modes", which is true,
but their advice to order the parts or fix a sign does not suit those models. They said "unknown" for 24, named a wrong
cause for 6 and found nothing in 11. The 80 sound fits raised no alarm.

The kind of fault matters more than the total. The rules named the misfit in 33 of the 44 faulty fits that passed the
sampling checks. We counted "extreme values" as right for the skewed data. In the 44 that failed the sampling checks,
they gave the right advice in none.

- **Groups that the model leaves out.** The article uses this example to show that a check must look at each group. The
  rules look only at the whole, so they missed it every time.
- **An effect for each row.** The rules twice advised the noncentered form. A separate check found that it fails too, in
  8 of 8 fits.
- **Normal(0, 1) priors did not repair the exponentials.** The book's own output for that model shows an R-hat of 1.05
  and an ESS of 113, which our checks would also fail. The priors keep the rates in a sensible range, and the data still
  do not separate the two curves.

### Is it the misfit or the starting points?

The article fits putts by distance with a model of the golfer's angle and distance errors. The binomial version mixes
badly. The article blames misfit, and adds an error term for each distance. The [book of the same name][book] says that
the chains find several peaks, and starts them near the answer instead.

We changed one thing at a time. *Simulated* data come from the fitted model, with the same distances and numbers of
putts, so they have no misfit. *Near* starts lie within a factor of 1.6 of a rough guess.

| Data | Starts | Passed |
| --- | --- | --- |
| Published | Default | 2 of 20 |
| Published | From the prior | 6 of 20 |
| Published | Near | 18 of 20 |
| Simulated | Default | 20 of 20 |
| Simulated | From the prior | 20 of 20 |
| Simulated | Near | 19 of 20 |

Both explanations are half right. The fit fails often only when the data do not suit the model *and* the chains start
far away. Better starts repair the sampling and leave the misfit in place, so a pass here is not the end of the work.

The book also suggests drawing starts from the prior. That did not help much here. The prior allows angle errors near
1 radian, and the answer is near 0.013.

Our fits agree with the published estimates. The binomial model gives an angle error of 0.76 degrees, as in the book. The
model with the extra error gives 1.02 degrees, a distance error of 0.08 and an extra error of 0.003, as in the article.

That extra error has a weakness of its own. If every putt from some distance goes in, the error can shrink toward zero
without limit, and the density keeps rising. A separate check, not in these files, fitted four simulated datasets of that
kind. The error fell below 1e-14 in each, and no fit passed. The published data have misses at every distance.

### Which kind of disagreement?

When chains disagree, the present rules say "separate modes" and suggest an order or a sign. That is wrong for a chain
that is stuck far from the answer. Two numbers separate the cases:

- **The gap** between the highest and lowest mean log density of the chains.
- **The row R-hat**, the largest R-hat over the log likelihoods of the rows. It is near 1 when all chains predict the
  same data.

We set the limits before the first run of this experiment, but had already seen the gaps of one planet fit and some
golf fits. For an R-hat above 1.1, a gap above 20 means *stuck*. If each chain has settled, a row R-hat below 1.05 means
*same predictions* and a higher one means *two answers*.

| Fault | Failed | R-hat above 1.1 | Named | Gap in log density | Row R-hat | Passed on simulated data |
| --- | --- | --- | --- | --- | --- | --- |
| Mixture with free labels | 8 of 8 | 8 | same predictions 8 | 0.0586 to 0.164 | 1.002 to 1.005 | Not run |
| Product whose signs can flip | 8 of 8 | 5 | none 5 | 0.0685 to 0.446 | 1.001 to 1.002 | Not run |
| Two clusters and a Student t | 8 of 8 | 8 | two answers 8 | 0.4 to 3.87 | 1.529 to 1.739 | 8 of 8 |
| Planet's orbit | 8 of 8 | 8 | stuck 8 | 360,500 to 401,200 | 2.287 to 3.604 | 0 of 8 |
| Golf, angle and distance | 6 of 8 | 6 | stuck 6 | 144,900 to 214,000 | 1.593 to 3.046 | 6 of 6 |
| An effect for each row | 8 of 8 | 6 | stuck 4, none 2 | 15.3 to 40.2 | 1.037 to 1.214 | 0 of 8 |
| Two values | 8 of 8 | 5 | none 5 | 1.28 to 3.65 | 1.128 to 1.647 | 1 of 8 |
| Exponentials with close rates | 6 of 8 | 0 | | | | 2 of 6 |
| Centered groups, weak data | 8 of 8 | 4 | none 4 | 3.59 to 9.83 | 1.053 to 1.186 | 0 of 8 |
| Year not centered | 8 of 8 | 0 | | | | 0 of 8 |
| Only a sum matters | 8 of 8 | 0 | | | | 0 of 8 |
| A predictor separates all outcomes | 8 of 8 | 0 | | | | 0 of 8 |

- **The three kinds separated in all 30 fits of the four cases they were meant for.** The gaps were below 4 for real
  peaks and above 100,000 for stuck chains.
- **The limit of 20 is too low.** It called four fits with an effect for each row stuck. Their gaps were 21 to 40. That
  model has 53 parameters, and its log density varies more. We report this and did not move the limit.
- **The row R-hat finds the flipped signs that the first rules missed.** It was at most 1.002 in all five fits, although
  their chains had not settled. We saw this only afterwards, so it needs a new test.

### Does the trouble need the real data?

After a failed fit, take one draw from the chain with the highest log density. Simulate a dataset from it, and fit the
same model with the same settings and starts. If that fit passes, misfit is part of the cause. If it fails, look at the
form, the priors or the starts. The last column above shows the result.

This fit passed after all 14 failures where the data did not suit the model. It passed after 3 of 62 failures with
another cause. The check costs one more fit and needs no rule for the kind of model. The golf example gave us the idea,
so only the 8 failures with two answers are a fair test of the first number.

### Is a short pilot enough?

The article advises to fit fast and fail fast. A pilot here has 200 warm-up steps and 200 draws for each chain. It
raises an alarm for any divergence or depth limit hit, or an R-hat above 1.1.

Over all three tables, the pilot raised an alarm for 131 of the 156 full fits that failed, and for 1 of the 308 that
passed. It named the same causes as the full fit in 125 of the 156. It uses 27% of the steps and draws, and the article
notes that bad fits also take the longest.

The pilot missed 25. Ten came from the product of two parameters and seven from the exponentials with close rates. So a
quiet pilot is a reason to go on, and not a reason to stop checking.

## Which form suits a hierarchy

Each of 8 or 30 groups has a mean drawn from a normal distribution with standard deviation 1. Rows have variance 1.
The *data share* is one minus the variance left in each group effect, divided by the variance between groups. It
is near 1 when a group's own rows settle its effect.

This table shows the new datasets, numbered 101 to 106. The [first set](forms-first.csv) looks much the same.

| Groups | Rows per group | Data share | Centered passed | Noncentered passed | Centered ESS / noncentered ESS |
| --- | --- | --- | --- | --- | --- |
| 8 | 0.25 | 0.451 | 0 of 6 | 6 of 6 | 0.0487 |
| 8 | 0.5 | 0.52 | 1 of 6 | 6 of 6 | 0.0817 |
| 8 | 1 | 0.615 | 1 of 6 | 6 of 6 | 0.289 |
| 8 | 2 | 0.722 | 1 of 6 | 5 of 6 | 0.425 |
| 8 | 4 | 0.839 | 2 of 6 | 4 of 6 | 1.97 |
| 8 | 8 | 0.903 | 5 of 6 | 5 of 6 | 4.73 |
| 8 | 16 | 0.946 | 6 of 6 | 3 of 6 | 12.6 |
| 8 | 64 | 0.986 | 6 of 6 | 0 of 6 | 39.7 |
| 8 | 256 | 0.996 | 6 of 6 | 0 of 6 | 95.7 |
| 30 | 0.25 | 0.253 | 0 of 6 | 5 of 6 | 0.0464 |
| 30 | 0.5 | 0.315 | 0 of 6 | 6 of 6 | 0.146 |
| 30 | 1 | 0.487 | 2 of 6 | 6 of 6 | 0.368 |
| 30 | 2 | 0.67 | 6 of 6 | 6 of 6 | 1.3 |
| 30 | 4 | 0.819 | 6 of 6 | 6 of 6 | 2.96 |
| 30 | 8 | 0.898 | 6 of 6 | 5 of 6 | 8.12 |
| 30 | 16 | 0.944 | 6 of 6 | 1 of 6 | 19.7 |
| 30 | 64 | 0.985 | 6 of 6 | 0 of 6 | 78 |
| 30 | 256 | 0.996 | 6 of 6 | 0 of 6 | 360 |

A quarter of a row stands for a group mean with variance 4. Suppose a rule centers above a limit on the data share. On
the first set a limit of 0.7 chose the faster form most often. On the new set:

| Center above a share of | Faster form chosen | Mean efficiency kept | Lowest efficiency kept |
| --- | --- | --- | --- |
| 0, always centered | 67 of 108 | 0.703 | 0.00227 |
| 0.5 | 89 of 108 | 0.881 | 0.0101 |
| 0.7 | 100 of 108 | 0.97 | 0.11 |
| 0.8 | 97 of 108 | 0.958 | 0.11 |
| 0.9 | 85 of 108 | 0.879 | 0.125 |
| Never centered | 41 of 108 | 0.492 | 0.00181 |

*Efficiency kept* divides the ESS per gradient of the chosen form by that of the faster one. The rules above used a
limit of 0.5 and were not changed.

Both forms have the same posterior. In the 65 pairs where both passed, the gap between their means of `τ` had a root
mean square of 1.0 standard errors, and the largest was 2.4. Chance predicts about that.

## `GroupEffects`

The library's `GroupEffects` always uses the noncentered form. This test has 30 groups with a random intercept, and
default settings.

| Rows per group | Form | Passed | Steps per draw |
| --- | --- | --- | --- |
| 1 | `GroupEffects` | 6 of 6 | 16 |
| 1 | Centered | 1 of 6 | 18.9 |
| 4 | `GroupEffects` | 6 of 6 | 14.8 |
| 4 | Centered | 6 of 6 | 9.55 |
| 16 | `GroupEffects` | 1 of 6 | 16.1 |
| 16 | `GroupEffects`, four times longer | 6 of 6 | 15.9 |
| 16 | Centered | 6 of 6 | 8.85 |
| 64 | `GroupEffects` | 0 of 6 | 23.8 |
| 64 | `GroupEffects`, four times longer | 4 of 6 | 23.1 |
| 64 | Centered | 6 of 6 | 8.5 |

Here the present advice to run longer does help. At 64 rows it costs about 11 times as many gradients after
warm-up as the centered form, and two of six fits still fail.

## Search with a useless predictor

The response is noise with 40 rows. A search tries predictors that are also noise, one at a time, and keeps the one with
the best leave-one-out score. That score adds up the log of the density that the model gives to each row when the row is
left out. Higher is better. The gain compares it with a model without a predictor. *New rows* are 4,000 fresh ones,
scaled to 40.

| Predictors tried | Estimated gain | Gain on new rows | Best beat no predictor | Gain above 2 standard errors | Worse on new rows |
| --- | --- | --- | --- | --- | --- |
| 1 | -0.54 ± 0.08 | -0.52 ± 0.09 | 17 of 120 | 0 | 101 |
| 5 | 0.50 ± 0.09 | -1.46 ± 0.11 | 77 of 120 | 0 | 120 |
| 10 | 0.92 ± 0.09 | -1.87 ± 0.11 | 103 of 120 | 0 | 120 |
| 20 | 1.65 ± 0.12 | -2.65 ± 0.16 | 118 of 120 | 1 | 120 |
| 40 | 2.26 ± 0.12 | -3.24 ± 0.16 | 120 of 120 | 1 | 120 |

The numbers after ± are standard errors over 120 searches. With one predictor the score is honest. The more the search
tries, the better the winner looks and the worse it is.

## Limits

- One author wrote the rules, the code and most faults. That favors the rules.
- The two new checks came from the published examples, which favors them there.
- Eight datasets for each case give wide ranges. A count of 8 of 8 allows a true rate as low as 63% (95% exact
  interval).
- The models have at most 32 parameters.
- Two fixes, for the year and for the mixture, also change a prior. They do not show that new coordinates alone suffice.

[article]: https://arxiv.org/abs/2011.01808
[book]: https://avehtari.github.io/Bayesian-Workflow/
[golf]: https://mc-stan.org/learn-stan/case-studies/golf.html
