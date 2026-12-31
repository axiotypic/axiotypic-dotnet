# Reference values

The Forecasting tests compare their results with six JSON files, which Python scripts write. The .NET build and tests
only read the files, so they do not need Python.

To check or update the values, install [uv](https://docs.astral.sh/uv/) and run these from this directory.
Each script overwrites its JSON file. Use a separate checkout to compare the two sets of results.
Even with the same package versions and seeds, the last digits can differ between machines. Check the generated
inputs as well as the results and run the .NET tests against both sets before replacing a reference.

```shell
uv run --locked simple_forecasts.py
uv run --locked simulations.py
uv run --locked extreme_ranges.py
uv run --locked structural.py
uv run --locked structural_settings.py
uv run --locked structural_smooth.py
```

`yearly_surplus.py` writes no file. It prints the numbers in `YearlySurplusAgreesWithASeparateCalculation`, a test of the
[YearlySurplus sample](../../../samples/YearlySurplus/README.md). Copy them there after a change to the sample.

```shell
uv run --locked yearly_surplus.py
```

## Forecasts and ranges

`simple_forecasts.json` holds seven simulated series with their forecasts.

| Value | Source |
| --- | --- |
| Forecasts, variance of a step and standard errors | A Kalman filter in [statsmodels](https://www.statsmodels.org/), which skips missing values |
| The same, with no missing values | [StatsForecast](https://github.com/Nixtla/statsforecast), whose methods follow R's `forecast` package |
| Standard error of a total | NumPy, which lists the changes that enter each month and adds them up |
| Ends of the ranges | SciPy's Student t distribution. StatsForecast uses the normal distribution, so the script compares its standard errors and not its ranges |

The script stops if two programs differ by more than a relative 1e-9. The .NET tests allow the same error, relative to the
forecast. Both limits were set before the comparison. The series are simulated in the script, so no dataset needs a
license.

## Trend and season

`structural.json` holds seven simulated series with a level, and with a trend, a damped trend or a season of 3, 4 or 12.
One season never changes. Every series has gaps. In all three monthly series, the first reading for the tenth month
comes in year three. `StructuralForecastTests` compares `Forecasters.Structural` with these series.
`TrendAndSeasonTests` checks the state-space filter from the state after the last diffuse reading.

| Value | Source |
| --- | --- |
| Log likelihood, forecasts and their variances | One regression in mpmath with 60 digits, where the starting state is a set of unknown coefficients. A Kalman filter in statsmodels checks each |
| Total of 12 months and its variance | The regression alone, because statsmodels does not report the variance of a total |
| State after the last diffuse reading, and the log likelihood up to it | statsmodels, with an exact diffuse start at the first row |

The state holds the level, the slope and the latest seasonal effects. The slope moves the level before it is damped, and
the newest seasonal effect is minus the sum of the others plus a change. The script stops if the two calculations differ
by more than 1e-9, or a relative 1e-9 for magnitudes above one. The .NET tests allow the same error.
`StructuralForecastTests` tightens the limit to 1e-12 for `small_season`. The limits were set before the comparison.
`KFAS` has not checked these values.

For a damped slope, statsmodels adds minus the log of the damping to the log likelihood for each row before the first
reading. `damped_season_months` starts with two missing rows. The test subtracts both contributions because
`Forecasters.Structural` starts at the first reading.

### Long gaps

`StructuralRegressionTests` holds values for a season of 2 and a damped slope. The readings are 10 in the first row, and
1, 3, 2, 5 and 2 in every second row from the end of a gap. The values come from the same regression in mpmath, with 250
digits: the log determinants of the covariance of the readings and of the information about the starting values, added,
and the weighted sum of the squared residuals. With no measurement error the first reading has no variance, so 1e-120
stands in for it.

### Settings that the history has to show

`structural_settings.json` holds eight series whose variances are unknown. Five come from `structural.json`. The other
three are simulated: two years, ten years, and six years with a slope that changes twice as fast as the range of
settings allows. The script takes several minutes. The number of threads that NumPy uses can change the last digits, and
the best setting a little more where the likelihood is flat.

| Value | Source |
| --- | --- |
| Most likely setting and its log likelihood | SciPy's L-BFGS-B from 64 starts, then Nelder and Mead's method from the best |
| Mean setting, weight near the upper ends, and the ranges for a month and a year | 65,536 settings of a scrambled Sobol sequence over the whole range, weighed by their likelihood |

Each likelihood comes from a regression on the readings themselves, with a QR factorization in NumPy. The library uses
differences between readings, and chooses its settings with a pilot. The script repeats the average with a second
scramble and stops if an end moves by more than 0.1% of the width of its range.

The limits were set before the comparison: 0.5% of the width for each end and mean, 1e-6 for the log likelihood, and 2%
of a setting's range for its mean. `StructuralRegressionTests` checks the calculation of a single setting to 1e-8,
against `structural.json` and against the exact filter at the corners of the ranges. That comparison uses the fitted
scale. With the scale fixed at one, on series that it did not suit, the log likelihood was near −1e6 and the error
reached 2.8e-8.

### Settings of a very smooth history

`structural_smooth.json` holds three simulated series that are so smooth that few even settings fit them. One is a line
with errors near 5e-11. The other two grow toward 1,000 with errors of 1. `structural_smooth.py` integrates over the
gain, the slope and the damping with 40, 40 and 32 nodes of Gauss's rule. It places the nodes of the damping around its
peak for each gain and slope. It repeats that with 28 nodes each, and stops if an end of the range for the year moves by
more than 0.2% of its width. The test allows 0.5% of the width, as for the other series.

## Changing level

`LocalLevelTests` also checks a synthetic history against statsmodels 0.15.0 in the
[local level environment](LocalLevel/pyproject.toml). The model is
`UnobservedComponents(y, "local level", use_exact_diffuse=True)` with no burn-in. Call `filter([1.0, 0.5])`
with the measurement variance first. Use
`[NaN, 10, NaN, NaN, 14, 9, NaN]` for `y`. Compare `filtered_state`, `filtered_state_cov` and the cumulative sum of
`llf_obs` after the first reading. The absolute tolerance is 1e−12. The initial gap contributes zero and the first
reading contributes `−log(2π)/2`. The finite checks use a separate batch calculation with a Cholesky factorization.

### Check the Nile likelihood

Run this command from the repository root with the .NET SDK and uv installed.

```shell
dotnet run --file numerics/test/Axiotypic.Statistics.Forecasting.Tests/ReferenceValues/LocalLevel/CheckNile.cs -c Release --
```

The command uses the same locked environment with Python 3.14 and statsmodels 0.15.0.
It loads the [Nile series](https://www.statsmodels.org/stable/datasets/generated/nile.html) from the installed package
and calls `filter([15099.0, 1469.1])` with the same exact diffuse initialization.

The 100 observations cover 1871 through 1970. Statsmodels describes the data as public domain. The command passes the
readings and reference to the explicit .NET test in memory. The ordinary build and tests require no Python. Follow
the [data source rules](../../../../docs/numerical-validation.md#where-real-data-comes-from) before committing any data.

On December 28, 2026, the reference was −633.4645636488787. The test checks the generated reference against
that value, then checks the .NET likelihood against the generated reference, both to 1e−9 absolute. It checks
the .NET result separately against −633.4646 to 0.00005.

The second explicit test estimates both variances. The same command uses SciPy 1.18.1 to solve the two statsmodels
score equations in log variances with complex-step derivatives. Start at the published pair, at (10000, 1000)
and at (20000, 3000), with measurement variance first. Check convergence and a maximum absolute reference score
of 1e−8 for each run. The default optimizer can stop early even when the rounded likelihood looks right.

An independent calculation on December 28, 2026 used first differences and 55-digit decimal arithmetic.
With measurement variance one and level variance equal to the ratio of the two variances, factor the tridiagonal
covariance with a diagonal of two plus the ratio and adjacent entries of −1. Profile out the scale and solve for
the zero of the derivative in the ratio. This gives measurement variance 15098.51832409628, level variance
1469.176360309515 and log likelihood −633.464563636246. The two methods agree within 1.1e−8 on both variances.

Apply the [estimation tolerances](../../../../docs/forecasting-plan.md#estimate-the-variances) separately from
the fixed check. At the .NET solution, use a dense Cholesky solve on differences to check both log-variance
scores. For a gap of g steps the diagonal of the covariance is `gQ + 2R` and each adjacent entry is `−R`.
This calculation also checks the profile and its derivative on short synthetic series with missing readings.

For the competing maxima test use `[-3, -2, 7, 4, 6, 7, 1, 5, -6]`. Solve the same statsmodels equations from
(11, 11). Compare the result with `filter` at the sample variance and zero level variance. The interior maximum
improves the log likelihood by 0.11612248485034.

### Check closely spaced maxima and zero variances

For the five-reading cases in `LocalLevelEstimationTests`, repeat the 55-digit calculation on differences.
Use the gaps between observed rows for the diagonal and solve for the ratio `a²/(1 − a)` by bisecting in gain
`a`. The following brackets isolate the stationary points used in the tests.

| Gaps | Gain bracket | Log likelihood |
| --- | --- | ---: |
| 1, 1, 1, 10 | 0.47 to 0.475 | −4.973396489025482 |
| 1, 1, 1, 10 | 0.475 to 0.48 | −4.973396489375377 |
| 1, 1, 1, 10 | 0.48 to 0.485 | −4.973396485849926 |
| 1, 1, 1, 1 | 0.648 to 0.66 | −3.822103943620791 |
| 50000, 1, 1, 50000 | 0.00048 to 0.00050 | −14.641882213753648 |

For a separate tie check, change the fifth reading of the nine-reading example from 6 to 4.67004489744303.
Diagonalizing the difference covariance gives a log likelihood of −25.73588808608 at both zero change
variance and a variance share of 0.41119034234.

For three consecutive readings with differences `u` and `v`, the squared orthogonal contrasts are
`(u + v)²/2` and `(u − v)²/2`. At an interior maximum these equal `Q + R` and `Q + 3R` respectively.
Use `R = −uv` to check a small positive variance even when the fitted gain rounds to one. Changing units
by a factor of 2⁻⁵³⁷ gives a further check. The pair (3, 5) scales exactly to subnormal variances, while
the change variance in (6.5, 6) lies halfway between two representable values.

### Check cancellation near a boundary

Keep the original readings for the independent calculation. Factor the difference covariance with 95-digit
decimal arithmetic for the near-boundary cases. Use `Q/R` near a constant level and `R/Q` near a noiseless
walk. Check the sign on each side of the fitted root as well as the variance estimates. A rounded log
likelihood alone cannot resolve such small changes in a variance.

- For readings `[−a, 0, NaN, b]` the gaps are 1 and 2. Solving the two score equations at an interior
  maximum gives `Q = ab + b²/2` and `R = (2a² − 4ab − b²)/6`. At `a = 2³⁰` and `b = 1/a`, Q rounds to one.
- For `[−2a, −a, a, −b]` at the same setting, R rounds to one. The last forecast divided by b is −0.5.
  At a spacing of three months, the readings `[0, 1, −3, −4]` have Q = 2 and R = 0. The same readings
  one month apart have Q = 6 and R = 0.
- At `a = 2⁵⁰⁰` and `b = 2⁻⁶⁰⁰`, b divided by a rounds to zero. The smaller variance rounds to 2⁻¹⁰⁰
  for both `[a, 0, b]` and `[−a, 0, NaN, b]`. Use the closed forms for these cases.
- The orthogonal contrasts for `[1560, 0, 418]` give Q = 2 and R = 652080. Both variances remain
  representable after scaling the readings by 2⁻⁵³⁷.
- In the nine-reading example, replace the fifth reading with the double 4.670044897357002. The log
  likelihood at Q = 0 exceeds the interior maximum by about 7.512e−12. Adding 1048576 to each reading
  leaves every difference unchanged. Both fits must select the same maximum.

### Integrate over the level variances

`LocalLevelWeightingTests` uses synthetic histories. Its short and long series use the same integer recurrence
with seed 17 and gain 0.3. To repeat the independent calculation, use SciPy in the locked LocalLevel environment.
It works with differences between observed readings. This removes the flat starting level without a filter.

1. Form the difference vector `d`, the diagonal matrix `G` of elapsed months and the tridiagonal matrix `C` with
   diagonal 2 and both adjacent diagonals −1. Use `scipy.linalg.eigh(C, G)` to obtain eigenvalues `λ` and columns
   `U`. Let `w = Uᵀd` and let `v` be the last row of `U`.
2. Set `q = a²`, `r = 1 − a` and `z = q + rλ`. The covariance of differences at unit scale is `qG + rC`.
   Its log determinant is `log det G + Σ log z` and the quadratic form is `B = Σ w²/z`. The conditional level
   is the last reading minus `r Σ vw/z`. Its variance `P` is `r − r² Σ v²/z` plus `q` for every trailing gap.
3. Use `scipy.special.roots_legendre` on the angle from 0 to π/2 with `a = sin²(angle)`. For the symmetric
   beta prior of shape `α`, multiply the quadrature weights by `(a(1 − a))^(α − 1/2)` and by
   `exp(−(log det G + Σ log z + m log B)/2)` in log space. Here `m` is the length of `d`. Normalize and use
   `B/(m − 2)` for the conditional mean scale. For the two modes integrate separately up to gain 0.22075854,
   the density minimum between the boundary and the interior maximum, and divide by the whole integral.
4. For a total over `h` months the location is `h` times the level and the squared Student scale is
   `(B/m)(h²P + q Σ j² + hr)`, with `j` from 1 through `h`. Average `scipy.special.stdtr` with `m` degrees of
   freedom and solve for probabilities 0.05 and 0.95 with `scipy.optimize.brentq`. Use 512 quadrature points
   and repeat with 256. The fixed mixture uses the same probability calculation with three degrees of freedom,
   weights 1/4 and 3/4 and the two locations and scales in the test.

Cross-check the moments and endpoint probabilities using adaptive integration with `scipy.integrate.quad_vec`.
At each angle, factor `qG + rC` directly with `cholesky_banded`. Solve for the differences and for the last
coordinate vector with `cho_solve_banded`. These give the quadratic form, the level adjustment and the last
diagonal entry of the inverse for the conditional level variance.

For the separate check of the proposal on the missing-month example, evaluate the difference likelihood at
257 gains `sin²(πi/512)` for `i` from 0 to 256. Normalize its linear interpolant by trapezoidal integration,
mix 80% of it with 20% uniform and invert its integral at each stratum midpoint. Divide the target by that
full density. Recompute at 128, 256 and 512 points independently of the continuous reference.

Use the [agreed limits](../../../../docs/forecasting-plan.md#average-over-settings) for all comparisons.
For the additional concentration check use 2e−4 absolute on the standard deviation of gain.

## Simulations

`simulations.json` holds reference values for the .NET simulations. The tests allow four standard errors plus 0.001
for the shares, and four estimated standard errors for the root mean squared errors.

| Value | Source |
| --- | --- |
| Errors of the [random walk trial](../../../../docs/forecasting-plan.md#results-of-a-trial) | NumPy, from the exact variance of each error |
| How often a range holds the outcome when its assumption is false | 400,000 series for each case, drawn and forecast with NumPy |

## Extreme values

`extreme_ranges.json` holds forecasts of values that differ in size by up to 600 powers of ten, that cancel, or that are
close to the smallest or largest `double`. Some levels are close to 0 or 1. mpmath uses 700 digits for the sums so that
small values survive cancellation. It uses 60 digits to invert Student's t distribution by Newton's method. The .NET tests
allow four units in the last place of an end, plus a relative 1e-12 of its distance from the forecast. That limit was
set before the comparison.
