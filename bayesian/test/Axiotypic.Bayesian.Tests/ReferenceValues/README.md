# Reference values

The Bayesian tests compare their results with the JSON files in this directory. Python scripts write them. The .NET
build and tests only read the files, so they do not need Python or the network.

| Script | Writes | Contents |
| --- | --- | --- |
| `published_posteriors.py` | `published_posteriors.json` | Data, posterior means and mean squares from [posteriordb](https://github.com/stan-dev/posteriordb), with their Monte Carlo standard errors. The script checks each average against the 10,000 reference draws from Stan. |
| `pareto_smoothing.py` | `pareto_smoothing.json` | Pareto smoothed importance sampling from [ArviZ](https://python.arviz.org/): tail shapes, held-out log densities and, for one case, the weights and their effective sample size. The file also holds the log likelihoods that went in and the package versions. |

To update the values, install [uv](https://docs.astral.sh/uv/) and run a script from this directory:

```shell
uv run --locked published_posteriors.py
uv run --locked --group arviz pareto_smoothing.py
```

`published_posteriors.py` names the posteriordb commit that it reads and the day it was read. With nothing changed, it
should leave its file as it was. It needs no packages, so ArviZ has its own dependency group. uv installs that group
only for a command that names it.

## Check the ArviZ results

```shell
uv run --locked --group arviz pareto_smoothing.py --check
```

This compares the file with new results and writes nothing. It lists each difference and then fails. It allows a
relative difference of 1e-13, because NumPy picks its code to suit the processor. For the same reason, writing the file
on another processor can change the last digits.

To move to newer packages, edit `pyproject.toml`, run `uv lock` and then run the check. Explain any value that moved
before you write the file. Commit `uv.lock` and the JSON together.

## Sources and licenses

The inputs to ArviZ come from a formula in the script.

posteriordb uses the BSD 3-Clause License. Its [notice](../THIRD-PARTY-NOTICES.txt) covers the values from it.
Its [licensing rules](https://github.com/stan-dev/posteriordb/blob/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/README.md#licensing)
say that a dataset under another license names it in its own entry. The script stops if one does. The file holds only
the data that the models use.

| Dataset | Origin |
| --- | --- |
| `eight_schools` | Eight estimates and standard errors that [Rubin (1981)](https://doi.org/10.3102/10769986006004377) published. A [posteriordb script](https://github.com/stan-dev/posteriordb/blob/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/posterior_database/data/data-raw/eight_schools/eight_schools.R) lists them. |
| `sblrc` | Simulated by a [posteriordb script](https://github.com/stan-dev/posteriordb/blob/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/posterior_database/data/data-raw/sblr/sblr.R). |
| `kidiq` | A [subsample](https://github.com/stan-dev/rstanarm/blob/master/R/doc-datasets.R) of the National Longitudinal Survey of Youth. |
| `radon_mn` | Home radon measurements in Minnesota, from [survey files](https://github.com/stan-dev/posteriordb/tree/91027f9cdd13b7e76283fec3f2898f59d4b83ec4/posterior_database/data/data-raw/radon) that posteriordb holds. |
| `wells_data` | A [survey](https://github.com/stan-dev/rstanarm/blob/master/R/doc-datasets.R) of households in Bangladesh. |
| `nes_logit_data` | The 1992 National Election Study. |

For the last four, posteriordb cites Gelman and Hill, *Data Analysis Using Regression and Multilevel/Hierarchical
Models* (2007).
