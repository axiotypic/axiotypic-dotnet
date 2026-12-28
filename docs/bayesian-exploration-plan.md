# Remaining work on exploring Bayesian models

The [Bayesian guide](../bayesian/src/Axiotypic.Statistics.Bayesian/README.md) shows what a program can do today. The
[design](bayesian-exploration.md) gives the reasons, and the [review](bayesian-exploration-review.md) maps it to ArviZ.
This page lists what is left. Each row can be a task of its own. Other pages use the task numbers. A number that they use
and that is missing here belongs to finished work.

## Calculations

| Task | Work | Where | Check |
| --- | --- | --- | --- |
| 1.5 | Draws from other software: `ExternalDraws`, from arrays in chain order | `bayesian/` | The same draws, copied through `ExternalDraws`, give the same summary table |
| 1.3 | A median option for `SummaryOptions`, with the median absolute deviation | `bayesian/` | ArviZ within a recorded tolerance |
| 2.4 | The highest density region, which can have several parts | `numerics/` | A mixture of two normals with a known region |
| 3.3 | A calibration curve that can only rise, for yes or no outcomes and ordered ones, with a band | `numerics/`, `bayesian/` | `isoreg` in R |
| 3.4 | Scores for predictive samples and R², in plain and leave-one-out forms, and expectations under LOO weights | `numerics/`, `bayesian/` | The closed form for a normal prediction |
| 3.5 | A survival curve for censored times, for the data and for each simulation | `numerics/`, `bayesian/` | A worked example with a published curve |
| 4.5 | Shift and scale the draws for one row until its score is reliable | `bayesian/` | Exact refits of the same rows |

- Weighted draws give weighted results or a clear refusal. Refuse an autocorrelation of draws that importance selected,
  because they have no time order.
- Leaving out rows is refused for a model that uses `AddLogDensity`, because the library cannot tell which rows a custom
  term uses.

## Figures

`Axiotypic.Statistics.Bayesian.Plot` draws ranks, forests, rankings, simulated data, PIT values, traces and score differences. The
[review](bayesian-exploration-review.md#plots) counts the ArviZ plots that remain:

- 6.2: other figures of one panel
- 6.3: calibration curves, regression lines, ridges and rootograms
- 6.4: pairs, and figures that put two views side by side

A figure has no calculation of its own. The values in it equal a public statistic. Give each new figure a title and a
text description, and show it in the [gallery](../bayesian/samples/Gallery/README.md) in both languages.

## A guide from ArviZ

This is stage 7. Turn the [tables of the review](bayesian-exploration-review.md#statistics) into a guide with the call in
Python, C# and F# side by side. List each place where the numbers differ on purpose. The
[export guide](../bayesian/arviz-export/README.md) already has such a list.

## How to check the numbers

Follow the [rules for every reference](numerical-validation.md#rules-for-every-reference). Do not rely on ArviZ alone,
because it can be wrong or can choose another definition. Use an exact answer where one exists, and repeated simulation
for anything that claims a rate, such as a 95% band.
