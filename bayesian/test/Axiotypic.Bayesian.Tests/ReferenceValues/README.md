# Distribution reference values

[`DistributionReferenceTests`](../DistributionReferenceTests.cs) compares our log densities and derivatives with
`distributions.json`. `distributions.py` writes that file. It evaluates the textbook formulas with
[mpmath](https://mpmath.org/) at 700 digits. The .NET build and tests only read the JSON, so they need no
Python or R.

The formulas are differences of log gamma values. For large inputs those values are far larger than their difference,
so ordinary arithmetic loses most of its digits. 700 digits leave enough for every case here. Each input is the exact
value of its `double`.

The script also compares the moderate cases with [SciPy](https://docs.scipy.org/doc/scipy/reference/stats.html), and
stops if the two disagree. This checks that the script has the right formula.

## Update the values

Install [uv](https://docs.astral.sh/uv/), then run the script from this directory:

```shell
uv run --locked distributions.py
```

With nothing changed, the script should leave the JSON as it was. To move to newer packages, edit `pyproject.toml` and
run `uv lock` first. Commit `uv.lock` and the JSON together, and check any value that moved.

## Cases

| List | Checks | Cases |
| --- | --- | --- |
| `logGamma` | Value and derivative | Arguments from 1e-300 to 1e300 |
| `beta` | Density of the log odds, and derivatives for both shapes and the log odds | Shapes from 1e-300 to 1e300, and log odds from -1000 to 1000 |
| `betaBinomial` | Log probability, and derivatives for both shapes | No successes, all successes, shapes from 1e-300 to 1e300, and up to 2,147,483,647 trials |
| `binomialProbability` | Log probability, and the derivative for the probability | No successes, all successes, probabilities from 1e-300 to 1 - 2⁻⁵³, and up to 2,147,483,647 trials |
| `binomialLogit` | Log probability, and the derivative for the log odds | The same counts, and log odds from -700 to 1000 |
| `logNormal` | Density of the logarithm, and derivatives for the log mean, the log standard deviation and the logarithm | Values up to exp(705) and down to exp(-705) |
| `halfNormalData` | Density of an observed value, and the derivative for the scale | Values of 0, of the smallest and the largest `double`, and up to 30 scales |
| `logNormalData` | Density of an observed value, and derivatives for the log mean and the log standard deviation | Values from the smallest to the largest `double` |
| `betaData` | Density of an observed value, and derivatives for both shapes | Values from the smallest `double` to 1 - 2⁻⁵³, and shapes from 1e-300 to 1e15 |

The beta and log-normal densities include the change of variables from the value to its coordinate. For observed values
it is the change back, from the coordinate to the value. The JSON holds the log of that term as `jacobian`. The tests
check that each result would fail without it, wherever the term is not zero.

## Tolerances

The script sets each tolerance from the inputs. It does not use our results. Each one is `16 × ε` times a scale, where
`ε` is 2⁻⁵². The scale adds up the sizes of the terms that a good method cannot avoid. A plain difference of log gamma
values fails these bounds for large inputs.

Write `d(O, E)` for `O ln(O / E) - O + E`. It is never negative, and it is zero when `O` and `E` agree. The scales use
these symbols:

- For the beta, `x` is the probability, `y` is `1 - x`, `s` is `α + β` and `e` is `|β x - α y|`. The balance point is
  the log odds `ln(α / β)`, where `e` is zero. `t` is the size of `ln(α / β)` for log odds within 1 of that point, and
  zero elsewhere. `r` is `e + α y t`.
- For the beta-binomial, `k` is the successes, `m` is the failures, `n` is `k + m` and `N` is `α + β + n`. `E` is the
  count that would make the observed rate and the prior rate agree, such as `(α + k)(α + β) / N` for `α`.
- For the derivatives, `q(z)` is `(1 + |ln min(z, 1)|) / (1 + z)`, the size of `ln z - ψ(z) - 1 / z`. The reciprocals in
  the digamma values can be huge and nearly equal, and `c` is the size of what is left of them. It is `β / (α (α + β))`,
  or `n / ((α + β) N)` without successes.
- For the binomial, `p` is the probability, `q` is `1 - p`, and `k`, `m` and `n` are as above. `C` is the log of the
  number of ways to choose `k` of `n`.
- For the log-normal, `z` is `(ln x - μ) / σ`. For the half-normal, `s` is its scale and `z` is `x / s`.
- For an observed value, `v` is its logarithm or, for the beta, its log odds. A `double` holds `v` with a relative
  error, and the terms with `v` allow for it.

| Result | Scale |
| --- | --- |
| Log gamma of `z` | `1 + (1 + z) \|ln z\|` |
| Its derivative | `1 + \|ln z\| + 1 / z` |
| Beta | `1 + \|ln α\| + \|ln β\| + \|ln s\| + e t + d(α, s x) + d(β, s y)` |
| Beta, derivative for `α` | `β / (α s) + q(α) + r / α + \|ln(s x / α)\|`, and the same for `β` with `y` |
| Beta, derivative for the log odds | `r` |
| Beta-binomial | `1`, plus `\|ln\|` of `α`, `β`, `α + β`, `α + k`, `β + m`, `N` and `n`, plus `d(O, E)` for `α`, `β`, `k` and `m` |
| Beta-binomial, derivative for `α` | `c + q(α) + \|k β - m α\| / (N α) + \|ln(E / α)\|`, and the same for `β` |
| Binomial | `1 + C + k \|ln p\| + m \|ln q\|` |
| Binomial, derivatives | `k / p + m / q` for the probability, `k q + m p` for the log odds |
| Log-normal | `1 + \|ln σ\| + z²` |
| Log-normal, derivatives | `\|z\| / σ` for `μ` and for the logarithm, `(1 + z²) / σ` for `σ` |
| Half-normal value | `1 + \|ln s\| + z²` |
| Half-normal value, derivative for `s` | `(1 + z²) / s` |
| Log-normal value | `1 + \|ln σ\| + z² + \|v\| + \|z v\| / σ` |
| Log-normal value, derivatives | `(\|z\| + \|v\| / σ) / σ` for `μ`, `(1 + z² + 2 \|z v\| / σ) / σ` for `σ` |
| Beta value | The beta scale, plus `e \|v\| + \|ln x\| + \|ln y\|` |
| Beta value, derivatives | The beta scale, plus `y \|v\|` for `α` or `x \|v\|` for `β` |

The terms with `t` allow for the rounding of `ln(α / β)`. They matter only for large shapes close to the balance point.

## Sums of logarithms

`log_sum_exp.py` writes `log_sum_exp.json`, which [`LogSumExpTests`](../LogSumExpTests.cs) reads. Run it with
`uv run --locked log_sum_exp.py`. It adds up the exponentials directly. mpmath has exponents of any size, so none of them
rounds to zero or overflows, and 60 digits are enough. The script stops if SciPy's `logsumexp` disagrees.

| List | Checks | Cases |
| --- | --- | --- |
| `vectors` | The logarithm of one total, and its derivatives | One term, equal terms, and terms from -1e6 to 1e6 |
| `pairs` | The same for two operands, element by element | Both orders, ties, and terms from -1e6 to 1e6 |
| `spreads` | The same for 3,000 to 10,000 terms | The test repeats the arithmetic that makes the terms. The JSON holds some of the derivatives |

Each tolerance is `16 × ε` times a scale, as above. `M` is the largest term, `R` is the result and `w` is the
derivative, which is the share of a term in the total. `d` is the distance of a term from `M`, and `D` is the average of
`d` with the shares as weights. An exponential carries the rounding of its own distance, which is where `d` and `D` come
from.

| Result | Scale |
| --- | --- |
| Logarithm of the total | `1 + \|M\| + \|R\| + D` |
| Derivative for a term | `w (1 + d + D)` |

A share computed as the exponential of the term minus the result fails these bounds. At 1e6 the result alone has a
rounding error of about 1e-10.

## Sums over an unknown

`sum_out.py` writes `sum_out.json`, which [`SumOutTests`](../SumOutTests.cs) reads. Run it with
`uv run --locked sum_out.py`. It multiplies and adds probabilities themselves with 80 digits, and never uses their
logarithms before the end. Derivatives come from [mpmath's](https://mpmath.org/) numerical differentiation of that density.

| List | Checks |
| --- | --- |
| `coal` | The density of two Poisson rates that change in an unknown year, and its derivatives |
| `coalPosterior` | The exact mean and standard deviation of the year and of both rates, and the probability of each year |
| `mixture` | The density of a mixture of two normal distributions, and its derivatives. SciPy checks the moderate cases |

**Coal mining accidents.** The counts are the yearly numbers of explosions in British coal mines with 10 or more deaths.
We made them from the dates in the data frame `coal` of an R package: a year's count is the number of dates in it.

| | |
| --- | --- |
| Package | [boot](https://cran.r-project.org/package=boot) 1.3-30, published on 26 February 2024 |
| License | `License: Unlimited` in its `DESCRIPTION` file, with no other terms |
| Retrieved | 24 December 2026, as `boot_1.3-30.orig.tar.gz` from the Ubuntu archive |
| Original publication | R. G. Jarrett, "A note on the intervals between coal-mining disasters", *Biometrika* 66, 191-193 (1979) |
| Where the package took them | D. J. Hand et al., *A Handbook of Small Data Sets*, Chapman and Hall (1994) |

The 191 dates run from March 1851 to March 1962. We left out the last one, because 1962 is not complete. Other sources
differ by one accident in a few years, so their answers differ a little.

**The exact answer.** Each rate has an exponential prior with a mean of 1. If the year of the change is known, a rate with
`s` accidents in `n` years has a gamma distribution with shape `1 + s` and rate `1 + n`. The integral over both rates is
then `Γ(1 + s) / (1 + n)^(1 + s)` for one, times the same for the other. The script adds that up over the 111 possible
years. The bounds for the fit were set before the first run: a tenth of the exact standard deviation for each mean and
standard deviation, and 0.015 for the probability of a year.

**The readings** of the mixture are invented.

Each tolerance of a density is `32 × ε` times the sum of the sizes of the logarithms in it, over all observations. For the
mixture these are `1 + |ln p| + |ln σ| + z²` for each reading and group, where `p` is the share of the group and `z` is
`(x - m) / σ`. A derivative carries the same errors through the weights, so its scale multiplies that size by the size of
the derivatives of the terms.

## Chain diagnostics from R

`chain_diagnostics.R` writes `chain_diagnostics.json`, which [`RankDiagnosticsTests`](../RankDiagnosticsTests.cs) and
[`ChainDiagnosticsTests`](../ChainDiagnosticsTests.cs) read:

- **Rank diagnostics** come from R's [posterior](https://mc-stan.org/posterior/) package. One case tests the cap
  that it puts on a sample size.
- **Diagnostics on the original scale** come from R's `var` and `acf`. The script ends the sum of autocorrelations as
  [`ChainDiagnostics`](../../../src/Axiotypic.Bayesian/ChainDiagnostics.cs) does, because `posterior` uses another rule.
  These values check the arithmetic, but not the choice of rule.

The [Regression guide](../../../../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/README.md#check-the-values)
says how to install R and the locked packages. Its commands work in this directory too. To check the file, run:

```shell
Rscript chain_diagnostics.R --check
```

The check allows a difference of 5e-14 for R-hat, 5e-13 for a sample size on the original scale and 5e-12 for the
others. To lock newer packages, name `jsonlite`, `posterior` and `renv` in `renv::snapshot`.
