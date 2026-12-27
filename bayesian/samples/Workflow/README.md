# See why the preferred model changes with the labels

Twenty batches of ten trials come from process A or process B. How many more successes should we expect in a batch from
B? The program fits three models to the same made-up counts, first with the original labels and then with balanced ones.
Only the labels change.

| Model | Assumption |
| --- | --- |
| `common` | Every batch has the same success rate |
| `varying` | Each batch has its own rate, whatever its process. `size` says how close the rates are to their mean. A larger size brings them closer. |
| `separate` | Each process has one rate |

## Read the output

1. **Two checks on whole datasets.** The program simulates 8,000 sets of 20 batches from each model, before and after
   the fit. `spread` is the share that vary at least as much as the data. `gap >=` is the share with at least the
   observed gap between the mean counts of A and B, ignoring its sign. With the original labels, fitted `varying` and
   `separate` both reproduce the spread in about 41% of simulations. Only `separate` often reproduces the gap of 4.4
   successes. With the balanced labels it almost never reproduces the spread.
2. **Expected difference.** This is the mean for B minus the mean for A, with its sign. It excludes the chance variation
   in new counts, which the simulated gap includes. The labels are not part of `common` or `varying`, so their answer
   is `0 by construction`. That zero is an assumption. The data did not lead to it.
3. **Predictive score.** ELPD estimates how well a model predicts a batch that it has not seen, added up over the 20
   batches. Higher is better. The change from `varying` to `separate` is about +11 with the original labels and −11
   with the balanced ones. The paired standard error estimates how far that total could move with other batches.

**Why the sign changes.** The original labels put low counts in A and high counts in B, so knowing the process helps to
predict a batch. The balanced labels put a batch with one success beside a batch with nine. Each process then averages
five, and `separate` predicts extreme counts badly. The table of batches shows this. `varying` never sees the labels, so
its exact score is the same both times. The small differences between its two printed scores come from random sampling.

With balanced labels the observed gap is zero. Every simulated gap is at least zero, so `gap >=` is 1 for every model
and says nothing. Read `gap <=` instead.

Attempt 3 is a quick trial that is meant to fail. Its sampler takes one step per path and keeps 200 draws, so its checks
fail. The program still lists it, with the reason that it has no estimate, and leaves it out of the ranking. It is also
left out of the models eligible for averaging, although the plan allowed it. Attempt 1 is not eligible because the plan
says so.

The two sets of labels are two experiments. Compare scores only within one of them. The shares describe what each model
can generate from data that it has already seen, so they have no pass mark.

## Run the sample

From the repository root, run [Workflow.cs](Workflow.cs) or [Workflow.fsx](Workflow.fsx) with the .NET SDK.
Both commands build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/Workflow/Workflow.cs -c Release --
dotnet fsi bayesian/samples/Workflow/Workflow.fsx
```

On macOS and Linux, you can also run `./bayesian/samples/Workflow/Workflow.cs` or
`./bayesian/samples/Workflow/Workflow.fsx` directly.
