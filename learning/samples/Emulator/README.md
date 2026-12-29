# Which gaps can an emulator fill?

A growth simulator has six settings, and we can afford nine runs of it. Each run gives the size of a plant on five days.
An emulator is a statistical model that stands in for the simulator between and beyond those runs. Can we trust it on a
day that no run reported? Can we trust it at settings that no run used?

## Run the sample

Run [Emulator.cs](Emulator.cs) or [Emulator.fsx](Emulator.fsx) from the repository root with the SDK in `global.json`.
Both commands build the local libraries as needed. The program then takes about ten seconds.

```shell
dotnet run --file learning/samples/Emulator/Emulator.cs -c Release --
dotnet fsi learning/samples/Emulator/Emulator.fsx
```

Both print the same text.

```text
The design has 45 rows from 9 settings at 5 times.

Test                          RMSE  Interval width  Missed  Predictions
--------------------------  ------  --------------  ------  -----------
Held-out settings           0.1136          0.6977       0           45
Held-out times, 4 to 8      0.0073          0.0529       0           27
Held-out times, 2 and 10    0.0470          0.1142       2           18
Mean of the other settings  0.4569                                   45

Rejected: Group 1 is on both sides of the split.
Rejected: The scales use rows other than the training rows.

Method                    Interval width  Missed  Plants
------------------------  --------------  ------  ------
Simulator                          0.033       1     200
Emulator, mean only                0.033      72     200
Emulator, separate times           0.062      24     200
Emulator, joint times              0.090      11     200
```

The first table reports root mean squared error (RMSE) and mean width of the 95% prediction intervals, both in log size.
An error of 0.1 is about 10% of the size. The mean of the other settings gives no interval, so two cells are empty.

## Choose the runs

The simulator is a formula in the [C#](GrowthStudy.cs) and [F#](GrowthStudy.fs) helpers. We made it up for this sample.
Its inputs are the six settings and the day.

| Input | Range | Effect |
| --- | --- | --- |
| Start | 0.5 to 1.5 g | The size when growth begins |
| Rate | 0.2 to 0.5 per day | How fast a small plant grows |
| Capacity | 8 to 12 g | The size the plant approaches in the absence of loss |
| Lag | 0 to 2 days | The time before growth begins |
| Temperature | 15 to 25 °C | Growth is fastest at 20 °C |
| Loss | 0 to 0.03 per day | A steady loss of size |
| Day | 2, 4, 6, 8 and 10 | |

The nine settings form a Latin hypercube. It cuts the range of each setting into nine equal parts, called strata, and
puts one run in each. So each setting takes nine well-spread values, although there are only nine runs. The program
checks every stratum of every setting. The seed is fixed, so each run of the program gets the same design.

## Hold out settings and times separately

The program predicts all 45 sizes twice.

- **Held-out settings.** It leaves out all five days of one setting and learns from the other eight. This is what a new
  setting asks of the emulator.
- **Held-out times.** It leaves out one day for all nine settings. This is what a new day asks. Days 4 to 8 lie between
  days that the emulator has seen. Days 2 and 10 lie outside the rest.

The two answers differ by a factor of 16. Between known days, the error is 0.7%. At a new setting, it is about 11%. That
is still a quarter of the error of the simplest guess, the mean of the other settings on that day. At the first and last
day, two of 18 intervals miss, although 95% intervals should miss about one.

An emulator that passed only the test on held-out times would have passed an easy test. It says nothing about new
settings. No interval missed at a new setting, but the intervals are wide. The 45 predictions there come from nine
curves, so they are nearer to nine checks than to 45.

## Keep the held-out rows out of training

Everything the emulator learns must come from the training rows. That includes the mean and the standard deviation that
put each input on a common scale, and the choice of kernel. `CheckHoldout` rejects two mistakes, and the program shows
both.

- A split by row puts some days of a setting in training and others in the test. The emulator then only fills in a
  curve that it has already seen.
- Scales from all 45 rows already hold the values of the held-out setting.

`RowSplit` itself rejects a row that is on both sides.

## Use the emulator to learn a growth rate

We measure 40 plants on the five days in each of five new fields. Independent measurement errors have a standard
deviation of 0.05 in log size, about 5% of the size. We know everything about each plant except its growth rate.
For each of 31 equally likely rates, how well does the curve fit the measurements? We compare the resulting interval
with the true rate.

| How the curve is used | Mean width | Missed | Missed in each field |
| --- | ---: | ---: | --- |
| The simulator itself | 0.033 | 1 of 200 | 0, 0, 0, 0, 1 |
| The emulator's mean, as if it were exact | 0.033 | 72 of 200 | 26, 19, 2, 5, 20 |
| The mean and a separate uncertainty for each day | 0.062 | 24 of 200 | 10, 1, 0, 0, 13 |
| The mean and the joint uncertainty of all days | 0.090 | 11 of 200 | 5, 0, 0, 0, 6 |

- **The mean alone is too sure.** Its intervals are as narrow as those of the simulator, but a third of them miss.
- **Separate days are still too sure.** If the emulator is too high on day 4, it is probably too high on day 6. Five
  separate uncertainties treat those errors as unrelated, so they appear to cancel. The joint covariance keeps them
  together. Its intervals are wider, and fewer miss.
- **Eleven is not a pass mark.** The rates are 0.01 apart, so these intervals hold about 98% of the probability and not
  95%. We would expect about five misses. All 11 come from two fields. Plants in one field share the emulator's error at
  that field, so 200 plants in five fields are weak evidence about new fields.

## What the emulator assumes

- **The day is an input.** One model covers all five outputs. It can predict a day that no run reported, and it knows
  how the errors on different days are related. Five separate models, one for each day, would do neither.
- **One pattern in time.** The kernel is a product of one kernel for the settings and one for the day. So departures
  from the trend are related over time in the same way at every setting. The simulator does not promise that.
- **The kernel is chosen, not averaged.** The program picks the most likely of 27 kernels in each training set. The
  intervals leave out the doubt about that choice. To include it, see the [unknown variance and length
  scale](../../src/Axiotypic.MachineLearning.GaussianProcesses/README.md#average-over-an-unknown-variance-and-length-scale).
- **The range of the runs.** Nothing here tests settings outside the table.
