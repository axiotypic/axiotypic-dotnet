# How uncertain are the contributions of age and group?

For a 12-year-old in group B, [FormulaShap](../FormulaShap/README.md) gives one estimate for each input.
This sample uses the same data and formula. It draws plausible values for the six coefficients and explains
the prediction at each draw. Each coefficient has an independent normal prior with mean 0 and standard deviation 2.

## Run the sample

Run [PosteriorShap.cs](PosteriorShap.cs) or [PosteriorShap.fsx](PosteriorShap.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/PosteriorShap/PosteriorShap.cs -c Release --
dotnet fsi learning/samples/PosteriorShap/PosteriorShap.fsx
```

## Read the estimates

With seed 42, each of four chains takes 500 warmup steps and keeps 1,000 draws. One run printed this text. Rounding can
change the draws across processors.

```text
There were 0 divergences and 0 hits on the depth limit.

Every sampling check ran and found no problem. This does not prove that the sampler reached every region.

The reference mean is 46.87%.
The prediction is 69.24%.

Input   Mean   Lower  Upper  Positive (%)    MCSE  Rank R-hat  Bulk ESS  Tail ESS
-----  -----  ------  -----  ------------  ------  ----------  --------  --------
age    18.25    3.28  31.03          99.2  0.0912     0.99999    5903.5    3528.4
group   4.13  -11.50  18.13          71.8  0.1277     1.00045    3461.4    3286.9

Mean, Lower, Upper and MCSE are in percentage points.
Lower and Upper are the limits of the central 95% credible interval. Positive is the share of draws above zero.
MCSE is the Monte Carlo standard error of the mean. ESS is the effective sample size.

Mean absolute SHAP across queries

Input  Posterior mean       Lower     Upper
-----  --------------  ----------  --------
age          0.182864   0.0348584  0.310256
group       0.0697819  0.00295774  0.183196

Exact SHAP on the Probability scale for 1 query row and 9 reference rows.
The posterior mean of the base value is 0.468677.
The mean and central 95% credible interval use the posterior weights of the draws.
Each limit is the first draw where the cumulative weight reaches the percentile (InvertedCdf).
Some numbers are rounded to 6 significant digits or to a whole number.
```

Each interval runs from the 2.5th to the 97.5th percentile of the draws. The group contribution can have
either sign. The mean contributions add to the difference between the mean prediction and the starting
probability, up to rounding. The interval endpoints need not come from the same draw, so do not add them.

The last table ranks the inputs by size of contribution on the probability scale. The programs print it with one call,
`page.Write(result)`. For each draw it takes the mean absolute contribution across queries, here just one. The posterior
mean and central 95% interval describe that magnitude. Use the signed contributions in the first table to see which way
an input moved the prediction.

## Compare two contributions in F#

How often does age make a larger **signed** contribution than group? Compare the two changes within each draw. For
example, if age adds three percentage points and group subtracts five, age has the larger signed contribution and group
has the larger magnitude. The two credible intervals alone cannot tell you how often one change exceeds the other.

From the repository root, start F# Interactive with the sample. The script builds and loads the libraries,
fits the model and leaves the bound formula `spec`, its coefficient draws `posterior` and the explanation
`result` available at the prompt. The script also opens the namespaces used below.

```shell
dotnet fsi --use:learning/samples/PosteriorShap/PosteriorShap.fsx
```

Paste the following code and enter `;;` on a new line.

```fsharp
let share =
    let names = result.InputNames.ToArray()
    let age = names |> Array.findIndex ((=) "age")
    let group = names |> Array.findIndex ((=) "group")

    // One query per draw. Each block contains the contributions of all its inputs.
    let values = Array.zeroCreate<float> (result.Chains * result.Draws * names.Length)
    result.Values.FlattenTo(Span values)
    values
    |> Array.chunkBySize names.Length
    |> Array.averageBy (fun draw -> if draw[age] > draw[group] then 1. else 0.)

printfn "Age contribution larger in %.1f%% of draws" (100. * share)
```

In one run, age contributed more in 3,809 of 4,000 draws, or about 95.2%. This compares two contributions
to the prediction for this query. It does not measure the probability of success.

`FlattenTo` copies the contributions in chain, draw, query and input order. This example has one query,
so each block contains the contributions for a single draw. The comparison scores one when age contributes
more and zero otherwise. Averaging those scores estimates the probability because all draws here have equal
weight. For reweighted draws, sum the weights of the draws that meet the condition instead.

## Compare two ages in F#

How much higher is the predicted probability at age 12 than at age 8 within group B? This question fixes
the group at B for both predictions. The age contribution above averages over the orders in which age and
group enter the explanation, so it answers a different question.

In the same F# Interactive session, take the three rows for B as queries. They contain ages 8, 10 and 12 in
that order. Subtract the predictions **within each draw** to preserve how the fitted intercept and slope vary
together. Paste the block and enter `;;` on a new line.

```fsharp
let inB = AgeAndGroup.reference.SliceRows(3, 3)
let byAge =
    PosteriorShap.Exact(spec, posterior, "beta", AgeAndGroup.reference, inB, PredictionScale.Probability)

let differences =
    [| for chain in 0 .. byAge.Chains - 1 do
           for draw in 0 .. byAge.Draws - 1 do
               let prediction row =
                   let index = ReadOnlySpan [| nativeint chain; nativeint draw; row |]
                   byAge.Predictions[index]
               yield prediction 2n - prediction 0n |]

let positive = differences |> Array.averageBy (fun change -> if change > 0. then 1. else 0.)
printfn "Mean change %.2f percentage points" (100. * Array.average differences)
printfn "Higher at age 12 in %.1f%% of draws" (100. * positive)
```

The indices `0n` and `2n` select the first and third queries. For example, probabilities of 0.30 and 0.70
in one draw give a change of 0.40, or 40 percentage points. This fit gives each draw equal weight.

In one run, age 12 had the higher probability in 97.0% of draws. The mean difference was 39.74 percentage
points. The mean SHAP contribution for age was 18.25 points because it compares age 12 with a mix of ages,
including 12 itself, and averages over both orders of replacing age and group.

## Check the draws

Look for zero divergences, zero hits on the depth limit and a pass from the sampling checks on the whole fit.
The program also checks each contribution separately. Keep the draws in order within each chain. Sorting
them would hide how strongly each draw depends on the preceding draws.

- Rank R-hat compares variation within and between chains. Look for a value near 1 and at most 1.01.
- Effective sample size (ESS) accounts for dependence between draws. Look for at least 400 effective draws
  in the center of the distribution (bulk) and 400 in the tails.
- The Monte Carlo standard error estimates how much the mean would vary across repeated sampling runs.
  It is the standard deviation of the contribution draws divided by the square root of the effective sample size
  for the mean. More effective draws reduce this error. The credible interval describes uncertainty about the
  contribution under the fitted model and can stay wide even with many draws.

For example, in the run above the mean age contribution was 18.25 percentage points. Its Monte Carlo standard
error was about 0.09 percentage points, while the central 95% credible interval ran from 3.28 to 31.03 points.
The simulation estimated the mean precisely even though many different age contributions fit the data.

## Check the means without sampling

Write each group's log odds as `intercept + slope × (age - 10)`. For group A, the intercept and slope have
independent normal priors with mean 0 and standard deviation 2. For B and C, the priors center on the corresponding
values in A, with the same standard deviation.

1. Give each intercept and slope a grid from -10 to 10 in steps of 1/8. For each group, multiply the three
   binomial probabilities of the observed counts at each pair of grid points.
2. For each pair in A, weight the B and C grids by their conditional prior densities. Sum each group's weights
   times its likelihood. Multiply the two sums by the prior density and likelihood for A.
3. Sum over A to get the total weight. Repeat with each of the nine predicted probabilities in turn as a
   factor in its group's sum. Divide each result by the total weight.
4. Use those nine means in the [two possible input orders](../FormulaShap/README.md#check-the-contributions).

The reference mean is 46.89385% and the prediction is 69.27158%. Age adds 18.25109 percentage points and group
adds 4.12664. A grid from -12 to 12 in steps of 1/16 gave the same displayed values. The tests allow four
Monte Carlo standard errors plus rounding for each mean contribution.
