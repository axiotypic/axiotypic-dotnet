# Can simple rules name the cause of a poor fit?

This trial supports the [proposal for diagnosis](../bayesian-diagnosis.md). It fits models with one known fault, reads
signals from each fit and its model graph, and applies a fixed set of rules. It then asks whether the rules name the
fault, whether the usual first step repairs it, and whether the intended fix does.

**Result.** The rules named the cause in 86 of 88 faulty fits of the kind used to set them. On models written later they
named it in 30 of 56. On examples from a published article they were right for 33 of 88, and for none of the 45 that
failed the sampling checks. The rules are good enough to show that the signals exist. They are not good enough to ship.
Two checks that need no rule for the kind of model gave useful evidence, but neither names a cause by itself.

## Run it

```shell
dotnet run --file docs/bayesian-diagnosis/Trial.cs -c Release -- known 201 8
```

Replace `known 201 8` with one of these to write the other files. `tables docs/bayesian-diagnosis` prints the tables on
this page. Most commands take one to four minutes on four cores. `published`, `chains`, `pilot`,
`calibration`, `faults` and the four `loop` commands take longer.

| Arguments | File |
| --- | --- |
| `known 201 8` | [known.csv](known.csv) |
| `unseen 201 8` | [unseen.csv](unseen.csv) |
| `published 201 8 golf_data_new.txt` | [published.csv](published.csv) |
| `golf 201 20 golf_data_new.txt` | [golf.csv](golf.csv) |
| `starts 201 6` | [starts.csv](starts.csv) |
| `chains 201 8 golf_data_new.txt` | [chains.csv](chains.csv) |
| `pilot 201 8 golf_data_new.txt` | [pilot.csv](pilot.csv) |
| `forms 1 6` and `forms 101 6` | [forms-first.csv](forms-first.csv) and [forms-fresh.csv](forms-fresh.csv) |
| `refits 101 6` | [refits.csv](refits.csv) |
| `repairs 201 12` | [repairs.csv](repairs.csv) |
| `depth 201 8` | [depth.csv](depth.csv) |
| `calibration` | [calibration.csv](calibration.csv) |
| `faults 2001 10` | [faults.csv](faults.csv) |
| `library 1 6` | [library.csv](library.csv) |
| `rule 301 8` | [forms-rule.csv](forms-rule.csv) |
| `slopes 401 8` | [slopes-rule.csv](slopes-rule.csv) |
| `slope-repairs 401 8` | [slope-repairs.csv](slope-repairs.csv) |
| `selection 1 120` | [selection.csv](selection.csv) |
| `loop 2301 10` | [loop-faults.csv](loop-faults.csv) |
| `loop-crossed 2301 40` | [loop-crossed.csv](loop-crossed.csv) |
| `loop-forms 501 8` | [loop-forms.csv](loop-forms.csv) |
| `loop-peaks 2301 200` | [loop-peaks.csv](loop-peaks.csv) |

