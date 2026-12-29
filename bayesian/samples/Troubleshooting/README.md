# Which transition produced this prediction?

Run either program from the repository root.

```shell
dotnet run --file bayesian/samples/Troubleshooting/Troubleshooting.cs -c Release --
dotnet fsi --exec bayesian/samples/Troubleshooting/Troubleshooting.fsx
```

Four invented sites report 5.5, 4.5, 5.25 and 4.75. At each site a measurement has a normal distribution
with standard deviation 2 and mean 5 plus a site effect. We want the posterior mean of **the first effect**.
Before fitting, allow a Monte Carlo standard error of 0.03 measurement units for this mean.

The effects are independent given their shared scale. Their mean is zero and their log scale has a normal
prior with mean −1 and standard deviation 1. A centered fit samples the effects directly. A noncentered fit
samples independent standard normals and multiplies them by the scale. The same name, `effect`, refers to the
same measurement units in both fits. Comparing the standard normals to the centered effects would change the question.

## Keep the attempts separate

1. Seed 70 deliberately starts at a log scale of −1,000. The scale rounds to zero. The start record shows the
   failure, and there is no retained draw to inspect.
2. Seed 71 runs a centered pilot. Inspect the findings and the first divergence in each chain. A narrow range
   of plausible effects at small scales can make it hard for one step size to work across the posterior.
3. Fix the scale at 0.5 to check one piece. Normal conditioning gives a mean of
   `0.5 × 0.25 / (4 + 0.25) = 0.02941` for the first effect in this simpler model.
4. For a separate Laplace approximation, integrate out the effects. With log scale x, each measurement now
   has variance v = 4 + exp(2x). Up to a constant the log posterior is
   `−(x + 1)² / 2 − 2 log(v) − 0.625 / (2v)`. Six Newton steps from −1 locate the mode near −1.10309.
   The local Gaussian uses that mode as its mean for x. It has no transitions and contributes no draws to the fits.
5. Seed 72 tries the noncentered form with the same pilot budget. Each pilot runs four chains with 150 warm-up
   steps and 400 retained draws per chain. All fits start the log scale at −2, −1.5, −0.5 and 0 across chains,
   with site coordinates zero. Both forms use the default sampler limits.
6. Seed 73 starts a fresh noncentered reporting fit with 500 warm-up steps and 1,500 retained draws per chain.
   No pilot draws are carried over. Keep every chain, including any with warnings.

## Read the output

The program counts divergences during warm-up and in the retained draws separately. The sampling check covers
retained transitions and the rank diagnostics of the fitted quantities and the first expected response.

Each row in the table shows the first divergent transition in a chain, or draw zero when none diverged.
`Chain` and `Draw` start at zero. `Termination` gives the reason the transition ended. Before rounding,
`Response` must equal five plus the first site effect in `Effect`.

On one run the centered pilot had two retained divergences. The first was at chain 0, draw 364. The effect
was −0.04699 and the expected response was 4.95301. The pilot met the precision tolerance despite failing
the sampling check. The reporting fit passed sampling and estimated the first effect at 0.03205 with
a mean error of 0.00679. These indices and values can vary with floating-point arithmetic.

The [sample test](../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/TroubleshootingTests.cs) checks that result
independently. At each log scale the first effect has conditional mean `0.5 × (v − 4) / v`. Average this
over the one-dimensional posterior above on a grid of spacing 0.01 out to nine prior standard deviations
on either side. The reference is about 0.02943. Allow five estimated Monte Carlo errors and rounding in
the printed mean and error. The separate [batch example](../Workflow/README.md) shows why good sampling
and a precise estimate can still leave a model that misses both predictive checks.
