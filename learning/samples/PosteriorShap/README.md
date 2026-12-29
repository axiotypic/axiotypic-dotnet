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

With seed 42, each of four chains takes 500 warmup steps and keeps 1,000 draws. One run gave a mean starting
probability of 46.87% and a mean prediction of 69.24%. Rounding can change the draws across processors.

| Input | Mean change (percentage points) | Central 95% credible interval | Share of positive draws |
| --- | ---: | ---: | ---: |
| Age | +18.25 | 3.28 to 31.03 | 99.2% |
| Group | +4.13 | -11.50 to 18.13 | 71.8% |

Each interval runs from the 2.5th to the 97.5th percentile of the draws. The group contribution can have
either sign. The mean contributions add to the difference between the mean prediction and the starting
probability, up to rounding. The interval endpoints need not come from the same draw, so do not add them.

The last table ranks the inputs by size of contribution on the probability scale. Print it with `Console.Write(result);`
in C# or `Console.Write(result)` in F#. For each draw it takes the mean absolute contribution across queries, here just
one. The posterior mean and central 95% interval describe that magnitude. Use the signed contributions above to see
which way an input moved the prediction.

## Compare two contributions in F#

How often does age make a larger **signed** contribution than group? Compare the two changes within each draw. For
example, if age adds three percentage points and group subtracts five, age has the larger signed contribution and group
has the larger magnitude. The two credible intervals alone cannot tell you how often one change exceeds the other.

From the repository root, start F# Interactive with the sample. The script builds and loads the libraries,
fits the model and leaves `result` available at the prompt.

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