The last argument is the path to a copy of the larger golf dataset from the [Stan case study][golf]. This folder does
not copy it, because our [rule on real data](../numerical-validation.md#where-real-data-comes-from) asks for agreement
first. Without the path the golf experiment stops, and the others leave out the model of angle and distance.

Each fit uses four chains, 500 warm-up steps, 1,000 draws for each chain and the default target acceptance of 0.9,
unless its row says otherwise. *Passed* means that `CheckSampling` found nothing at its default limits. *ESS per 1,000
gradients* is the lowest bulk effective sample size over all quantities, divided by the number of leapfrog steps after
warm-up. It measures the information that each unit of work buys, and does not depend on the speed of the computer. The
tables show the median over the fits of a row.

The files come from .NET 11.0.1, Release build, on Linux x64 with an Intel Xeon processor. Another platform rounds
differently, so a fit near a limit can pass on one and fail on the other. A reviewer ran one dataset on Windows x64. The
fit with a Cauchy prior on dataset 201 passed there and failed here. Compare totals across datasets, and not single
fits.

The files `repairs.csv`, `depth.csv` and `starts.csv` came later, after a [change to the sampler][sampler-change]. The
same seed now gives other draws, so compare fits within one of these files, and not with the older ones.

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

A review later found an error in the check for a wrong spread. With discrete data it did not count simulated spreads
equal to the observed one, so a set of zeros looked wrong even when almost every simulated set was also zeros. The files
here come from the corrected check. No named cause changed.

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

A repair needs a fit that failed before. Pairing each change with the original fit on the same dataset gives:

| Change | Failed first | Repaired |
| --- | --- | --- |
| Target 0.99, five faults | 39 | 2 |
| The intended fix, same five faults | 39 | 39 |
| Four times longer, two faults | 16 | 0 |
| The intended fix, all faults | 63 | 63 |

Both repairs by target acceptance had a Cauchy prior and little data. No fit that passed before failed after a change.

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
fit failed `CheckSampling` for no known reason. In the other, only 0.8% of simulated datasets had a spread as small as
the observed one.

[Power-scaling sensitivity](../../bayesian/Priors.md) alone would not find a conflict between prior and data. Both of
its numbers were above 0.05 in 49 of the 143 sound fits that had them, because many small models depend on their priors.
The rule also asks whether the observed mean is extreme under the prior.

## A higher depth limit

A trajectory stops after 10 doublings by default, which allows 1,023 steps. We fitted six faults that had reached this
limit again, with a limit of 10 and of 12. The higher one allows 4,095 steps. The table covers the fits that reached the
limit of 10. The noncentered groups with strong data no longer did. We left out the golf model and the one with two faults.

| Fault | Fits | Passed with 12 | Passed with the intended fix | Steps per draw, limit 10 | Limit 12 | Fix |
| --- | --- | --- | --- | --- | --- | --- |
| Year not centered | 8 | 6 | 8 | 634 | 1,030 | 5.83 |
| Two predictors that are nearly equal | 8 | 8 | 8 | 726 | 896 | 5.65 |
| Only the sum of two parameters matters | 8 | 1 | 8 | 378 | 568 | 3.22 |
| A predictor separates all outcomes, Cauchy priors | 6 | 0 | 6 | 45.2 | 40.1 | 5.63 |
| 100 rows in each group, noncentered | 1 | 0 | 1 | 132 | 135 | 7 |

The higher limit repaired 15 of 31 fits, and the intended fix repaired all 31. A longer path can cross a narrow posterior,
so a higher limit can help, but it costs much more. With the year, each draw took 1,030 steps, against 6 after centering.
So the advice names the change to the model first, and the depth limit last.

## Examples from "Bayesian workflow"

[Gelman and colleagues][article] describe models that fail and say why. We wrote these models after the rules were
fixed, and we changed no limit. The faults come from people who never saw the rules, but we chose which to include and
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
| None: two exponentials with rates 0.1 and 2 (5.9) | | 8 of 8 | 22.4 | none 8 |
| Rates 0.1 and 0.2, wide priors (5.9) | | 1 of 8 | 8.55 | unknown 7, none 1 |
| | Target 0.99 | 1 of 8 | 1.32 | unknown 7, none 1 |
| | Normal(0, 1) priors | 0 of 8 | 0.225 | unknown 7, run longer 1 |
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

The faulty originals make 88 fits. The rules were right for 33 of them. For 14 they said "separate modes", which is
true, but their advice to order the parts or fix a sign does not suit those models. They said "unknown" for 25, named a
wrong cause for 6 and found nothing in 10. The 80 sound fits raised no alarm.

The kind of fault matters more than the total. The rules named the misfit in 33 of the 43 faulty fits that passed the
sampling checks. We counted "extreme values" as right for the skewed data. In the 45 that failed the sampling checks,
they gave the right advice in none.

Paired with the original fits, target 0.99 repaired 1 of 29 failures, and 2 of the 3 fits that had passed then failed.

- **Groups that the model leaves out.** The article uses this example to show that a check must look at each group. The
  rules look only at the whole, so they missed it every time.
- **An effect for each row.** The rules twice advised the noncentered form. A separate check found that it fails too, in
  8 of 8 fits.
- **Normal(0, 1) priors did not repair the exponentials.** All 7 fits that failed with wide priors failed again, and so
  did the one that had passed. As in the book, the prior applies to both ordered rates. The book's own output for that
  model shows an R-hat of 1.05 and an ESS of 113, which our checks would also fail. The priors keep the rates in a
  sensible range, and the data still do not separate the two curves.

### Is it the misfit or the starting points?

The article fits putts by distance with a model of the golfer's angle and distance errors. The binomial version mixes
badly. The article blames misfit, and adds an error term for each distance. The [book of the same name][book] says that
the chains find several peaks, and starts them near the answer instead.

We changed one thing at a time. There is one published dataset, so the 20 fits in a row for it differ only in the
sampler's random numbers. *Simulated* data come from the fitted model, with the same distances and numbers of putts, so
they have no misfit. *Near* starts lie within a factor of 1.6 of a rough guess.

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

The book also suggests drawing starts from the prior. That did not help much here. The prior allows angle errors near 1
radian, and the answer is near 0.013.

Our fits agree with the published estimates. The binomial model gives an angle error of 0.76 degrees, as in the book.
The model with the extra error gives 1.02 degrees, a distance error of 0.08 and an extra error of 0.003, as in the
article.

That extra error has a weakness of its own. If every putt from some distance goes in, the error can shrink toward zero
without limit, and the density keeps rising. A separate check, not in these files, fitted four simulated datasets of
that kind. The error fell below 1e-14 in each, and no fit passed. The published data have misses at every distance.

### A value or a narrower range?

Random starts lie between -2 and 2 on the scale of the sampler. In the first experiment, starts between -0.5 and 0.5
repaired all 8 fits of the planet. A setting for the range would then look useful. But the strength of gravity in that
model is 1, and its logarithm is 0, which is the middle of the range. So the range may only suit this answer.

To test that, we measured time in other units. The orbit, the data and the prior keep their meaning, and the strength
of gravity becomes 0.1 or 10. *Named* starts give each chain a value within a factor of 1.6 of a guess. The guess is the
square of the speed, which is the strength that holds a circular orbit of radius 1.

| Strength | Random, -2 to 2 | Random, -0.5 to 0.5 | Zero | Named |
| --- | --- | --- | --- | --- |
| 0.1 | 0 of 6 | 0 of 6 | 0 of 6 | 6 of 6 |
| 1 | 0 of 6 | 6 of 6 | 6 of 6 | 6 of 6 |
| 10 | 0 of 6 | 0 of 6 | 0 of 6 | 6 of 6 |

The narrower range helped only where the answer was in its middle. Named values helped every time, and the sampling
record kept all of them. The planet suits this test well, because the guess is good. A poor guess would do less.

A separate check, not in these files, fitted the 30 other models of `known`, `unseen` and `published`, without the
golf data. Each had 6 datasets. Of 180 fits, 81 passed with the default range, 80 with starts between -0.5 and 0.5 and
81 with every start at zero.

### Which kind of disagreement?

When chains disagree, the present rules say "separate modes" and suggest an order or a sign. That is wrong for a chain
that is stuck far from the answer. Two numbers help to separate the cases:

- **The gap** between the highest and lowest mean log density of the chains.
- **The row R-hat**, the largest R-hat over the log likelihoods of the observed rows. It is near 1 when all chains fit
  the observed rows equally well.

We set the limits before the first run of this experiment, but had already seen the gaps of one planet fit and some golf
fits. For an R-hat above 1.1, a gap above 20 means *stuck*. If each chain has settled, a row R-hat below 1.05 means
*rows agree* and a higher one means *rows differ*.

| Fault | Failed | R-hat above 1.1 | Named | Gap in log density | Row R-hat | Passed on simulated data |
| --- | --- | --- | --- | --- | --- | --- |
| Mixture with free labels | 8 of 8 | 8 | rows agree 8 | 0.0586 to 0.164 | 1.002 to 1.005 | Not run |
| Product whose signs can flip | 8 of 8 | 5 | none 5 | 0.0685 to 0.446 | 1.001 to 1.002 | Not run |
| Two clusters and a Student t | 8 of 8 | 8 | rows differ 8 | 0.4 to 3.87 | 1.529 to 1.739 | 8 of 8 |
| Planet's orbit | 8 of 8 | 8 | stuck 8 | 360,500 to 401,200 | 2.287 to 3.604 | 0 of 8 |
| Golf, angle and distance | 6 of 8 | 6 | stuck 6 | 144,900 to 214,000 | 1.593 to 3.046 | 6 of 6 |
| An effect for each row | 8 of 8 | 6 | stuck 4, none 2 | 15.3 to 40.2 | 1.037 to 1.214 | 0 of 8 |
| Two values | 8 of 8 | 5 | none 5 | 1.28 to 3.65 | 1.128 to 1.647 | 1 of 8 |
| A prior with a peak on each side | 6 of 8 | 6 | rows agree 6 | 0.0539 to 0.196 | 1.002 to 1.004 | 0 of 6 |
| Exponentials with close rates | 7 of 8 | 1 | none 1 | 0.347 | 1.317 | 2 of 7 |
| Centered groups, weak data | 8 of 8 | 4 | none 4 | 3.59 to 9.83 | 1.053 to 1.186 | 0 of 8 |
| Year not centered | 8 of 8 | 0 | | | | 0 of 8 |
| Only a sum matters | 8 of 8 | 0 | | | | 0 of 8 |
| A predictor separates all outcomes | 8 of 8 | 0 | | | | 0 of 8 |

In 57 fits the largest R-hat was above 1.1.

| Result | Fits |
| --- | --- |
| Named as intended, in the four cases that the check was meant for | 30 of 30 |
| Called stuck, but the fault was an effect for each row | 4 |
| Said that the rows agree, which was true but would mislead | 6 |
| No name | 17 |

- **The four intended cases separated.** The gaps were below 4 for real peaks and above 100,000 for stuck chains.
- **The limit of 20 is too low.** It called four fits with an effect for each row stuck. Their gaps were 21 to 40. That
  model has 53 parameters, and its log density varies more. We report this and did not move the limit.
- **Agreement about the observed rows is not agreement about new ones.** A reviewer proposed the case with a prior peak
  on each side. It has one observation, of zero. Chains near -4 and near 4 fit that row equally well, but expect
  opposite values for the next one. Fixing the sign would discard a real answer. So *rows agree* justifies an order or a
  sign only if the model has a known symmetry, or if the chains also agree about new data.
- **The row R-hat finds the flipped signs that the first rules missed.** It was at most 1.002 in all five fits, although
  their chains had not settled. We saw this only afterwards, so it needs a new test.

### A test on models from other people

`CompareChains` came from this experiment. It has a new limit for the gap, a new test for chains that stay apart, and an
R-hat over the expected value of each row. The [plan for its test][chain-plan] fixed the limits, the models, the right
names and the pass mark before any of these fits ran. We did not change the limits afterwards.

**Result.** The method met three of the four parts of the pass mark. It missed the second. We then changed the rule
twice, and [neither new rule passed](#two-more-tests).

| Pass mark | Result | |
| --- | --- | --- |
| Each reason: at least 90% of the fits with that right name get it | Rows agree 20 of 20, stuck 14 of 15, rows differ 19 of 19 | Met |
| At most 2% of the fits that count get a wrong name | 20 of 87, or 23% | **Missed** |
| No advice to set an order or a sign unless the rows agree | None in 200 fits | Met |
| No reason for a fit that passes `CheckSampling` | None in 50 fits | Met |

A fit counts if its largest R-hat is above 1.1. The row R-hats and gaps below are for those fits.

| Model | Parameters | Count | Right name | Given name | Gap | Row R-hat |
| --- | --- | --- | --- | --- | --- | --- |
| Mixture with free labels | 5 | 19 of 20 | rows agree 19 | rows agree 19 | 0.0235 to 0.304 | 1.002 to 1.007 |
| Item response | 80 | 20 of 20 | rows agree 1, unknown 19 | rows agree 1, rows differ 19 | 2.01 to 17.4 | 1.045 to 1.772 |
| Student t prior against a Student t likelihood | 1 | 0 of 20 | | | | |
| Two normal parts with known shares | 2 | 17 of 20 | rows differ 15, stuck 2 | rows differ 16, stuck 1 | 0.18 to 13.9 | 1.529 to 1.740 |
| One Cauchy, two equal clusters | 1 | 11 of 20 | stuck 7, rows differ 4 | stuck 7, rows differ 4 | 0.956 to 87.3 | 1.530 to 1.741 |
| One Cauchy, two unequal clusters | 1 | 5 of 20 | stuck 5 | stuck 5 | 49.7 to 120 | 1.531 to 1.738 |
| FitzHugh-Nagumo equations | 3 | 1 of 10 | stuck 1 | stuck 1 | 1,100 | 1.585 |
| Eight schools, centered | 10 | 4 of 20 | unknown 4 | unknown 4 | 3.33 to 6.59 | 1.035 to 1.177 |
| Radon, slopes for each county | 89 | 3 of 10 | unknown 3 | unknown 3 | 40.4 to 61.2 | 1.060 to 1.140 |
| Radon, intercepts and slopes | 175 | 7 of 10 | unknown 7 | unknown 7 | 19.8 to 57.9 | 1.019 to 1.046 |
| Rats | 65 | 0 of 10 | | | | |

The prior with a peak on each side ran for 20 more fits. It is not new, so it does not count above. In 17 the chains
disagreed. The method said *rows agree* in all 17 and never suggested an order or a sign.

**What went wrong.** One of the 20 wrong names is a fit with known shares. Its gap was 9.84, just under the limit of 10.
The other 19 come from the item-response model. Its signs can all flip together, and we expected that to be the only
disagreement. After we gave each chain the right sign, the chains still disagreed in 19 of 20 fits. The plan calls such
a fit *unknown*, and the method said *rows differ*.

We then looked further, which the plan did not include. From the mean of each chain we climbed to the nearest peak of
the posterior density.

- **The chains did find different answers.** In those 19 fits they reached three or four peaks. The chance of a right
  answer, for some person and question, differed by 0.31 to 0.81 between two peaks. So *rows differ* describes these
  fits, and the plan named them wrongly. In the other fit all four chains reached one peak.
- **Some of those answers are improbable.** A normal approximation at each peak gives its share of the probability. In 8
  of the 19 fits some chain was in a region with less than 1/10,000 of the share of the best one. For the other models
  the plan calls that *stuck*. The limit for the gap was 35.6 to 58.9 in these 8, and the gaps were 8.16 to 17.4.

So a better plan would not have saved the result. With the names from this second look, 9 of 87 would be wrong, and the
method would have found 14 of 23 stuck fits.

#### The rule after a review

A review of the pull request then found four cases where the method claimed more than its evidence supports. We
reproduced each one, and each is now a test.

| Case | Before | Now |
| --- | --- | --- |
| Two measurements whose means are always zero, and a covariance of either sign | *Rows agree*, with advice to fix a sign | *Rows agree*. The advice says that equal means do not show an equal meaning |
| Chains that never moved | No reason | *Unknown*. The advice says that they never moved |
| One parameter with two settled peaks, and another that drifts and alone explains the row | *Rows differ* | *Unknown* |
| 400 rows that each barely favor one region, and together favor it by odds of about exp(127) | *Rows agree*, with advice to fix a sign | *Unknown* |

Three parts of the rule changed. The limits did not.

- A gap above 10 rules out *rows agree* and *rows differ*. The result is then *stuck* or *unknown*.
- The chains must have settled for the row that they disagree about most. Before, any quantity was enough.
- *Stuck* also needs a row R-hat of at least 1.05, if the model has rows.

On the same 200 fits, the new rule changes 8 names. All 8 are item-response fits that move from *rows differ* to
*unknown*. They include 7 of the 8 with an improbable region. By the names in the plan, 12 of 87 are still wrong. By the
names from the second look, 2 of 87 are wrong and 8 are missing. **These counts do not test the new rule**, because the
same fits and the review shaped it.

We conclude the following.

- The first rule failed its test. The new rule needed its own, on new models, with a plan set in advance.
- The method gave no reason to a slow hierarchy, in 14 fits with up to 175 parameters. That holds for both rules.
- It can miss a stuck chain in a larger model, because the limit for *stuck* grows with the variation within a chain. No
  fit that the plan names *stuck* has more than three parameters.

[disagreement.csv](disagreement.csv) holds every fit with the first rule, from commit `04ea85be`.
[disagreement-revised.csv](disagreement-revised.csv) holds the same fits with the new rule, and [peaks.csv](peaks.csv)
the second look. In the first file, `suggestsOrder` marks advice to set an order or a sign without a condition. In the
second it marks any mention of it. The program now runs the third rule. It needs four files from
[posteriordb][posteriordb], which this folder does not copy: `radon_mn.json`, `low_dim_gauss_mix.json`, `rats_data.json`
and `eight_schools.json`.

```shell
dotnet run --file docs/bayesian-diagnosis/Disagreement.cs -c Release -- folder-with-the-data
dotnet run --file docs/bayesian-diagnosis/Disagreement.cs -c Release -- peaks
```

#### Two more tests

Each test had its own new models and a plan that we posted before we computed any name: the [second plan][second-plan]
and the [third plan][third-plan]. In five models of each test an exact calculation gives the right name, with up to 65
parameters. The second test used the rule above, at commit `3e4b179`. The third used a new rule, at commit `2771e0ef`.

| Pass mark | Second test | Third test |
| --- | --- | --- |
| Rows agree: at least 90% get the name | 49 of 50 | 55 of 55 |
| Stuck: at least 90% get the name | 25 of 35, **missed** | 47 of 52 |
| Rows differ: at least 90% get the name | 16 of 19, **missed** | 30 of 30 |
| At most 2% of the fits that count get a wrong name | 6 of 200, **missed** | 4 of 242 |
| Stuck with more than 20 parameters: at least 90% get the name | 13 of 23, **missed** | 30 of 34, **missed** |
| Wrong names with a sharp limit at 1/10,000, for information | 8 of 200 | 7 of 242 |

**Neither rule passed, so `CheckSampling` does not point to `CompareChains`.** The third rule missed one mark by one
fit.

**What the second test showed.** All 6 wrong names came from a straight line with a year that is not centered. After 200
draws its slow chains had not overlapped, and the rule took that for separate regions. In all 10 missed stuck fits with
more than 20 parameters, the gap in log density was above 10 and below a limit that grows with the size of the model.

**What the third rule changed.** It estimates how probable each region is, from the height of the density and the width
of the region. It also gives a reason only if the chains look settled. It can leave out up to a quarter of the chains.

**What the third test showed.** All 4 wrong names were *rows differ*, in models with 64 parameters.

- In two fits the rule left out the only chain that had found the probable region, because that chain had moved between
  regions during the run. The other three were in regions with less than 1/10,000,000 of its probability. The advice was
  to report each answer, which is wrong.
- In the other two a chain moved between regions, and the plan calls that *unknown*.
- In the 5 fits that lack a name, no quantity kept the chains apart, so the result was *unknown*.

[second-test.csv](second-test.csv) and [third-test.csv](third-test.csv) hold every fit. The SHA-256 in each plan is that
of its program as we ran it, which is in commit [`f70bd77a`][test-programs]. Since then only the columns that
[SecondTest.cs](SecondTest.cs) writes have changed. The programs need five files from [posteriordb][posteriordb]:
`kilpisjarvi_mod.json` and `radon_mn.json` for the second test, and `kidiq.json`, `seeds_data.json` and `pilots.json`
for the third.

```shell
dotnet run --file docs/bayesian-diagnosis/SecondTest.cs -c Release -- test folder-with-the-data 1 40
dotnet run --file docs/bayesian-diagnosis/ThirdTest.cs -c Release -- test folder-with-the-data 1 40
```

### Does the trouble need the real data?

After a failed fit, take the last draw of the chain with the highest log density. Simulate a dataset from it, and fit
the same model with the same settings and starts. The model suits these data by design.

If that fit also fails, the model has trouble without any misfit. Look at the form, the priors or the starts. If it
passes, the failure did not recur. That can point to a misfit, or to a dataset that happens to be easier. The last
column above shows one test. The table below adds a second, with data drawn from the hierarchy under [Which form suits a
hierarchy](#which-form-suits-a-hierarchy). The model is right there, so no failure comes from a misfit.

| Failed fits | Passed on simulated data |
| --- | --- |
| The data do not suit the model, 14 fits of two models | 14 |
| Another cause, 69 fits of the faults above | 3 |
| The model is right, 78 fits of a hierarchy | 19 |

So a pass alone does not show a misfit. In the hierarchy, 17 of the 19 passes came from settings where the same form
passes for some datasets and fails for others. Use a pass as a reason to check the fit against the data. The golf
example gave us the idea, so only the 8 failures with two answers are a fair test of the first row.

A later [test on models from other people](refit-test/README.md) did not bear out the first row. There, a pass was about
as common for sound models as with data made for another model.

### Is a short pilot enough?

The article advises to fit fast and fail fast. A pilot here has 200 warm-up steps and 200 draws for each chain. It
raises an alarm for any divergence or depth limit hit, or an R-hat above 1.1.

Over all three tables, the pilot raised an alarm for 132 of the 157 full fits that failed, and for 1 of the 307 that
passed. It named the same causes as the full fit in 124 of the 157. It uses 27% of the steps and draws, and the article
notes that bad fits also take the longest.

The pilot missed 25. Ten came from the product of two parameters and seven from the exponentials with close rates. So a
quiet pilot is a reason to go on, and not a reason to stop checking.

[`SampleWithRepairs`](#can-the-library-repair-a-fit-by-itself) runs no pilot. A pilot adds 27% of a fit every time, and
it saves one fit at most, when the first would fail. So it pays only if more than about 27% of first fits fail.

## Which form suits a hierarchy

Each of 8 or 30 groups has a mean drawn from a normal distribution with standard deviation 1. Rows have variance 1.
*Centered* samples the group means themselves, from a normal distribution around the population mean. *Noncentered*
samples standard normal values and turns them into group means. The *data share* is one minus the variance left in each
group effect, divided by the variance between groups. It is near 1 when a group's own rows settle its effect.

This table shows the new datasets, numbered 101 to 106. The [first set](forms-first.csv) looks much the same.

| Groups | Rows per group | Data share | Centered passed | Noncentered passed | Centered ESS / noncentered ESS |
| --- | --- | --- | --- | --- | --- |
| 8 | 0.25 | 0.451 | 0 of 6 | 6 of 6 | 0.0457 |
| 8 | 0.5 | 0.52 | 1 of 6 | 6 of 6 | 0.111 |
| 8 | 1 | 0.615 | 1 of 6 | 6 of 6 | 0.261 |
| 8 | 2 | 0.722 | 1 of 6 | 5 of 6 | 0.792 |
| 8 | 4 | 0.839 | 2 of 6 | 4 of 6 | 1.51 |
| 8 | 8 | 0.903 | 5 of 6 | 5 of 6 | 5.22 |
| 8 | 16 | 0.946 | 6 of 6 | 3 of 6 | 13 |
| 8 | 64 | 0.986 | 6 of 6 | 0 of 6 | 33.4 |
| 8 | 256 | 0.996 | 6 of 6 | 0 of 6 | 58 |
| 30 | 0.25 | 0.253 | 0 of 6 | 5 of 6 | 0.0388 |
| 30 | 0.5 | 0.315 | 1 of 6 | 6 of 6 | 0.119 |
| 30 | 1 | 0.487 | 3 of 6 | 6 of 6 | 0.469 |
| 30 | 2 | 0.67 | 6 of 6 | 6 of 6 | 1.24 |
| 30 | 4 | 0.819 | 6 of 6 | 6 of 6 | 3.34 |
| 30 | 8 | 0.898 | 6 of 6 | 5 of 6 | 8.46 |
| 30 | 16 | 0.944 | 6 of 6 | 1 of 6 | 21.8 |
| 30 | 64 | 0.985 | 6 of 6 | 0 of 6 | 79.4 |
| 30 | 256 | 0.996 | 6 of 6 | 0 of 6 | 357 |

A quarter of a row stands for a group mean with variance 4. Suppose a rule samples the group means above a limit on the
data share. A choice is good only if its fit passes, so the table counts passes first. It compares speed only in the 33
of 108 pairs where both forms passed. Neither passed in 3 pairs.

| Sample the means above a share of | Chosen form passed | It failed and the other passed | Faster, where both passed | Mean efficiency kept | Lowest |
| --- | --- | --- | --- | --- | --- |
| 0, always | 68 of 108 | 37 | 29 of 33 | 0.94 | 0.155 |
| 0.5 | 87 of 108 | 18 | 31 of 33 | 0.977 | 0.617 |
| 0.7 | 99 of 108 | 6 | 29 of 33 | 0.982 | 0.783 |
| 0.8 | 102 of 108 | 3 | 24 of 33 | 0.904 | 0.409 |
| 0.9 | 104 of 108 | 1 | 14 of 33 | 0.679 | 0.126 |
| Never | 70 of 108 | 35 | 4 of 33 | 0.408 | 0.0578 |

*Efficiency kept* divides the ESS per gradient of the chosen form by that of the faster one. The two aims favor
different limits. A limit of 0.9 gave the most fits that passed, on both sets. A limit near 0.7 kept the most efficiency
where both passed, but chose 6 fits that failed while the other form passed. Three ranges show why:

| Data share | First set: centered passed | Noncentered passed | New set: centered passed | Noncentered passed |
| --- | --- | --- | --- | --- |
| Below 0.5 | 0 of 18 | 18 of 18 | 2 of 22 | 21 of 22 |
| 0.5 to 0.9 | 23 of 46 | 44 of 46 | 22 of 42 | 39 of 42 |
| Above 0.9 | 44 of 44 | 12 of 44 | 44 of 44 | 10 of 44 |

The ranges were chosen after seeing both sets, so they needed [a new test](#do-the-ranges-hold-for-other-data). The
rules above used a limit of 0.5 and were not changed.

Both forms have the same posterior. In the 68 pairs of both sets where both passed, we compared their means of `τ`. The
gap had a root mean square of 0.89 Monte Carlo standard errors, and the largest was 2.4. Chance predicts about 1. The
two fits of a pair share the data and not the sampler's random numbers.

### Do the ranges hold for other data?

We wrote [a plan][rule-plan] before this test ran. The ranges hold if the noncentered form passes at least 90% of fits
below a share of 0.5, and the centered form at least 90% above 0.9. The test has 5, 12 or 50 groups, and four kinds of
data:

- **Normal** effects with readings whose standard deviation is 2.
- **Student t** effects with 4 degrees of freedom and the same readings. The share divides by the variance of these
  effects, which is twice the squared scale.
- **Success counts** with a logit link, and normal effects on the log odds.
- **Unequal groups,** which have 1, 4, 16, 64 and 256 normal readings in turn.

The effects have a standard deviation or scale of 1. In the first three kinds each group has 1, 4, 16, 64 or 256 rows.
Each setting has 8 datasets. The share comes from the noncentered fit, as above. Both forms use the library's
`ParameterCoordinates`.

| Data | Share | Pairs | Centered passed | Noncentered passed | Neither passed |
| --- | --- | --- | --- | --- | --- |
| All | Below 0.5 | 57 | 2 | 55 | 2 |
| All | 0.5 to 0.9 | 161 | 72 | 146 | 10 |
| All | Above 0.9 | 166 | 157 | 54 | 4 |
| Normal | Below 0.5 | 19 | 2 | 19 | 0 |
| Normal | Above 0.9 | 47 | 46 | 15 | 0 |
| Student t | Below 0.5 | 5 | 0 | 4 | 1 |
| Student t | Above 0.9 | 69 | 67 | 25 | 1 |
| Success counts | Below 0.5 | 33 | 0 | 32 | 1 |
| Success counts | Above 0.9 | 50 | 44 | 14 | 3 |

**The ranges held,** with 55 of 57 and 157 of 166. Three limits matter for anyone who uses them:

- **Few groups are harder.** All 9 failures above 0.9 had 5 groups. There the centered form passed 51 of 60, and with 12
  or 50 groups it passed 106 of 106. The noncentered form passed for 5 of the 9.
- **Two kinds of data fell below the mark by themselves.** Success counts reached 44 of 50 above 0.9, and Student t
  effects 4 of 5 below 0.5. These counts are too small to say that the kind of data matters.
- **Unequal groups have one share for the whole vector.** All 24 pairs had a share between 0.5 and 0.9. Each form passed
  17, and neither passed in 4. A choice for each group might do better, and we have not tried it.

A simpler rule uses the centered form above 0.9 and the noncentered form otherwise. It passed 358 of the 384, against
255 for the noncentered form always and 231 for the centered form always. One form or the other passed in 368.

The warnings also pointed to the right form. The noncentered form passed for 99 of the 113 centered fits that failed
with divergences. The centered form passed for 103 of the 108 noncentered fits that failed with only R-hat or ESS
warnings.

In the 118 pairs where both passed, the means of `τ` differed by 1.06 Monte Carlo standard errors (root mean square). The
largest gap was 2.5. Chance predicts about 1.

### Do the ranges hold for the slopes of a regression?

A model can also estimate the scale of its slopes. Each slope then has the prior `Normal(0, τ)`, and the data decide how
far the slopes spread. `Coefficients` offers the same two forms. We added [this test to the plan][rule-plan] before it
ran, with the same two marks of 90%.

The models have 5, 12 or 50 slopes and 4, 16, 64, 256 or 1,024 rows, with 8 datasets for each setting. The true slopes
have a standard deviation of 1 divided by the square root of their number, so the signal has the same size in each
setting. `τ` has a half-normal prior with scale 1. The test has three kinds of data:

- **Independent** predictors, and normal readings with a standard deviation of 1.
- **Correlated** predictors, with a correlation of 0.8 between any two, and the same readings.
- **Yes or no** answers with a logit link, and independent predictors.

The share is 1 minus the mean posterior variance of a slope divided by the mean of `τ²`. It comes from the noncentered
fit.

| Data | Share | Pairs | Centered passed | Noncentered passed | Neither passed |
| --- | --- | --- | --- | --- | --- |
| All | Below 0.5 | 155 | 9 | 110 | 44 |
| All | 0.5 to 0.9 | 105 | 85 | 93 | 5 |
| All | Above 0.9 | 100 | 100 | 60 | 0 |
| Independent | Below 0.5 | 39 | 4 | 23 | 16 |
| Independent | Above 0.9 | 47 | 47 | 30 | 0 |
| Correlated | Below 0.5 | 55 | 4 | 27 | 27 |
| Correlated | Above 0.9 | 29 | 29 | 14 | 0 |
| Yes or no | Below 0.5 | 61 | 1 | 60 | 1 |
| Yes or no | Above 0.9 | 24 | 24 | 16 | 0 |

**The range above 0.9 held, and the range below 0.5 did not.** Above 0.9 the centered form passed all 100. Below 0.5 the
noncentered form passed 110 of 155, which is 71% and not 90%. It is still the better form there, because the centered
form passed 9. Of its 45 failures, 44 had normal readings, 43 had divergences and 29 had only 4 rows.

We saw this after the fact, and then fitted each failure of the noncentered form again with three changes. *Another seed*
is the control, as in the next section. The other two also use that seed.

| Share | Warnings | Fits | Another seed | Target 0.95 | Target 0.99 | Centered form |
| --- | --- | --- | --- | --- | --- | --- |
| Below 0.5 | Divergences, alone or with others | 43 | 15 | 23 | 41 | 1 |
| Below 0.5 | Only R-hat or ESS | 2 | 1 | 1 | 1 | 0 |
| 0.5 to 0.9 | Divergences, alone or with others | 10 | 3 | 7 | 10 | 6 |
| 0.5 to 0.9 | Only R-hat or ESS | 2 | 1 | 2 | 2 | 1 |
| Above 0.9 | Divergences, alone or with others | 12 | 3 | 5 | 8 | 12 |
| Above 0.9 | Only R-hat or ESS | 28 | 11 | 17 | 12 | 28 |

- **Below 0.5, raise the target of a noncentered fit that has divergences.** At 0.99, 41 of 43 passed. Another seed alone
  repaired 15, and a target of 0.95 repaired 23.
- **Above 0.9, change the form.** The centered form passed for all 40 failures. A target of 0.99 repaired 20.
- **The share is an average, and can hide part of the picture.** Four rows can fix at most four combinations of the
  slopes. With 50 slopes they say nothing about the other combinations, so the average is low. The sampler may need small
  steps for the few combinations that the rows fix. We have not tested this explanation.

The simpler rule from the last section passed 303 of the 360 here. The noncentered form always passed 263, and the
centered form always 194. One form or the other passed in 311. In the 146 pairs where both passed, the means of `τ`
differed by 0.99 Monte Carlo standard errors (root mean square), and the largest gap was 2.6.

### Which change repairs a hierarchy?

The tables above suggest that the warnings of a failed fit show which form to try. Of the 81 centered fits that failed,
75 had divergences, and the noncentered form passed for 70 of those. Of the 72 noncentered fits that failed, 70 had only
R-hat or ESS warnings, and the centered form passed for 67 of those.

We saw this after the fact, so we set a limit and ran 12 new datasets for each setting. In each of the two groups, at
least 80% had to pass in the other form. We also tried four changes to the settings of each failed fit. *Another seed*
changes only the sampler's random numbers. It is the control, because some failures would pass a second time anyway.

| Failed form | Warnings | Fits | Another seed | Target 0.95 | Target 0.99 | Four times longer | Other form |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Centered | Divergences and others | 58 | 0 | 2 | 1 | 1 | 57 |
| Centered | Divergences only | 14 | 3 | 5 | 7 | 3 | 14 |
| Centered | Low E-BFMI, without divergences | 3 | 0 | 1 | 0 | 0 | 3 |
| Centered | Only R-hat or ESS | 3 | 0 | 2 | 0 | 0 | 3 |
| Noncentered | Only R-hat or ESS | 61 | 5 | 5 | 6 | 43 | 61 |
| Noncentered | Divergences only | 4 | 4 | 4 | 4 | 3 | 0 |

- **Both predictions held.** The other form passed for 71 of 72 centered fits with divergences, and for all 61
  noncentered fits with only R-hat or ESS warnings.
- **A higher target did little for the centered form.** With divergences, 0.99 repaired 8 of 72 and another seed
  repaired 3. Even when divergences were the only warning, the noncentered form did better.
- **Running longer helps a noncentered fit that is slow.** It repaired 43 of 61, at four times the cost.
- **A few divergences in the noncentered form need another answer.** The centered form passed for none of these 4 fits.
  Every one passed with another seed, so they cannot show that a higher target helped. An [older study][acceptance] can.
  In 144 fits of a noncentered model, 15 had divergences at a target of 0.9, and 3 at 0.95.

The advice of `CheckSampling` follows these results. All the fits in this test have normal data and one level of groups.
Two of the [unseen models](#unseen-models) agree. All 8 centered fits of success rates had divergences, and 7 passed in
the noncentered form. No noncentered fit with 100 rows in each group had one, and all 8 passed in the centered form.

## `GroupEffects`

A group effect can be sampled in three ways, and the choice of words matters here. Call the population intercept β and
the group scale `τ`.

- **`GroupEffects`** samples standard normal values and multiplies them by `τ`.
- **Deviations** samples the deviation of each group from β, around zero.
- **Group means** samples the mean of each group, around β.

This test has 30 groups with a random intercept, and default settings.

| Rows per group | Form | Passed | Steps per draw |
| --- | --- | --- | --- |
| 1 | `GroupEffects` | 6 of 6 | 16 |
| 1 | Deviations | 1 of 6 | 18.9 |
| 1 | Group means | 1 of 6 | 18.9 |
| 4 | `GroupEffects` | 6 of 6 | 14.8 |
| 4 | Deviations | 6 of 6 | 14.3 |
| 4 | Group means | 6 of 6 | 9.55 |
| 16 | `GroupEffects` | 1 of 6 | 16.1 |
| 16 | `GroupEffects`, four times longer | 6 of 6 | 15.9 |
| 16 | Deviations | 1 of 6 | 15.1 |
| 16 | Group means | 6 of 6 | 8.85 |
| 64 | `GroupEffects` | 0 of 6 | 23.8 |
| 64 | `GroupEffects`, four times longer | 4 of 6 | 23.1 |
| 64 | Deviations | 0 of 6 | 21.5 |
| 64 | Group means | 6 of 6 | 8.5 |

- **Sampling the deviations does not help.** With many rows the data fix each group mean closely, but not how it splits
  into β and a deviation. So β and all the deviations must move together, which is slow.
- **The group means need the population coefficient.** `GroupEffects` did not take it when the trial ran. A fourth form
  in the [file](library.csv), *group means around beta*, shows that this can work inside a regression. It keeps the
  intercept of the regression, samples the means around it, and passes each mean minus the intercept as the effect. It
  passed as many fits as the group means in every row.
- **Running longer helps, at a cost.** At 64 rows it takes about 11 times as many gradients after warm-up as the group
  means, and two of six fits still fail.

An earlier version of this page compared `GroupEffects` with the group means and called the second form "centered". It
then proposed to sample the deviations, which it had not tested. A review found the gap.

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

## The faults as slow tests

[KnownFaultTests](../../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/KnownFaultTests.cs) fits 18 of the models on
this page, and the same models with their fix, to many datasets. It asks two questions about each fault:

- **Does the fault show its sign?** For 12 faults the sign is one warning of `CheckSampling` that most of the faulty
  fits raise. An undefined value does not count, because it has another cause. The other 6 models sample well but do not
  suit the data. For 5 of them the sign is an unusual spread, largest or smallest value, compared with data simulated
  from the fit. For the prior far from the data it is an unusual mean, compared with data simulated from the prior.
- **Is the fit clean with the fix?** It must pass `CheckSampling` and not show the sign.

The advice of `CheckSampling` rests on both answers. If a later change to the sampler alters them, the test fails and
the advice needs another look.

Each platform rounds differently, so a single fit is not a safe test. The test counts fits instead. We set its limits
before the run that confirmed them:

1. We counted how often each fault shows its sign and each fit is clean with the fix. The counts are in
   [calibration.csv](calibration.csv). No dataset was fitted twice with the same model:

   | Faults | Datasets with the fault | Datasets with the fix |
   | --- | --- | --- |
   | The three that reach the depth limit, which are slow | 1001 to 1050 and 1101 to 1130 | 1001 to 1050 and 1101 to 1260 |
   | All others | 1001 to 1200 | 1001 to 1200 |

   The slow faults got datasets 1001 to 1050 first. We then added the others, to allow a higher limit. We chose how many
   to add before we fitted them.

2. A count only estimates the true rate. So we took a cautious rate, the lower end of a one-sided 95% exact interval.
   For 200 of 200 it is 98.5%.
3. Each limit is the highest one that a model with the cautious rate would miss at most once in 3,600 runs.

There are 36 limits. If every true rate were as low as its cautious rate, at least one limit would fail by chance in
about 4 runs of 1,000. The test always uses the same datasets, so on one platform its result changes only when the code
does.

| Fault | Sign | Fits that showed it | Limit | Clean with the fix | Limit |
| --- | --- | --- | --- | --- | --- |
| Centered groups, weak data | Divergences | 200 of 200 | 7 of 10 | 198 of 200 | 15 of 20 |
| Success rates in 12 small groups, centered | Divergences | 200 of 200 | 7 of 10 | 200 of 200 | 17 of 20 |
| A predictor separates all outcomes, Cauchy priors | Divergences | 200 of 200 | 7 of 10 | 200 of 200 | 17 of 20 |
| Two values for a mean and a spread | Divergences | 200 of 200 | 7 of 10 | 200 of 200 | 17 of 20 |
| An effect for each row | Low E-BFMI | 200 of 200 | 7 of 10 | 200 of 200 | 17 of 20 |
| Year as a predictor, not centered | Depth limit | 80 of 80 | 2 of 4 | 210 of 210 | 17 of 20 |
| Only the sum of two parameters matters | Depth limit | 80 of 80 | 2 of 4 | 210 of 210 | 17 of 20 |
| Two predictors that are nearly equal | Depth limit | 80 of 80 | 2 of 4 | 210 of 210 | 17 of 20 |
| Noncentered groups, strong data | Low bulk ESS | 200 of 200 | 7 of 10 | 199 of 200 | 16 of 20 |
| 100 steps and 100 draws | Low bulk ESS | 200 of 200 | 7 of 10 | 199 of 200 | 16 of 20 |
| Mixture of two groups with free labels | High R-hat | 180 of 200 | 11 of 20 | 199 of 200 | 16 of 20 |
| Cauchy prior, little data | High R-hat | 139 of 200 | 5 of 20 | 200 of 200 | 17 of 20 |
| Poisson for counts that vary more | Unusual values | 200 of 200 | 7 of 10 | 192 of 200 | 13 of 20 |
| Poisson for counts with extra zeros | Unusual values | 200 of 200 | 7 of 10 | 200 of 200 | 17 of 20 |
| One rate for batches that vary | Unusual values | 200 of 200 | 7 of 10 | 200 of 200 | 17 of 20 |
| Normal for data with four outliers | Unusual values | 189 of 200 | 5 of 10 | 200 of 200 | 17 of 20 |
| Normal for skewed values | Unusual values | 182 of 200 | 4 of 10 | 200 of 200 | 17 of 20 |
| Prior ten standard deviations from the data | Unusual mean under the prior | 200 of 200 | 7 of 10 | 199 of 200 | 16 of 20 |

We then ran the test ten times on datasets 2001 to 2200, which nothing had used before. All 360 counts were within their
limits. They are in [faults.csv](faults.csv).

- **What the test can notice.** Suppose that a fix came to work for only half of the datasets. The test would then fail
  with a chance of 87% for the first negative binomial, and at least 97% for any other fix. If a sign came to show in
  only one fit in ten, the chance would be at least 94%.
- **What it cannot notice.** A small loss mostly stays hidden. If a fix came to work for 90% of datasets, its test would
  fail with a chance of 13% at most. More datasets would help, but CI runs the test on five builds for each pull request.
- **Two deliberate errors.** Without the scale of each coordinate that the warm-up learns, the fix for groups with
  strong data passed for 0 of 20 datasets. With a limit on the energy error 10¹² times as high, 0 of 10 fits with a
  separating predictor had a divergence. Each error made one of the 18 tests fail. The other three models whose sign
  is a divergence still showed it after the second error.
- **What it leaves out.** Two faults have a fix that does not work, and one has no fix here. The missed curve and the
  omitted groups pass every check in the test. The groups with 100 rows, the model with two faults and the planet are too
  slow. The published putts are not in this repository, and the two models of simulated putts add no new kind of sign.

## Can the library repair a fit by itself?

`SampleWithRepairs` fits again with one change at a time while a fit fails its checks. It changes only the sampler's
settings and the form in which the sampler moves values, so the model stays the same. The [guide][repair-guide] gives
the order of the changes.

Trial runs on datasets 1 to 64 and 1001 to 1003 set the rules. We then wrote [the plan and its marks][repair-plan], and
ran the test on datasets that nothing had used. A *series* is one call, with its first fit and every repair. *Work*
counts the leapfrog steps of the later fits and divides them by those of the first.

A review then found faults in how a series counts its work and reports its end. We fixed them and ran the whole test
again. Three of the 1,790 series now end as `LimitReached` and not as `NoChangeLeft`. Nothing else changed.

| Data | Series | First fit failed | Then passed | Mark | Work, median |
| --- | --- | --- | --- | --- | --- |
| Hierarchies, values themselves | 256 | 93 | 91 | | 0.82 |
| Hierarchies, standardized | 256 | 88 | 88 | | 0.37 |
| Slopes, values themselves | 144 | 50 | 49 | | 1.33 |
| Slopes, standardized | 144 | 37 | 35 | | 0.49 |
| All hierarchies and slopes | 800 | 268 | 263 (98%) | 90% | 0.67 |
| Two groupings, each in the wrong form | 80 | 80 | 74 (93%) | 75% | 1.96 |
| Eight faults that need another model | 80 | 77 | 2 (2.6%) | At most 5% | 1.67 |

- **A hierarchy in its slower form ends in a pass.** For 236 of the 263 repaired series, the other form was the only
  change. The five failures all had divergences that remained at a target of 0.99.
- **The repair often costs less than the first fit.** A fit in the wrong form takes many small steps.
- **Two groupings need more changes.** The warnings do not say which grouping is at fault. The library changes both at
  once if the data suggest it. That was the first change in 39 of the 80 series, and the only one that 25 needed.
- **The eight faults end in "not solved".** Four of them have separate peaks. The others are a predictor that separates
  the outcomes, a mean and a spread from two values, an effect for each row, and two exponentials with close rates. Two
  series passed. One was a fit of the exponentials, and it agreed with a longer fit. The other was wrong. All four chains
  had found the same one of two mirrored peaks, and a longer run gave enough draws to pass.

Other faults on this page can sample well without a change of the model, at a price. Running longer repaired all 8
failed fits with a Cauchy prior, and all 10 that were too short. A depth limit of 12 repaired all 10 fits with nearly
equal predictors. Where only the sum of two parameters matters, 9 of 10 passed, with about 7 times more work than the
first fit. The intended change of the model gives [far more for each step](#known-faults). None of 10 passed with
standardized groups that the model writes out by hand, because the library cannot see that they have another form.

### Do the repaired fits give the right answer?

We compared the means and the 5% and 95% quantiles of each repaired fit with a fit that had another seed and four times
as many draws. If the standard errors were exact, 0.27% of the differences would exceed 3 of them. The mark was 1%.

| Data | Repaired fits | Differences | Beyond 3 standard errors |
| --- | --- | --- | --- |
| Hierarchies and slopes | 257 | 17,742 | 75 (0.42%) |
| Two groupings | 74 | 16,560 | 85 (0.51%) |
| Faults | 77 | 2,031 | 7 (0.34%) |

The mark held, but the rates are above 0.27%. As a control, 27 pairs of ordinary fits of two groupings gave 0.28%. So
the standard errors of a repaired fit can be slightly too small.

Values in one fit move together, so large differences come in clusters. Three datasets with two groupings had 29 of the
85. We compared their repaired fits with 160,000 draws in the better form. That leaves 123 differences for each dataset,
for the values that both forms name. Of these, 1, 4 and 0 were beyond 3. So most of the 29 came from two errors that
added up, and one of the repaired fits was a little off.

Six more repaired fits had no reference that passed its own checks.

### What if the posterior has two peaks?

Here a hierarchy starts in its slower form, and the same model has two equal peaks. The repair of the hierarchy removes
its warnings. If all four chains then sit on one peak, the fit passes and is wrong.

| Two peaks from | Series | First fit on both peaks | Then passed on one peak | First fit on one peak | Then passed on one peak | Ordinary fits that passed on one peak |
| --- | --- | --- | --- | --- | --- | --- |
| A mixture with free labels | 200 | 185 | 0 | 15 | 14 | 15 |
| A product of two parameters | 200 | 176 | 0 | 24 | 23 | 23 |
| A mixture with close means | 200 | 190 | 0 | 10 | 7 | 11 |

The last column has one fit of the same data in the better form, without repairs. All passes on one peak are wrong.

- **If the first fit had found both peaks, no series passed on one.** The mark was at most 2% of those 551 series. In 9
  of the 600, a later fit did pass on one peak. The library compares each fit that passes with the chains of the earlier
  ones, so all 9 ended as `RegionMissed`.
- **If every chain of the first fit had found the same peak, most series passed.** That was 44 of 49, and 49 of the 600
  ordinary fits passed on one peak too. Repairs did not add to this risk here, and they cannot remove it. More chains
  lower it.
- **Close peaks can be joined.** With close means, 26 series ended in a pass on both peaks, against 11 ordinary fits.
- **The comparison looks at one value at a time.** The peaks here differ in the range of at least one value, so it can see
  them. It would overlook a region inside the range of every value, such as a ring inside another. No model here tests
  that.
- **The comparison can raise a false alarm.** In the first three parts of the test, 415 repaired fits passed every check,
  and one of them ended as `RegionMissed`. One chain of an earlier fit had spent more than a tenth of its draws far out
  in a tail. Very precise data make this more likely. In a later check, eight standardized groups had a spread about
  1,000 times their standard errors, and 6 of 20 seeds raised the alarm. At about 30, 100 and 300 times, no seed did.

## Limits

- One author wrote the rules, the code and most faults. That favors the rules.
- The two new checks came from the published examples, which favors them there.
- Eight datasets for each case give wide ranges. A count of 8 of 8 allows a true rate as low as 63% (95% exact
  interval). The published golf fits share one dataset, so their counts show only how the sampler varies.
- Most models are small. The largest in the first experiments has 53 parameters, the one with an effect for each row, and
  no other there has more than 32. The test on models from other people goes up to 175.
- Two fixes, for the year and for the mixture, also change a prior. They do not show that new coordinates alone suffice.

[acceptance]: ../../notes/performance/nuts-target-acceptance/README.md
[article]: https://arxiv.org/abs/2011.01808
[book]: https://avehtari.github.io/Bayesian-Workflow/
[chain-plan]: https://github.com/axiotypic/axiotypic-dotnet/issues/1546#issuecomment-8221536128
[repair-guide]: ../../bayesian/Convergence.md#let-the-library-try-the-changes
[repair-plan]: https://github.com/axiotypic/axiotypic-dotnet/issues/2535
[rule-plan]: https://github.com/axiotypic/axiotypic-dotnet/issues/2351
[second-plan]: https://github.com/axiotypic/axiotypic-dotnet/issues/1546#issuecomment-8224751835
[third-plan]: https://github.com/axiotypic/axiotypic-dotnet/issues/1546#issuecomment-8227334171
[sampler-change]: https://github.com/axiotypic/axiotypic-dotnet/pull/1569
[test-programs]: https://github.com/axiotypic/axiotypic-dotnet/commit/f70bd77a64d5292fc6c5c084a7359ada3b8b145e2245147095d45e5a34f387cb
[golf]: https://mc-stan.org/learn-stan/case-studies/golf.html
[posteriordb]: https://github.com/stan-dev/posteriordb
