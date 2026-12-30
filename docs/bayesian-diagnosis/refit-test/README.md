# Does a refit to simulated data show why a fit failed?

After a failed fit, take a draw from it, simulate a dataset from that draw, and fit the same model again. The simulated
data suit the model by design. The [first trial](../README.md#does-the-trouble-need-the-real-data) tried this on a few
models. This test tries it on models that other people wrote. [Issue 1547][issue] asked for it.

**Result.** No. The recipe missed two of the three marks that we set before the test. A failure that did not recur was
about as common in sound models as with data made for another model. So the [guide][guide] shows the recipe with
these limits, and the library has no method for it.

## The plan and the marks

A [comment on the issue][plan] fixed the models, the sizes and the marks before any of these refits ran. We changed none
of them afterwards. Each failed fit gets one more fit of the same data and three fits of simulated data. *Did not recur*
means that at least two of those three passed `CheckSampling`. Counts are for each model first, and then averaged over
the models of a row, so that no model dominates. The first row averages the datasets of a model first, as the plan says.
The last row adds up both lengths of run for each model.

| Mark | Result | |
| --- | --- | --- |
| Data made for another model: did not recur in at least 80%, and in at least 50% for every model | 58% on average. 0% for `dugongs_model` and 33% for `low_dim_gauss_mix` | **Missed** |
| Another fault: did not recur in at most 10%, and in less than 50% for every model | 2% on average, and at most 27% | Met |
| No fault: in at most 10%, the failure did not recur and the second fit of the same data failed | 25% on average, and from 6% to 50% for each model | **Missed** |

The last pair of results would mislead a user most. It looks exactly like data that do not suit the model. If each
length with a failed fit gets equal weight instead, the average is 29%. Both miss the mark.

| Row | Failed fits | Second fit passed | Did not recur | Did not recur, and second fit failed |
| --- | --- | --- | --- | --- |
| Data made for another model | 96 | 15 | 32 | 25 |
| Another fault | 121 | 9 | 3 | 2 |
| No fault | 167 | 52 | 63 | 35 |

**The first row is a test on other datasets, and not of a known mismatch.** The plan called it "the data do not suit the
model". A reviewer found that this is wrong for one pair. `low_dim_gauss_mix` and `low_dim_gauss_mix_collapse` differ
only in how they label the two means, so data made for one suit the other. Without that pair the failure did not recur
in 29 of 88 fits, and the first mark is still missed.

**In 12 fits of the second row nothing was refitted.** They are all the fits of `far_starts`, where the simulation
failed. The table and the mark count them as failures that came back. The failure did so in 106 of the 109 fits that
ran.

## Every model

*Second fit* counts the failed fits whose second fit of the same data passed. *Simulated* counts the refits to simulated
data that passed, out of three for each failed fit.

**Data made for another model.**

| Model | Data | Failed | Second fit | Simulated | Did not recur | And second fit failed |
| --- | --- | --- | --- | --- | --- | --- |
| `dugongs_model` | `gp_pois_regr` | 16 of 16 | 0 | 0 | 0 | 0 |
| `dugongs_model` | `kilpisjarvi_mod` | 16 of 16 | 0 | 0 | 0 | 0 |
| `dugongs_model` | `one_comp_mm_elim_abs` | 1 of 16 | 1 | 0 | 0 | 0 |
| `garch11` | `normal_2` | 2 of 6 | 1 | 5 | 2 | 1 |
| `low_dim_gauss_mix` | `arma` | 16 of 16 | 1 | 24 | 8 | 8 |
| `low_dim_gauss_mix` | `garch` | 12 of 16 | 3 | 12 | 2 | 2 |
| `low_dim_gauss_mix` | `hmm_gaussian_simulated` | 11 of 16 | 2 | 10 | 3 | 2 |
| `low_dim_gauss_mix` | `low_dim_gauss_mix_collapse` | 8 of 16 | 3 | 10 | 3 | 2 |
| `one_center` | two centers | 14 of 16 | 4 | 42 | 14 | 10 |

**Another fault.**

| Model | Data | Failed | Second fit | Simulated | Did not recur | And second fit failed |
| --- | --- | --- | --- | --- | --- | --- |
| `arma11` | `arma` | 11 of 12 | 6 | 13 | 3 | 2 |
| `eight_schools_centered` | `eight_schools` | 12 of 12 | 0 | 0 | 0 | 0 |
| `far_starts` | counts | 12 of 12 | 0 | 0 | 0 | 0 |
| `far_starts_one_draw` | counts | 12 of 12 | 0 | 0 | 0 | 0 |
| `logit_cauchy` | separated | 12 of 12 | 0 | 2 | 0 | 0 |
| `low_dim_gauss_mix_collapse` | `low_dim_gauss_mix_collapse` | 12 of 12 | 0 | 3 | 0 | 0 |
| `normal_mixture` | `normal_2` | 11 of 12 | 3 | 3 | 0 | 0 |
| `normal_mixture_k` | `normal_5` | 3 of 3 | 0 | 0 | 0 | 0 |
| `radon_hierarchical_intercept_centered` | `radon_mn` | 12 of 12 | 0 | 3 | 0 | 0 |
| `radon_variable_intercept_slope_centered` | `radon_mn` | 12 of 12 | 0 | 0 | 0 | 0 |
| `radon_variable_slope_centered` | `radon_mn` | 12 of 12 | 0 | 1 | 0 | 0 |
| `year` | `kilpisjarvi_mod` | 12 of 12 | 0 | 0 | 0 | 0 |

**No fault.** *Draws* is the number for each chain.

| Model | Draws | Failed | Second fit | Simulated | Did not recur | And second fit failed |
| --- | --- | --- | --- | --- | --- | --- |
| `arK` | 1,000 | 0 of 24 |  |  |  |  |
| `arK` | 250 | 18 of 24 | 8 | 22 | 6 | 1 |
| `dugongs_model` | 1,000 | 1 of 24 | 0 | 2 | 1 | 1 |
| `dugongs_model` | 400 | 16 of 24 | 5 | 16 | 3 | 2 |
| `eight_schools_noncentered` | 1,000 | 1 of 24 | 1 | 3 | 1 | 0 |
| `eight_schools_noncentered` | 300 | 9 of 24 | 3 | 15 | 6 | 5 |
| `gp_regr` | 1,000 | 0 of 24 |  |  |  |  |
| `gp_regr` | 300 | 6 of 24 | 3 | 12 | 4 | 2 |
| `logit_normal` | 1,000 | 0 of 24 |  |  |  |  |
| `logit_normal` | 200 | 13 of 24 | 3 | 19 | 7 | 5 |
| `low_dim_gauss_mix` | 1,000 | 1 of 24 | 0 | 3 | 1 | 1 |
| `low_dim_gauss_mix` | 300 | 6 of 24 | 3 | 12 | 5 | 2 |
| `near_starts` | 1,000 | 0 of 24 |  |  |  |  |
| `near_starts` | 400 | 20 of 24 | 6 | 22 | 7 | 3 |
| `one_center` | 1,000 | 0 of 24 |  |  |  |  |
| `one_center` | 300 | 14 of 24 | 8 | 22 | 9 | 4 |
| `radon_partially_pooled_centered` | 1,000 | 2 of 24 | 0 | 3 | 1 | 1 |
| `radon_partially_pooled_centered` | 500 | 21 of 24 | 4 | 17 | 5 | 4 |
| `radon_variable_intercept_slope_noncentered` | 1,000 | 2 of 24 | 2 | 6 | 2 | 0 |
| `radon_variable_intercept_slope_noncentered` | 500 | 21 of 24 | 2 | 8 | 2 | 2 |
| `year_centered` | 1,000 | 0 of 24 |  |  |  |  |
| `year_centered` | 200 | 16 of 24 | 4 | 13 | 3 | 2 |

## What we learned

- **The supposed sign of unsuitable data was as common in sound models.** The failure did not recur and the second fit
  failed in 25 of 96 fits in the first row (26%), and in 35 of 167 in the last (21%).
- **A persistent fault showed itself.** It came back in 106 of the 109 fits that ran. All the exceptions come from
  `arma11`.
- **A failure that comes back says little about the data.** It came back in 64 of the 96 fits in the first row. All 33
  failed fits of `dugongs_model` are among them. The simulated data keep the published predictors, and some of those
  probably do not suit this model. The plan named that risk.
- **`low_dim_gauss_mix` gave mixed answers.** A draw from its failed fit often gives data that are hard for this model
  too.
- **Two models of four behaved as we hoped.** With one center for data that have two, the failure did not recur in 14 of
  14. It did not recur for `garch11` either, but only two of those fits failed.
- **Run longer first.** At the default length, sound models failed 7 of 264 fits. The runs near the limit were short by
  choice, so that about half of them would fail.

## Limits

- Data made for another model are an artificial kind of misfit. Real data usually miss by less.
- The first row has four models and the results differ widely between them. A different set of models could move its
  average a lot.
- In the first two rows, most fits of a model share one dataset. Their counts mainly show how the sampler varies.
- In the last row most settings are near the limit because the run is short. Few are there because of the shape of the
  posterior.
- `hmm_gaussian` took about 12 minutes for each fit, so we left it out before the test. Two models of the book have no
  proper posterior. The library stops with an error, so there is no draw to simulate from.
- In all 12 fits of `far_starts`, `Model.Simulate` threw because a stuck chain had a rate that is too large for a count.
  The plan did not say how to count this. We counted it as a refit that did not pass. We then added
  `far_starts_one_draw`, which was not in the plan. It simulates from the chosen draw alone. It could not simulate in 3
  of its 12 fits, and the failure came back in the other 9. This row is not in the totals.
- The files come from Linux x64. Another platform rounds differently, so compare totals and not single fits.

## Do the models match their sources?

We wrote each model in this library from the published code. For the eight with reference results in posteriordb, a fit
gives the same posterior means within Monte Carlo error: `arK`, `arma11`, `garch11`, `low_dim_gauss_mix`,
`eight_schools_noncentered`, `gp_regr`, `kilpisjarvi` and `kidscore_interaction_c`. The others have no reference there.

## Run it

Clone [posteriordb][posteriordb] at commit `91027f9`. This folder does not copy its data.

```shell
cd docs/bayesian-diagnosis/refit-test
dotnet run --file RefitTest.cs -c Release -- table results.csv
dotnet run --file RefitTest.cs -c Release -- refits path/to/posteriordb 101 12 eight_schools_centered
```

| Command | What it does | File |
| --- | --- | --- |
| `screen`, seeds 1 to 3 | Fits each model to each dataset, to see which fits fail. Slow models had one seed, or none | [screen.csv](screen.csv) |
| `calibrate`, seeds 1 to 12 | Finds the length of run at which about half of the fits pass | [calibration.csv](calibration.csv) |
| `refits`, from seed 101 | Runs the test: 16 seeds in the first row, 12 in the second and 24 in the last. `garch11` had 6 and `normal_mixture_k` had 3 | [results.csv](results.csv) |
| `means` | Prints posterior means to compare with posteriordb | |
| `table` | Prints the counts above | |

The names of models can follow the number of seeds, as in `low_dim_gauss_mix@arma` for one dataset. The models are from
[posteriordb][posteriordb], the page of [common failures][failures] in the book "Bayesian Workflow", and
[Yao, Vehtari and Gelman][yao].

[failures]: https://avehtari.github.io/Bayesian-Workflow/problems/problems.html
[guide]: ../../../bayesian/Sampling.md#refit-a-failed-model-to-simulated-data
[issue]: https://github.com/axiotypic/axiotypic-dotnet/issues/1547
[plan]: https://github.com/axiotypic/axiotypic-dotnet/issues/1547#issuecomment-8222552934
[posteriordb]: https://github.com/stan-dev/posteriordb
[yao]: https://arxiv.org/abs/2006.12335
