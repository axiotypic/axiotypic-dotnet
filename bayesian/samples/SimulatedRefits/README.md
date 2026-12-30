# Does the failure come back with simulated data?

A fit can fail its sampling check because the data do not suit the model, or for another reason. Data that the model
itself simulates suit it by design. So fit the same model to simulated data and see whether the failure comes back.

Run either program from the repository root.

```shell
dotnet run --file bayesian/samples/SimulatedRefits/SimulatedRefits.cs -c Release --
dotnet fsi --exec bayesian/samples/SimulatedRefits/SimulatedRefits.fsx
```

## The two failures

All the readings are invented.

- **One center.** The model says that ten readings lie around one center. Five of them lie near −10 and five near 10.
  Each chain settles at one group or the other, so the chains disagree.
- **Clinic effects.** The model says that eight clinics differ by an unknown spread. The readings come from 4.5 to 5.5,
  so they suit it. But the program samples each effect directly, the *centered* form. When the spread is near zero, the
  effects have almost no room to move, and the sampler struggles there.

## What the program does

1. It fits the readings with four chains and calls `CheckSampling`. If the check passes, it stops there.
2. It fits the same readings again with other random numbers.
3. It finds the chain with the highest mean log density, and takes three draws a third of that chain apart. A draw is
   one set of values for the parameters.
4. It simulates one dataset from each draw, and fits the same model to it with the same settings.

The table keeps the chain, the draw and both seeds, so that you can repeat any row. The first row is the original fit.

## Read the output

On one computer the program printed this. The columns `Data seed` and `Fit seed` are left out here.

```text
One center

Data             Chain  Draw  Largest R-hat  Divergences  Findings  Passed
---------------  -----  ----  -------------  -----------  --------  ------
Original                               1.53            0         3  False
Same data again                        1.53            0         3  False
Simulated 1          2   332           1.00            0         0  True
Simulated 2          2   665           1.00            0         0  True
Simulated 3          2   999           1.00            0         0  True

Clinic effects

Data             Chain  Draw  Largest R-hat  Divergences  Findings  Passed
---------------  -----  ----  -------------  -----------  --------  ------
Original                               1.01            0         8  False
Same data again                        1.04            0        15  False
Simulated 1          0   332           1.01            3         5  False
Simulated 2          0   665           1.01            3         3  False
Simulated 3          0   999           1.05            8         9  False
```

- **One center: the failure did not recur.** Check the fit against the data. Here a plot of the readings shows two
  groups. We know the cause only because we invented the readings. The table alone does not name it.
- **Clinic effects: the failure came back in all three.** The model has trouble even with data that suit it. Try the
  noncentered form, as in the [four-site example](../Troubleshooting/README.md).

We also ran both cases with 30 other seeds. All 30 fits of the clinic effects failed, and in 28 of them no simulated
refit passed. In the other two, one of the three passed. For one center 28 of the 30 fits failed, and every simulated
refit then passed.

**A pass on the original readings can be wrong.** In 2 of the 30 fits of one center, and in 2 of the 28 second fits, all
four chains settled at the same center. The check passed and the fit missed half of the readings.

Never report the fits to simulated data as answers about your readings. The [guide][guide] says what the result can and
cannot tell you, and how often it was wrong on published models.

[guide]: ../../Sampling.md#refit-a-failed-model-to-simulated-data
