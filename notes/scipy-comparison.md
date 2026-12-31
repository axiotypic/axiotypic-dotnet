# Axiotypic and SciPy

The closest matches to SciPy include dense real linear algebra, one-dimensional interpolation and integration, and
statistical resampling. The choice of method still matters. Both libraries can fit a curve by least squares. If a decay
rate must stay positive, SciPy lets you set a lower bound in the least-squares solver. In Axiotypic you would need to
change how you express the rate or use a different optimizer.

SciPy covers more kinds of scientific computation. A sparse matrix solve, a stiff differential equation or interpolation
on a two-dimensional grid can each prevent a direct port. Within statistics, the largest differences are the range of
distributions and the choice of tests. In the other direction, Axiotypic offers regression formulas, mixed models,
Bayesian sampling, causal analysis and prediction pipelines that would usually need other Python packages.

**For Pearson permutation tests, use [`PermutationTest.PearsonPairings`][pearson].** With one extreme value, this
method counts one order in 720 in the upper tail. The general callback counts 120. [The example
below](#when-counting-every-permutation-still-gives-a-different-answer) checks both results against an integer count.
The [feature proposals](#proposed-work) cover other tests, distribution fitting and numerical methods.

## Scope and evidence

This compares [Axiotypic at `357885c9d`][snapshot] with SciPy 1.18.1, the version in the [reference tests][versions].
The [SciPy 1.18 manual][api] lists 18 top-level modules. The comparison covers SciPy itself. NumPy, pandas,
statsmodels, scikit-learn and other Python packages have separate APIs.

The tables describe the snapshot. Later additions include the [exact binomial test][one-proportion],
the [Weibull distribution][amounts] and [sparse least squares][sparse-solve].

The tables compare tasks people can perform through public calls. A match can cover only some inputs or options. A gap
means the review found no direct public equivalent in the checkout. The review includes the public APIs of Numerics
([shipped][num-api], [unshipped][num-next]) and Statistics ([shipped][stats-api], [unshipped][stats-next]). It also
covers related libraries where they perform the same task. Unshipped members can change before release. The
[package list][packages] distinguishes the libraries that the build packs from development projects.

## How much of a task carries over?

Each row counts the choices for one SciPy call. Adding the rows would give the same weight to a distance formula and a
differential equation solver. It would also miss differences in inputs, outputs and defaults.

| SciPy call | Choices shared | Axiotypic equivalent and limit |
| --- | ---: | --- |
| [`stats.bootstrap`][bootstrap] | 3 of 3 | [Percentile, basic and BCa intervals][resampling]. Axiotypic resamples one sample, whose elements can be pairs. |
| [`stats.permutation_test`][permutation] | 3 of 3 | [`TwoSample`, `Paired` and `Pairings`][resampling] cover independent groups, swaps within pairs and changes of pairing. [`PearsonPairings`][pearson] compares Pearson correlations exactly within the third design. SciPy also accepts more than two samples for some designs. |
| [`cluster.hierarchy.linkage`][linkage] | 5 of 7 | [Single, complete, average, weighted and Ward][clusters]. Ward needs the original observations and Euclidean distance. Centroid and median linkage are absent. |
| [`spatial.distance.pdist`][pdist] | 6 of 20 | [Euclidean, squared Euclidean, Manhattan, Chebyshev, cosine and correlation][metrics]. The denominator counts the documented names, including aliases. Manhattan is `cityblock`. |
| [`integrate.solve_ivp`][ivp] | 2 of 6 | [RK23 and RK45][ode] adjust their step size. SciPy also has DOP853, Radau, BDF and LSODA. Axiotypic adds fixed steps with Euler, midpoint and RK4. |
| [`optimize.least_squares`][nonlinear] | 1 of 3 | [Levenberg-Marquardt][optim] fits an unconstrained problem. SciPy also has `trf` and `dogbox` for problems with bounds. |

## Map of the SciPy modules

### Numerical methods

| SciPy module | What carries over to Axiotypic | Where a port needs more work |
| --- | --- | --- |
| [`linalg`][linalg] | [Real matrix operations][dense], triangular solves, LU, Cholesky, QR, singular values and vectors, symmetric eigenproblems and [least squares][ls]. | For a matrix with dependent columns use `SolveMinimumNorm`. Ordinary `Solve` needs independent columns. SciPy also handles complex factorizations, nonsymmetric and generalized eigenproblems, Schur decomposition and matrix exponentials. |
| [`sparse`][sparse] | [Compressed rows][csr], construction from coordinates, row selection, column scaling, products with a vector or dense matrix, including transpose products. | No product of two sparse matrices, general [sparse solver][spsolve] or [sparse graph algorithms][csgraph] such as shortest paths. A sparse ridge fit is a specific use of the storage. |
| [`optimize`][optimize] | [Bisection and Brent for a bracketed root, bounded scalar minimization, L-BFGS, L-BFGS-B and nonlinear least squares][optim]. | No general solver for systems of nonlinear equations, coupled constraints, linear or mixed-integer programs, or global search such as differential evolution. L-BFGS-B bounds individual parameters. |
| [`integrate`][integrate] | [Trapezoid and Simpson rules][integration], cumulative forms, fixed Gaussian rules and adaptive Gauss-Kronrod on finite or infinite intervals. [Initial-value problems][ode] have events and interpolation between steps. | No direct multidimensional integration like `cubature`, boundary-value solver or stiff solver. Stiff systems can force the available methods to take very small steps for stability. |
| [`interpolate`][interpolate] | [One-dimensional curves][curves] include step, linear, cubic spline, cubic Hermite, shape-preserving cubic (PCHIP) and Akima. A fitted curve supports slopes, areas and searches for a given value. | No direct equivalents of `RegularGridInterpolator`, `griddata` or `RBFInterpolator` for data in several dimensions. |
| [`differentiate`][differentiate] | [Least squares][optim] can estimate derivatives of residuals. [Savitzky-Golay][curves] estimates derivatives from sampled data. | SciPy estimates first and second derivatives of functions supplied by the caller. The [development project for automatic differentiation][ad] instead follows the operations in a model to compute gradients. |
| [`special`][special] | [Gaussian rules][integration] expose nodes and weights. Distribution methods expose some probabilities and inverses. Bayesian expressions support `Functions.LogGamma`. | [Gamma functions][gamma-code] and the [incomplete beta function][beta-code] are internal to Numerics. They do not provide a general public counterpart to `scipy.special`. There is no comparable collection of Bessel and Airy functions. |

### Statistics, distances and signals

| SciPy module | What carries over to Axiotypic | Where a port needs more work |
| --- | --- | --- |
| [`stats`][scipy-stats] | [Summaries, correlations, tests, probability distributions][stats], regression and [resampling][resampling]. | [The statistical comparison](#statistics-in-more-detail) separates coefficients from tests and individual distributions from general fitting. |
| [`cluster`][cluster] | [Hierarchical clustering][clusters] from rows or distances. Cut a tree by height or requested group count. | [K-means][kmeans] is planned. There is no general vector quantization API. Ties can change the merge order. Compare group membership before comparing labels. |
| [`spatial`][spatial] | [`Distances.Pairwise`, `Cross`, `ToSquare` and `ToCondensed`][clusters] cover the main [distance layouts][distance]. Both store pairs in the same order. | No comparable nearest-neighbor search tree, convex hull, Delaunay triangulation or library of 3D rotations. |
| [`fft`][fft] | [Real and complex Fourier transforms][signal], inverses, frequency bins, shifts and reusable plans for one dimension. | No direct multidimensional transforms or discrete cosine and sine transforms. Keep the original length to invert an odd-length real signal. |
| [`fftpack`][fftpack] | The same one-dimensional Fourier operations overlap here. | SciPy labels this module legacy. Use `scipy.fft` for comparisons of new work and count the overlap once. |
| [`signal`][scipy-signal] | [One-dimensional real convolution and correlation][signal], lag indices, autocorrelation, [moving averages and Savitzky-Golay filters][curves]. | No comparable range of digital filter design, power spectrum estimation, peak finding or multidimensional convolution. |

### Other scientific tools

| SciPy module | Difference in scope |
| --- | --- |
| [`constants`][constants] | [Quantities and units][values] describe measured values. SciPy also supplies a searchable table of physical constants and their uncertainties. |
| [`datasets`][datasets] | The repository has [reference data][reference] for testing. SciPy offers public loaders for sample images and an electrocardiogram. |
| [`io`][io] | Axiotypic supports tabular data through [CSV][csv] and [Arrow][arrow]. No corresponding readers for MATLAB files, Matrix Market matrices or WAV audio were found. |
| [`ndimage`][ndimage] | [Drawing and rendering pixels][raster] serve a different task from filtering multidimensional images, finding connected regions and measuring them. |
| [`odr`][odr] | Ordinary regression treats predictors as given. Orthogonal distance regression allows measurement errors on both axes. SciPy has deprecated this module. |

## Statistics in more detail

| Task in [`scipy.stats`][scipy-stats] | Axiotypic route | What to check |
| --- | --- | --- |
| Summarize a sample | [`Stats` and `SampleShape`][stats] cover quantiles, spread, skewness and kurtosis. | [All nine Hyndman and Fan quantile rules][quantiles] are available. SciPy also offers Harrell-Davis. To match SciPy's default `skew` and `kurtosis`, use `PopulationSkewness` and `PopulationKurtosis`. |
| Measure association | [Pearson, Spearman and Kendall tau-b][correlation], plus partial, distance and concordance correlations. [`PearsonPairings`][pearson] tests for association by rearranging the second sample. | The `Stats` correlation calls return coefficients. SciPy's `pearsonr` and `kendalltau` also return p-values. Specify the same null hypothesis and test method before comparing p-values. |
| Estimate a distribution from data | [`EmpiricalDistribution` and `KernelDensity.Estimate`][stats] give a step function or a smooth density curve. | The smooth curve can reflect probability at a boundary. SciPy's [`gaussian_kde`][kde] also works in several dimensions. |
| Compare means | [`TTest.OneSample`, `Paired` and `TwoSample`][tests] cover the usual t-tests. For one-way analysis of variance, fit a Gaussian model with one categorical predictor and read `OverallTest`. | The [NIST tests][anova] demonstrate the equal-variance F test on 11 datasets. This route does not cover every option of `f_oneway` or follow-up tests such as `tukey_hsd`. |
| Test counts and proportions | [Chi-squared tests][tests], proportion intervals and [tables of counts][tables]. For small tables use [`FisherExact.Test` for independent groups or `McNemar.Exact` for paired answers][exact]. | For a two-by-two table, `ExactTail.ProbabilityOrder` matches the two-sided rule in [`fisher_exact`][fisher]. McNemar's test uses a binomial probability of one half for discordant pairs. The snapshot lacked an [exact binomial test][binom] for a single proportion. |
| Plan a study | [Power and sample size][power] for t-tests and two proportions are in the [unshipped API][stats-next]. | Match the assumed effect, group sizes, significance level and choice of tails. Power is the chance of rejecting the null hypothesis under the assumed effect. |
| Check distributions or compare ranks | [Shapiro-Wilk][normality] tests normality. A caller can supply a statistic to [`PermutationTest`][resampling]. | No dedicated counterparts to `mannwhitneyu`, `wilcoxon`, `kruskal` or `ks_2samp`. The general permutation routine applies its own tolerance when comparing callback results. |
| Adjust many p-values | Individual tests report p-values. | No direct equivalent to `false_discovery_control` for limiting the expected share of false positives among the results declared significant. |
| Generate points for simulation | Axiotypic has [reproducible random streams][numerics]. | No direct equivalent to [quasi-random sequences][qmc] such as Sobol and Halton, which spread points more evenly over a region. |

### How many distributions?

At the snapshot, the [Statistics distribution directory][distributions] contained **13 continuous and 3 discrete**
concrete classes for one variable. The [shipped API][stats-api] had 11 continuous distributions and all three discrete
distributions. The [unshipped API][stats-next] added the noncentral t and noncentral F distributions.

The [three count distributions][counts] answer different questions. Use binomial for successes in independent trials,
Poisson for events at a constant rate and hypergeometric for successes in a sample drawn without replacement. The
hypergeometric distribution also gives the first cell count in Fisher's test when the margins are fixed.

The [Bayesian negative binomial model][bayes-nb] handles counts whose variance exceeds their mean. The standalone
Statistics library then lacked that distribution, the Weibull distribution and a general counterpart to `stats.fit`
for estimating parameters from a sample.

SciPy 1.18.1 exports **110 continuous and 21 discrete** names under the following rule. Count each name in
`scipy.stats.__all__` whose value is an instance of `rv_continuous` or `rv_discrete`. This counts names, including
aliases and special cases. It excludes the newer class-based interface and distributions of several variables. The
Axiotypic count uses the two base classes `ContinuousDistribution` and `DiscreteDistribution`. It excludes multinomial
models, correlation matrices and distributions available only inside Bayesian models.

These counts measure the size of two interfaces. They do not count distinct mathematical families. For example, the
binomial distribution with one trial also models a Bernoulli outcome. Check the operations you need, such as an upper
tail probability, an inverse, sampling or a fit from data.

## Six checks with the same data

The checks used the .NET 11.0.101 SDK in Release mode and SciPy 1.18.1 in the [locked environment][versions].
The numbers below are rounded. The checks compare selected results and make no claim about relative speed or general
accuracy.

| Calculation and inputs | Axiotypic | SciPy | How to match the calls |
| --- | --- | --- | --- |
| Two-sided t-test on the [guide samples][tests] `[10.2, 11.5, 9.8, 12.1, 10.9]` and `[8.9, 9.4, 10.1, 9.0]` | `TTest.TwoSample` gives p = 0.018751. Welch's test allows different variances. | [`ttest_ind`][ttest] gives p = 0.022413. It assumes equal variances. | Use `equal_var=False` in SciPy for Welch's test or `equalVariances: true` in Axiotypic for the pooled test. Both matched to six decimal places. |
| Fisher's exact test for [3 of 5 versus 7 of 8 recoveries][exact] | `FisherExact.Test` gives p = 0.510490 with `ExactTail.ProbabilityOrder` and 0.629371 with `ExactTail.Doubled`. | [`fisher_exact([[3, 2], [7, 1]])`][fisher] gives p = 0.510490. | The first rule counts every table no more likely than the observed one. Doubling the smaller one-sided probability can give a different answer. |
| Mean of a gamma distribution with shape 3 and rate 2 | [`GammaDistribution(3, 2).Mean`][gamma-local] gives 1.5. | [`gamma(a=3, scale=2).mean()`][gamma] gives 6. | Use `scale=0.5` for a mean of 1.5. Scale is the reciprocal of rate. |
| Running integral of `y = [0, 0.25, 4]` at `x = [0, 0.5, 2]` | [`CumulativeSimpson`][integration] gives `[0, 1/24, 8/3]`. | [`cumulative_simpson`][simpson] gives `[1/24, 8/3]`. | Pass `initial=0` in SciPy to keep the integral aligned with the input rows. |
| Natural cubic spline through `(0,0), (1,1), (2,0), (3,2)`, evaluated at 13 | With [`Interpolation.CubicSpline(x, y, SplineBoundaryCondition.Natural)`][curves], `Evaluate(13)` returns NaN by default. | [`CubicSpline(x, y, bc_type="natural")(13)`][cubic] continues the last polynomial and gives about −902. | Both libraries default to not-a-knot boundaries. With natural boundaries, use `extrapolate=False` in SciPy to match NaN or `Extrapolation.Extend` in Axiotypic to match −902. The data end at 3, so extrapolation needs a separate justification. |

Also specify the bootstrap method when comparing intervals. [Axiotypic][resampling] defaults to percentile intervals.
[SciPy][bootstrap] defaults to bias-corrected and accelerated (BCa) intervals. BCa adjusts the quantiles for bias and for
how the uncertainty changes with the estimate. To compare the limits, use the same resampled observations in both
libraries.

### When counting every permutation still gives a different answer

Set both samples to `[0, 1, 2, 3, 4, 1000000]`. Hold the first fixed. Rearrange the second in all 720 possible orders.
For a one-sided test of positive association, count the orders with Pearson correlation at least as high as the observed
value, 1. Divide the count by 720. Each order must be equally likely under the hypothesis being tested.

The table gives the number of orders in the upper tail out of 720. The second and third rows change only the last
value in both samples. For the first row, one order gives p = 0.001389 and 120 orders give p = 0.166667.

| Last value | `PearsonPairings` | `Pairings` with `Stats.PearsonCorrelation` | SciPy `permutation_test` with `pearsonr` | Independent integer count |
| ---: | ---: | ---: | ---: | ---: |
| 1,000,000 | 1 | 120 | 1 | 1 |
| 10,000,000 | 1 | 120 | 5 | 1 |
| 1,000,000,000 | 1 | 120 | 120 | 1 |

Only the original order can give a correlation of 1. A perfect positive correlation requires the same increasing order,
and the six values are distinct. The largest value dominates the correlation. With that value held in place, rearranging
the other five produces 120 correlations very close to 1.

In the first row, the second-highest correlation in SciPy was about `1.2e-12` below 1. The [SciPy tie
rule][permutation] allows a gap of about `2.2e-14` here. The [Axiotypic callback][tie-code] allows up to `1e-10`,
so it counts all 120 as ties. That allowance protects against [rounding errors in decimal data][tie-tests]. As the
outlier grows, even distinct correlations can round to the same number. Both calls still visit every order.

Rearrangement leaves both means and both sums of squared deviations unchanged. The correlations therefore have the
same order as the sums of paired products. In the first row, integer arithmetic gives one maximum of 1,000,000,000,030.
In the last row, the exact maximum is 1,000,000,000,000,000,030. A `double` cannot distinguish it from the next sum.

[PR #1540][pearson-pr] added `PearsonPairings<T>` to the [unshipped API][stats-next]. It compares the sums exactly
and reports the usual coefficient separately. Both samples must have the same type. The method checks at runtime
for `double`, `int`, `long` or `decimal`. Exact ordering applies to the supplied values. If the units are decimal,
converting to `double` first can change which observations tie. The [investigation of ties](permutation-ties/README.md)
also checks zero correlation and decimal measurements.

This C# example repeats the first row. `IsExact` means that the test enumerated every order. It says nothing about
how a callback rounded its results.

```csharp
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

double[] x = [0, 1, 2, 3, 4, 1_000_000];
var upper = AlternativeHypothesis.Greater;
var result = PermutationTest.PearsonPairings(x, x, 720, new Philox(42), upper);
var callback = PermutationTest.Pairings(x, x, Stats.PearsonCorrelation, 720, new Philox(42), upper);
Console.WriteLine((result.IsExact, result.Permutations, result.PValue));
Console.WriteLine((callback.IsExact, callback.Permutations, callback.PValue));
```

In SciPy, pass one sample to the permutation routine so it only rearranges the second argument of the correlation.
Neither call needs random draws.

```python
import numpy as np
from scipy import stats

x = np.array([0, 1, 2, 3, 4, 1_000_000], dtype=float)
result = stats.permutation_test(
    (x,), lambda y: stats.pearsonr(x, y).statistic,
    permutation_type="pairings", alternative="greater", vectorized=False, n_resamples=720,
)
print(len(result.null_distribution), result.pvalue)
```

The independent check uses whole numbers and counts the orders that attain the original sum.

```python
from itertools import permutations

values = [0, 1, 2, 3, 4, 1_000_000]
observed = sum(v * v for v in values)
scores = [sum(a * b for a, b in zip(values, order)) for order in permutations(values)]
print(observed, max(scores), sum(score >= observed for score in scores))
```

## Where the comparison goes the other way

SciPy supplies many of the calculations needed to build a model. Axiotypic also supplies the following tools for the
analysis around those calculations.

| Task | Axiotypic support |
| --- | --- |
| Prepare and fit a model | [Labeled tables][frames], [formulas and design matrices][modeling], [Gaussian, binomial, Poisson and mixed models][regression], contrasts and standard errors that allow for groups of related observations. |
| Estimate uncertainty in a Bayesian model | [Sample a posterior with the No-U-Turn Sampler][bayesian], check whether chains agree, estimate sampling error, predict observations and compare models. |
| Plan a causal analysis | [Specify the assumed relationships between variables and find adjustment sets][causal]. These are sets of variables to account for when estimating an effect under the graph's assumptions. |
| Train and explain a predictor | [Fit preprocessing and prediction within cross-validation][learning], fit [Gaussian processes][gp] and [explain a prediction with Shapley values][shap]. |
| Present results | [Build statistical plots][plots] from the data and fitted results. |

The checkout also includes [log-linear models][categorical], [forecasting and backtests][forecast] and
[automatic differentiation][ad] as development projects. They are outside the [Numerics package list][packages].

## Proposed work

[Issue #1605][tracker] tracks these proposals from the comparison. Each issue gives an example and checks for the
implementation.

| Question | Proposed method |
| --- | --- |
| Does a count of successes agree with a specified probability? | [Exact binomial test][binom] |
| How do two groups compare by rank? | [Mann-Whitney U][mann] for independent groups or [Wilcoxon signed-rank][wilcoxon] for paired observations |
| How do several independent groups compare? | [Kruskal-Wallis][kruskal] for ranks or [Tukey's method][tukey] for simultaneous comparisons of means |
| Where do two sample distributions differ most? | [Two-sample Kolmogorov-Smirnov test][ks] |
| How can I limit the expected share of false positives among the results I report as significant? | [False discovery rate control][fdr]. [Holm adjustment][holm] addresses the risk of even one false rejection. |
| How can I compare permutation scores before rounding them? | [Caller-defined ordering][ordering] for statistics other than Pearson correlation |
| Which distributions can I use for counts with extra variation or for lifetimes? | [Negative binomial][nb] for counts and [Weibull][weibull] for lifetimes |
| How can I estimate a distribution from observations? | [Fit parameters by maximum likelihood][fit] or [estimate a joint density with Gaussian kernels][multi-kde] |
| How can I spread simulation points across a region? | [Sobol][sobol] and [Halton][halton] sequences |
| How can I fit a model when a dense matrix would be too large? | [Iterative sparse least squares][sparse-ls] using LSQR or LSMR |
| How can I keep a fitted rate within physical limits? | [Bounded nonlinear least squares][bounded] |

[Issue #590][stiff] records the decision to defer a stiff differential equation solver. Reconsider it when a real
problem runs too slowly with the existing solvers or a planned model needs one.

[snapshot]: https://github.com/axiotypic/axiotypic-dotnet/tree/357885c9d6815a1cc74067c0e24b6f2fe2e3c92ba8e376b11236765e41ada69a
[tracker]: https://github.com/axiotypic/axiotypic-dotnet/issues/1605
[binom]: https://github.com/axiotypic/axiotypic-dotnet/issues/1606
[mann]: https://github.com/axiotypic/axiotypic-dotnet/issues/1607
[wilcoxon]: https://github.com/axiotypic/axiotypic-dotnet/issues/1608
[kruskal]: https://github.com/axiotypic/axiotypic-dotnet/issues/1609
[ks]: https://github.com/axiotypic/axiotypic-dotnet/issues/1610
[fdr]: https://github.com/axiotypic/axiotypic-dotnet/issues/1611
[tukey]: https://github.com/axiotypic/axiotypic-dotnet/issues/1613
[ordering]: https://github.com/axiotypic/axiotypic-dotnet/issues/1614
[nb]: https://github.com/axiotypic/axiotypic-dotnet/issues/1615
[weibull]: https://github.com/axiotypic/axiotypic-dotnet/issues/1616
[fit]: https://github.com/axiotypic/axiotypic-dotnet/issues/1617
[multi-kde]: https://github.com/axiotypic/axiotypic-dotnet/issues/1618
[sobol]: https://github.com/axiotypic/axiotypic-dotnet/issues/1619
[halton]: https://github.com/axiotypic/axiotypic-dotnet/issues/1620
[sparse-ls]: https://github.com/axiotypic/axiotypic-dotnet/issues/1621
[bounded]: https://github.com/axiotypic/axiotypic-dotnet/issues/1622
[holm]: https://github.com/axiotypic/axiotypic-dotnet/issues/1602
[kmeans]: https://github.com/axiotypic/axiotypic-dotnet/issues/1493
[stiff]: https://github.com/axiotypic/axiotypic-dotnet/issues/590#issuecomment-8119063717
[pearson-pr]: https://github.com/axiotypic/axiotypic-dotnet/pull/1540

[api]: https://docs.scipy.org/doc/scipy-1.18.0/reference/index.html
[bootstrap]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.bootstrap.html
[cluster]: https://docs.scipy.org/doc/scipy/reference/cluster.html
[constants]: https://docs.scipy.org/doc/scipy/reference/constants.html
[csgraph]: https://docs.scipy.org/doc/scipy/reference/sparse.csgraph.html
[cubic]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.interpolate.CubicSpline.html
[datasets]: https://docs.scipy.org/doc/scipy/reference/datasets.html
[differentiate]: https://docs.scipy.org/doc/scipy/reference/differentiate.html
[distance]: https://docs.scipy.org/doc/scipy/reference/spatial.distance.html
[fft]: https://docs.scipy.org/doc/scipy/reference/fft.html
[fftpack]: https://docs.scipy.org/doc/scipy/reference/fftpack.html
[fisher]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.fisher_exact.html
[gamma]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.gamma.html
[integrate]: https://docs.scipy.org/doc/scipy/reference/integrate.html
[interpolate]: https://docs.scipy.org/doc/scipy/reference/interpolate.html
[io]: https://docs.scipy.org/doc/scipy/reference/io.html
[ivp]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.integrate.solve_ivp.html
[kde]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.gaussian_kde.html
[linalg]: https://docs.scipy.org/doc/scipy/reference/linalg.html
[linkage]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.cluster.hierarchy.linkage.html
[ndimage]: https://docs.scipy.org/doc/scipy/reference/ndimage.html
[nonlinear]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.optimize.least_squares.html
[odr]: https://docs.scipy.org/doc/scipy/reference/odr.html
[optimize]: https://docs.scipy.org/doc/scipy/reference/optimize.html
[pdist]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.spatial.distance.pdist.html
[permutation]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.permutation_test.html
[qmc]: https://docs.scipy.org/doc/scipy/reference/stats.qmc.html
[scipy-signal]: https://docs.scipy.org/doc/scipy/reference/signal.html
[scipy-stats]: https://docs.scipy.org/doc/scipy/reference/stats.html
[simpson]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.integrate.cumulative_simpson.html
[sparse]: https://docs.scipy.org/doc/scipy/reference/sparse.html
[spatial]: https://docs.scipy.org/doc/scipy/reference/spatial.html
[special]: https://docs.scipy.org/doc/scipy/reference/special.html
[spsolve]: https://docs.scipy.org/doc/scipy/reference/sparse.linalg.html
[ttest]: https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.ttest_ind.html

[ad]: ../numerics/src/Axiotypic.Numerics.AutomaticDifferentiation/README.md
[anova]: ../numerics/test/Axiotypic.Statistics.Regression.Tests/NistAnovaTests.cs
[arrow]: ../numerics/src/Axiotypic.DataFrames.Arrow/README.md
[bayesian]: ../bayesian/src/Axiotypic.Statistics.Bayesian/README.md
[bayes-nb]: ../bayesian/src/Axiotypic.Statistics.Bayesian/NegativeBinomial.cs
[beta-code]: ../numerics/src/Axiotypic.Numerics/BetaFunction.cs
[categorical]: ../numerics/src/Axiotypic.Statistics.Categorical/README.md
[causal]: ../causal/src/Axiotypic.Causal/README.md
[clusters]: ../numerics/src/Axiotypic.Statistics/README.md#pairwise-distances-and-hierarchical-clustering
[correlation]: ../numerics/src/Axiotypic.Statistics/README.md#correlation
[counts]: ../numerics/src/Axiotypic.Statistics/README.md#counts
[csr]: ../numerics/Sparse-matrices.md
[csv]: ../numerics/src/Axiotypic.DataFrames.Csv/README.md
[curves]: ../numerics/Interpolation.md
[dense]: ../numerics/Linear-algebra.md
[distributions]: ../numerics/src/Axiotypic.Statistics/Distributions/
[exact]: ../numerics/src/Axiotypic.Statistics/README.md#exact-tests-for-small-tables
[forecast]: ../numerics/src/Axiotypic.Statistics.Forecasting/README.md
[frames]: ../numerics/src/Axiotypic.DataFrames/README.md
[gamma-code]: ../numerics/src/Axiotypic.Numerics/GammaFunctions.cs
[gamma-local]: ../numerics/src/Axiotypic.Statistics/Distributions/GammaDistribution.cs
[gp]: ../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md
[integration]: ../numerics/Integration.md
[learning]: ../learning/src/Axiotypic.MachineLearning/README.md
[ls]: ../numerics/Least-squares.md
[metrics]: ../numerics/src/Axiotypic.Statistics/DistanceMetric.cs
[modeling]: ../numerics/src/Axiotypic.Statistics.Modeling/README.md
[normality]: ../numerics/src/Axiotypic.Statistics/README.md#shapirowilk-test
[numerics]: ../numerics/src/Axiotypic.Numerics/README.md
[ode]: ../numerics/Differential-equations.md
[optim]: ../numerics/Optimization.md
[packages]: ../numerics/eng/PackageContract.jsonc
[pearson]: ../numerics/Statistical-resampling.md#test-pearson-correlation
[power]: ../numerics/src/Axiotypic.Statistics/README.md#power-and-sample-size
[num-api]: ../numerics/src/Axiotypic.Numerics/PublicAPI.Shipped.txt
[num-next]: ../numerics/src/Axiotypic.Numerics/PublicAPI.Unshipped.txt
[stats-api]: ../numerics/src/Axiotypic.Statistics/PublicAPI.Shipped.txt
[stats-next]: ../numerics/src/Axiotypic.Statistics/PublicAPI.Unshipped.txt
[plots]: ../plot/src/Axiotypic.Plot/README.md
[quantiles]: ../numerics/src/Axiotypic.Statistics/QuantileMethod.cs
[raster]: ../drawing/src/Axiotypic.Drawing.Raster/README.md
[reference]: ../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/README.md
[regression]: ../numerics/src/Axiotypic.Statistics.Regression/README.md
[resampling]: ../numerics/Statistical-resampling.md
[shap]: ../learning/src/Axiotypic.MachineLearning.Explainability/README.md
[signal]: ../numerics/Signal-processing.md
[stats]: ../numerics/src/Axiotypic.Statistics/README.md
[one-proportion]: ../numerics/src/Axiotypic.Statistics/README.md#exact-test-of-one-proportion
[amounts]: ../numerics/src/Axiotypic.Statistics/README.md#uncertain-amounts
[sparse-solve]: ../numerics/Sparse-matrices.md#solve-a-least-squares-problem
[tables]: ../numerics/src/Axiotypic.Statistics/README.md#tables-of-counts
[tests]: ../numerics/src/Axiotypic.Statistics/README.md#hypothesis-tests
[tie-code]: ../numerics/src/Axiotypic.Statistics/PermutationTest.cs
[tie-tests]: ../numerics/test/Axiotypic.Statistics.Tests/StatisticalResamplingTests.cs
[values]: ../values/src/Axiotypic.Values/README.md
[versions]: ../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/pyproject.toml
