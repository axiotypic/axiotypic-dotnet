# Can simple rules name the cause of a poor fit?

This trial supports the [proposal for diagnosis](../bayesian-diagnosis.md). It fits models with one known fault, reads
signals from each fit and its model graph, and applies a fixed set of rules. It then asks whether the rules name the
fault, whether the usual first step repairs it, and whether the intended fix does.

**Result.** The rules named the cause in 86 of 88 faulty fits of the kind used to set them. On models written later they
named it in 30 of 56. The rules are good enough to show that the signals exist. They are not good enough to ship.

## Run it

```shell
dotnet run --file docs/bayesian-diagnosis/Trial.cs -c Release -- known 201 8
```

Replace `known 201 8` with one of these to write the other files. `tables docs/bayesian-diagnosis` prints the tables
on this page. Each command takes one to four minutes on four cores.

| Arguments | File |
| --- | --- |
| `known 201 8` | [known.csv](known.csv) |
| `unseen 201 8` | [unseen.csv](unseen.csv) |
| `forms 1 6` and `forms 101 6` | [forms-first.csv](forms-first.csv) and [forms-fresh.csv](forms-fresh.csv) |
| `library 1 6` | [library.csv](library.csv) |
| `selection 1 120` | [selection.csv](selection.csv) |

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

- One author wrote the faults, fixes and rules. That favors the rules.
- Eight datasets for each case give wide ranges. A count of 8 of 8 allows a true rate as low as 63% (95% exact
  interval).
- The models have at most 32 parameters.
- Two fixes, for the year and for the mixture, also change a prior. They do not show that new coordinates alone suffice.
