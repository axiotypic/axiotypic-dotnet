# Check a regression on pupils that it has not seen

Run the [C# program](KeptInputs.cs) or the [F# script](KeptInputs.fsx) from the repository root.

```sh
dotnet run --file bayesian/samples/KeptInputs/KeptInputs.cs -c Release --
dotnet fsi --warnaserror+ --exec bayesian/samples/KeptInputs/KeptInputs.fsx
```

Nine pupils in three classes took a test before and after a course. The response is each pupil's gain. We made up the
numbers for this example. The model is a line, `gain = a + b × input`, with normal noise of standard deviation 1. Both
`a` and `b` have a normal prior with mean 0 and standard deviation 2.

Each fit leaves out one pupil and predicts the gain of that pupil. The score is the log of the predictive density at the
real gain. The programs add the nine scores. A higher total means better predictions.

## Three ways to make the input

1. **Hours.** The input is the time that each pupil studied. Nobody used the gains to record it, so
   `HeldOutInputHandling.KeepAsFitted` gives a fair score without a function that builds the model again.
2. **Class average, kept.** The input is the average gain of the pupil's class. Each average includes the gain of the
   pupil that the fit leaves out, so part of the answer is in the input. The library cannot see this.
3. **Class average, calculated again.** A builder calculates each average from the training pupils only. This is the fair
   score of the second model.

## Check the result by hand

Given the other eight pupils, `a` and `b` have a joint normal posterior. The predictive distribution of the ninth gain is
therefore normal, and its log density has a formula. The test calculates it from the data.

| Input | Exact total | Sampled total |
| --- | ---: | ---: |
| Hours | −12.7100 | −12.6969 |
| Class average, kept | −13.4826 | −13.4669 |
| Class average, calculated again | −15.3225 | −15.2693 |

A model with only the intercept scores −14.2120. The leaking score says that the class averages improve the predictions.
The fair score says that they make them worse.

The programs use seeds 72300 through 72308, one per pupil. Each fit keeps 2,000 draws from each of four chains. When we
repeated the last two rows with 24 other sets of seeds, the totals had a standard deviation of about 0.02. The test allows
a difference of 0.1 from the exact total.
