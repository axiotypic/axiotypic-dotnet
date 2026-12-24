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

## Student t

`student_t.py` writes `student_t.json`, which [`StudentTReferenceTests`](../StudentTReferenceTests.cs) reads. It uses the
functions, the packages and the `16 × ε` of `distributions.py`. Run it in the same way:

```shell
uv run --locked student_t.py
```

| List | Checks | Cases |
| --- | --- | --- |
| `studentT` | Density, and derivatives for the degrees of freedom, the location and the scale | Degrees of freedom from 1e-300 to 1e300, and values from 1e-200 to 1e300 |
| `halfStudentT` | Density of the logarithm, and derivatives for the degrees of freedom, the scale and the logarithm | The same degrees of freedom, and logarithms from -1000 to 1000 |
| `halfStudentTData` | Density of an observed value, and derivatives for the degrees of freedom and the scale | Values of 0, and of the smallest and the largest `double` |
| `halfStudentTMean` | Mean for a scale of 1 | Degrees of freedom from 1 + 2⁻⁵² to 1e300 |

`ν` is the degrees of freedom, `s` is the scale and `z` is the distance from the location over `s`. `L` is
`ln(1 + z² / ν)`, and `q` is `z² / (ν + z²)`. `G` is the derivative of the log density at zero for `ν`. `t` is
`|ln x| + |ln s|`, the size of the rounding in `ln z` where the input is the logarithm of a value `x`. It is zero for an
observed value.

| Result | Scale |
| --- | --- |
| Value | `1 + \|ln min(ν, 1)\| + \|ln s\| + (ν + 1) L / 2 + (ν + 1) q (1 + t)`, plus `t` |
| Derivative for `ν` | `(L - q) / 2 + q / (2 ν) + G + (q² + q (1 - q) / ν) t` |
| Derivative for the location | Its own size |
| Derivative for `s` | `(1 + (ν + 1) q (1 + 2 (1 - q) t)) / s` |
| Derivative for the logarithm | `1 + (ν + 1) q (1 + 2 (1 - q) t)` |
| Mean | Its own size |

## Gamma and exponential

`gamma_exponential.py` writes `gamma_exponential.json`, which [`GammaReferenceTests`](../GammaReferenceTests.cs) reads.
It uses the functions, the packages and the `16 × ε` of `distributions.py`. Run it in the same way:

```shell
uv run --locked gamma_exponential.py
```

| List | Checks | Cases |
| --- | --- | --- |
| `gamma` | Density of the logarithm, and derivatives for the shape, the rate and the logarithm | Shapes from 1e-300 to 1e15, rates from 1e-200 to 1e300, and logarithms from -1e9 to 709 |
| `gammaData` | Density of an observed value, and derivatives for the shape and the rate | Values from the smallest to the largest `double` |
| `exponential` | Density of the logarithm, and derivatives for the rate and the logarithm | Logarithms from -1000 to 709 |
| `exponentialData` | Density of an observed value, and the derivative for the rate | Values of 0, and from the smallest to the largest `double` |

`a` is the shape, `b` is the rate, `x` is the value and `m` is `b x`. `d(O, E)` is defined under
[Tolerances](#tolerances). `t` is `|ln x| + |ln b|`, the size of the rounding in `ln m`. `f` is `|ln a|` where `m` differs
from `a` by more than half of `a`, and zero elsewhere. Only there does the density need the logarithm of the shape.

| Result | Scale |
| --- | --- |
| Gamma | `1 + \|ln a\| + d(a, m) + \|a - m\| t + a f` |
| Gamma, derivative for `a` | `ln a - ψ(a) + \|ln(m / a)\| + t + f` |
| Gamma, derivative for the logarithm | `\|a - m\| + m (1 + t)`, and this over `b` for the rate |
| Gamma value | The gamma scale, plus `\|ln x\|` |
| Exponential | `1 + \|ln b\| + m`, plus `\|ln x\|` for the density of the logarithm |
| Exponential, derivatives | `1 + m` for the logarithm, and this over `b` for the rate |

## Negative binomial

`negative_binomial.py` writes `negative_binomial.json`, which
[`NegativeBinomialReferenceTests`](../NegativeBinomialReferenceTests.cs) reads. It uses the functions, the packages and
the `16 × ε` of `distributions.py`, with 1000 digits. Run it in the same way:

```shell
uv run --locked negative_binomial.py
```

| List | Checks | Cases |
| --- | --- | --- |
| `mean` | Log probability, and derivatives for the mean and the overdispersion | Means from 1e-300 to 1e300, overdispersions of 0 and from 1e-300 to 1e300, and counts from 0 to 2,147,483,647 |
| `logMean` | Log probability, and derivatives for the logarithm of the mean and the overdispersion | Logarithms from -800 to 800, where the mean itself is not a `double` |

`y` is the count, `m` is the mean and `k` is the overdispersion. `s` is `1 / k` and `v` is `1 + k m`. `e` is `(m - y) /
v`, the expected count less the count, and `δ` is `-k e`. `d(O, E)` is defined under [Tolerances](#tolerances). `D` is
`d(s, s - e)`, which falls to zero with `k`. `C` is `ln v + ln(1 + k y)`. `h(z)` is `z² (ln z - ψ(z)) - z / 2`, which
stays between 0 and 1/12.

| Result | Scale |
| --- | --- |
| Value | `1 + ln(1 + k y) + ln y + d(y, y + e) + D + \|e\| (1 + \|ln m\|)` |
| Value where `\|e\| > y / 2` | The same, plus `y (\|ln m\| + C + ln y)` |
| Value where `\|δ\| > 1/2` | The same, plus `s C` |
| Derivative for `ln m` | `(m + y) / v + m (1 + k y) \|ln m\| / v²`, and this over `m` for the mean |
| Derivative for `k` | `s D + \|e\| m (1 + \|ln m\|) / v`, plus `y / (2 (1 + k y)) + h(s) + h(y + s) / (1 + k y)²` for a count above 0 |
| Derivative for `k` where `\|δ\| > 1/2` | The same, plus `s² C` |

Where `k` is 0, each scale is its limit. A double holds `ln m` with a relative error, and the terms with `\|ln m\|` allow
for it. The derivative for `ln m` is small where `e` is, so its scale uses the change in `e` for a change in `ln m`.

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
