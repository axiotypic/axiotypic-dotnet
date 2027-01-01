# Open saved draws in ArviZ

[`saved_draws.py`](saved_draws.py) reads a file that `Axiotypic.Statistics.Bayesian` saved. It returns the
[DataTree](https://docs.xarray.dev/en/stable/generated/xarray.DataTree.html) that [ArviZ](https://python.arviz.org/)
uses, and can write it as netCDF. The .NET build and tests do not need it.

## Run it

Install [uv](https://docs.astral.sh/uv/) and Git. To include the [ImageMath fix](https://github.com/python-pillow/Pillow/pull/10641),
uv builds Pillow from a pinned commit. Install the [Pillow build prerequisites](https://pillow.readthedocs.io/en/stable/installation/building-from-source.html)
for your platform. On Ubuntu, install `build-essential`, `libjpeg-dev` and `zlib1g-dev`.

Run the script from this directory. The first command lists the variables, and the second also writes a netCDF file:

```shell
uv run --locked saved_draws.py schools.axiotypic
uv run --locked saved_draws.py schools.axiotypic --netcdf schools.nc
```

To use the tree in Python, run `uv run --locked python` here:

```python
import arviz as az
from saved_draws import read_draws, write_netcdf

tree = read_draws("schools.axiotypic")
az.summary(tree, ci_prob=0.9)
az.plot_forest(tree).savefig("schools.png")
write_netcdf(tree, "schools.nc")
```

For prior draws, add `group="prior"` to the ArviZ call.

`write_netcdf` turns off the mark for missing values that xarray adds to a file, because the draws have none. Open the
file with `xarray.open_datatree("schools.nc")`.

**Before you share a tree or a netCDF file**, check what it reveals. A reader who knows the model can often work out a
response from its log likelihoods and the parameters. To leave out the entire `log_likelihood` group, use
`--no-log-likelihood` on the command line or `read_draws(path, include_log_likelihood=False)` in Python.

The `training_data` attribute describes the original saved file. It stays `derived` if that file includes log likelihoods
or kept variables marked as having a value per training row. Even with `none`, group keys and element names can identify
people. Any predictions and observed values you supply go into the tree and the netCDF file, whatever the mark.

## Leave one out and compare fits

In .NET, [save the log likelihoods](../Saved-draws.md#save-log-likelihoods-for-loo-and-waic) with
`WithLogLikelihoods`. The script puts each response in `log_likelihood`. For example, `y` has dimensions `chain`, `draw`
and `y_row`, with rows numbered from 0. For totals from `ByGroup`, the last dimension is `y_group`, with the integer
keys in their saved order. In that case LOO leaves out a whole group at a time.

For a [censored response](../Likelihoods.md#fit-censored-and-truncated-values) named `y`,
`tree["log_likelihood/y"].attrs["kind"]` is `"censored"`. An exact row contributes a log density and a range
contributes a log probability. The file omits the reports and the limits for entry into the sample. Before you
compare fits in ArviZ, check that those limits and reports match in row order.

These two test fits have the same response `y`. Give `var_name` to choose a response when a file has several.

```python
import arviz as az
from saved_draws import read_draws

pooled = read_draws("tests/files/pooled.axiotypic")
regression = read_draws("tests/files/scored.axiotypic")
score = az.loo(pooled, var_name="y", pointwise=True)
print(score.elpd, score.pareto_k)
print(az.compare({"pooled": pooled, "regression": regression}, var_name="y"))
```

Check that the fits use the same responses, units and order before comparing them. Saved draws alone cannot establish
this. These small examples give Pareto warnings. Inspect the estimates of k before relying on the scores.

## Compare predictions with observations

The saved file holds neither predictions nor observed responses. Pass them to `read_draws` in Python, keyed by the
original response names. This example simulates new observations for the intercept model above, whose noise has
standard deviation 1.

```python
import numpy as np

y = np.array([0.5, 1.5, 1.0])
mean = pooled["posterior/mean"].values
predicted = np.random.default_rng(7).normal(mean[..., None], 1, size=(*mean.shape, len(y)))
tree = read_draws(
    "tests/files/pooled.axiotypic",
    posterior_predictive={"y": predicted},
    observed_data={"y": y},
)
az.plot_ppc_dist(tree, kind="ecdf", num_samples=10).savefig("check.png")
```

Supply finite numbers in fitted row order. Predictions have shape `(chains, draws, rows)` and observations have shape
`(rows,)`, even for one row. The script copies the arrays. If you supply both groups, response names and row counts
must match. Row counts must also match any saved per-row likelihoods, even with `include_log_likelihood=False`.
Group totals have their own dimension.

## What the tree holds

| Draws | Groups | Sample dimensions |
| --- | --- | --- |
| `PriorDraws` | `prior` | `chain`, `draw` |
| `Posterior` | `posterior`, `sample_stats` and optionally `log_likelihood`, `posterior_predictive`, `observed_data` | `chain`, `draw` except for `observed_data` |
| `ResampledPosterior` | `posterior` | `sample` |
| `UpdatedPosterior` | Refused, because the draws have weights and ArviZ would ignore them | |
| `ImportedPosterior`, and any draws that began with one | Refused, because the script does not read them | |

For weighted draws that did not begin with an import, call `Resample()` in .NET, save the result and open that file.
Draws that began with an import keep a record of it after `Resample()`, so the script refuses them too.

**`sample_stats`** has one value for each draw of a fit:

| Name | Field in the file |
| --- | --- |
| `lp` | `logDensity` |
| `acceptance_rate` | `meanAcceptance` |
| `tree_depth` | `depth` |
| `n_steps` | `leapfrogSteps` |
| `diverging` | `termination`, if it is `divergence` |
| `energy` | `energy`. `az.bfmi` needs it, and gives the same values as `Ebfmi` in .NET. |

Resampled draws have no `sample_stats`, because those records describe the original run.

**Labels.** Each dimension keeps its name and has these labels:

- the column names of a design, for coefficients;
- the group keys;
- the element names;
- otherwise the positions, from 0.

A group effect also has the attribute `design_column`, the column that it multiplies. The names `school.slope1.effect`
and `school.slope2.effect` do not show it.

The coefficients of an approximate curve have the attributes `curve_center`, `curve_half_width` and `curve_kernel`. The
first two give the interval of the sine waves, so you can calculate the curve at any input in it:

```python
import numpy as np
from saved_draws import read_draws

coefficients = read_draws("tests/files/curve.axiotypic")["posterior/trend.coefficients"]
center, half_width = coefficients.attrs["curve_center"], coefficients.attrs["curve_half_width"]
inputs = np.array([0.5, 4, 8])
waves = np.arange(1, coefficients.shape[-1] + 1)
angles = np.pi * waves * (inputs[:, None] - center + half_width) / (2 * half_width)
curve = coefficients.values @ (np.sin(angles) / np.sqrt(half_width)).T
```

`curve` has the shape chains, draws, inputs. The independent normal values, such as `trend.z`, do not have these
attributes, because they give the curve only after another calculation.

**Two dimensions with one name.** Dimensions with the same name and the same labels become one. If the labels differ, or
their order, each one gets its own name. The first keeps `item`, and the others get `item_2`, `item_3` and so on, in the
order of the variables in the file. If the file already has a dimension or a variable named `item_2`, that one keeps its
name and the numbers skip it. Dimensions that have only positions stay apart, unless they are one dimension in the file,
because nothing shows that their elements match. A variable has at most one dimension besides the sample dimensions.

**Repeated column names.** A design can have two columns with one name. Labels must differ, so each of these columns gets
its position too, counted from 0: `Intercept (0)` and `Intercept (1)`. The attribute `saved_labels` of the dimension
lists the names from the file, in order.

**Names that cannot stay.** Some names would make a variable disappear or cause an error, so the tree changes them:

| Name in the file | Reason | Name in the tree |
| --- | --- | --- |
| The name of a variable, for a dimension | A tree has one list of names for both | `item_2`, as above. The variable keeps its name. |
| `chain`, `draw`, `sample` | ArviZ uses them for the draws, and `az.extract` makes `sample` for every fit | `sample_2` |
| `ci_bound`, `label`, `summary` | `az.summary` adds dimensions with these names | `summary_2` |
| `__values__` | xarray reads it from netCDF as a variable with no name | `__values___2` |
| `.`, `..` | They mean a group | `_` |
| Any name with `/` or a null character | `/` separates groups, and netCDF cannot hold a null character | `cost_benefit` for `cost/benefit` |
| Any name with `_nc4_non_coord_` | h5netcdf removes this text | `_nc4-non_coord_` in its place |

If a variable gets another name, the script gives a warning, and the attribute `saved_name` holds the name from the file.
`write_netcdf` reads the names back and gives an error if one is missing. It also gives an error if a label or a saved
name has a null character.

**What it leaves out.** The tree does not hold the coordinates on the sampler's scale, the largest energy increase of
each transition, what warm-up learned, or the checks of an update.

## Resampled draws

The draws of a chain are in no order, so the effective sample size means nothing for them. The tree gives them the one
dimension `sample`. It therefore has no R-hat, even if each chain moved only its own draws. .NET gives R-hat for those
draws. In ArviZ 1.4.0:

- `az.summary(tree)`, `az.rhat(tree)`, `az.ess(tree)` and `az.mcse(tree)` give an error.
- `az.summary(tree, kind="stats", sample_dims="sample")` gives means and intervals.
- **`az.ess` and `az.mcse` with `sample_dims="sample"` still give numbers.** Do not use them. They treat the draws as one
  chain.

## Compare the results with .NET

The means and standard deviations agree, and so do split R-hat and most bulk sample sizes. Set `ci_prob=0.9` for the
interval that a .NET summary shows. The differences come from the methods:

| Result | .NET | ArviZ 1.4.0 |
| --- | --- | --- |
| Interval | 90% unless you choose another | 89% unless you choose another |
| Tail sample size | At 5% and 95% | At the ends of the interval, so at 5.5% and 94.5% unless you set `ci_prob=0.9` or `prob=(0.05, 0.95)` |
| Tail sample size, if the 95% point is exactly a draw | That draw is in the upper tail | It is not |
| Bulk and tail sample sizes, if half a chain has an odd number of draws | Ends the sum of autocorrelations where R's `posterior` package does | Can add one more pair |
| Rank R-hat, odd chains | Measures distances from the median of all draws | Leaves out the middle draw of each chain first |
| Rank R-hat, ties | The two draws nearest the median are equally far from it, and share a rank | Rounding can give them different ranks |
| Sample size for the mean, short chains | Adds pairs up to the first one that is not positive | Also stops a few lags before the end |
| R-hat of a single chain | Compares its two halves. `CheckSampling()` does not pass. | NaN |
| A quantity that never changes | The sample sizes are NaN | The sample sizes are the number of draws |

[`test_diagnostics.py`](tests/test_diagnostics.py) applies the .NET rules to the same draws and gets the .NET results, to
10 digits for R-hat and 9 for sample sizes.

**LOO.** For the pooled fit, the total and pointwise log predictive densities and Pareto k agree within `1e-10`, both
for rows and for group totals. In the regression fit, two rows have a tie between the two smallest ratios in the tail
of eight. ArviZ 1.4.0 skips the Pareto fit when the first quartile equals the minimum, reports `NaN` for k and uses the
unsmoothed weights. .NET fits the tail. The test checks the unsmoothed result separately.

A file marks each row or group [without trials](../Model-comparison.md#compare-predictive-accuracy). .NET leaves these
units out of the standard error of a score. The tree does not hold the marks, and ArviZ counts every unit, so the two
standard errors then differ.

Both libraries round the tail size down. The sizes can still differ because .NET estimates relative efficiency from
each unit's likelihood and ArviZ 1.4.0 uses a common efficiency from the posterior variables.

## What it checks

The script treats the file as untrusted. It checks the size, then the checksum, the version of the layout, the position
of each array, and the name and version of the format. Only then does it read the other fields. Nothing in a file can
name a type or run code. An error starts with one of the words in
[Rules for saved files](../../docs/saved-files.md#errors).

It reads versions 1 to 5 of `axiotypic.posterior`. A preview of the library that did not save energies wrote files that
this script refuses with `MissingField`. The .NET reader refuses them too.

The script checks every part that it uses, with the same ranges as the .NET reader. For example, a transition must end
with a divergence exactly when its energy increase is above the limit. It does not repeat the checks of parts that the
tree leaves out, such as the history of an update or the likelihood of each response. It also accepts keys that differ
only in case where the library ignores case, and dimensions and schemas that nothing uses. The library never writes
either.

## Run the tests

```shell
uv run --locked pytest
```

[`tests/WriteTestFiles.cs`](tests/WriteTestFiles.cs) writes the files in `tests/files`. It also writes `expected.json`,
with the hashes, names, summaries and LOO scores that .NET has for the same draws in memory.

The version 5 file `limited.axiotypic` has a censored response and a prior with different bounds for each element.
The version 5 file `table.axiotypic` has two tables of effects, with groups for both sides of one and for the columns of
the other. The version 5 file `categories.axiotypic` has three shares per child, and the categories have numbers for keys.
The version 5 file `standardized.axiotypic` has coefficients that the model calculates from standardized values.

Version 4 added proportions. For each group the tree keeps all K shares and their labels. The file also holds the
K − 1 log odds that the sampler used for that group. The version 4 fixtures cover a normal prior (`normal.axiotypic`),
three shares (`shares.axiotypic`) and three shares per child (`grouped.axiotypic`). The tests also read
`counts.axiotypic` from version 3, `bounded.axiotypic` and `curve.axiotypic` from version 2 and the remaining files
from version 1. To add a file, write only that one.

```shell
dotnet run --file tests/WriteTestFiles.cs -c Release -- tests/files limited
```

Without names, the program writes every file again, in the newest version. With nothing changed, it writes the same bytes
on the same platform. Another processor can give other draws.

uv uses the Python version in `.python-version`, here and in CI. Any release of Python 3.14 should also work.

To move to newer packages, edit `pyproject.toml`, run `uv lock` and run the tests. If ArviZ has changed a method, a test
fails, and the tables above need a correction.
