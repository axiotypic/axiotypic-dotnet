# Does a fit find the true growth settings if the formula is wrong?

Run either program from the repository root with the SDK in `global.json`. Each takes about 50 seconds on four cores.

```shell
dotnet run --file bayesian/samples/GrowthDiscrepancy/GrowthDiscrepancy.cs -c Release --
dotnet fsi --exec bayesian/samples/GrowthDiscrepancy/GrowthDiscrepancy.fsx
```

Plants grow to a final height along an S-shaped curve. In this example a dry spell sets them back by ten centimeters,
and the growth formula does not know. The [C# app](GrowthDiscrepancy.cs) and the [F# script](GrowthDiscrepancy.fsx)
fit the same readings with the formula alone, and with a smooth gap added to it. All the data are invented, so the
truth is known.

**The gap does not find the true final height.** It makes the interval wider, which is more honest. It describes the
heights between the readings better. After the last reading it says little.

The [GrowthCurve sample](../GrowthCurve/README.md) also fits a smooth curve. It predicts test scores, and the settings
of its curve have no meaning of their own. Here the question is whether the settings of a formula can be trusted.

## The truth

```text
height(day) = final / (1 + exp((midpoint − day) / scale)) + gap(day)
gap(day)    = −10 / (1 + exp((20 − day) / 3))
```

The final height is 100 cm, the midpoint is day 30 and the time scale is 8 days. The gap is a fixed function. It is
close to 0 before day 10 and close to −10 after day 30. Two plants are measured on every fourth day from 0 to 60. Each
reading has noise with a standard deviation of 2 cm.

The final height is what the plants would reach without the dry spell. With it, they stop at 90 cm.

## The model

```csharp
model.ObserveGaussianProcess("height", days, heights, length, gap * gap, noise * noise, Formula(days));
```

This follows [Kennedy and O'Hagan (2001)](https://doi.org/10.1111/1467-9868.00294), who add a Gaussian process to a
model that is known to be imperfect. A Gaussian process is a prior on a whole curve. `gap` is its typical size on any
day and `length` says how many days it takes to change much. The average over all curves is zero on every day, but a
single curve can be far from zero. Far from the readings, the average predicted gap goes back to zero and its
uncertainty grows back to that of the prior. The true gap does not come from this prior. It is a fixed function that
falls once and stays there.

| Quantity | Prior | Reason |
| --- | --- | --- |
| Final height | Normal, mean 110, SD 30 | A rough expectation from other plants, 10 cm too high here |
| Midpoint | Normal, mean 35, SD 10 | The same, 5 days too late here |
| Time scale | Log-normal, median 10, log SD 0.5 | Positive, 95% between 3.8 and 27 days |
| Noise | Half-normal, scale 5 | Positive, nearly always below 15 cm |
| Length of the gap | Log-normal, median 15, log SD 0.5 | 95% between 5.6 and 40 days |
| Size of the gap, larger | Log-normal, median 5, log SD 0.5 | 95% between 1.9 and 13 cm |
| Size of the gap, smaller | Log-normal, median 1.5, log SD 0.5 | 95% between 0.6 and 4 cm |

A gap that changes within four days would fall between two readings. One that takes longer than the season looks like
the formula itself. The larger size says that the formula may be wrong by about a twentieth of the height. The smaller
size says that it is nearly right. The two fits differ in nothing else, so any difference between them comes from that
prior.

## Are the settings right?

One dataset can mislead, so the program also fits 20 more. The table counts the 90% intervals that contain the truth.

The tables on this page come from one run on Linux x64. Other computers round differently, and a small change at the
end of an interval can change a count. On macOS arm64, 13 of 20 intervals contained the final height with the larger
gap, not 12.

| Quantity | No gap | Larger gap | Smaller gap |
| --- | ---: | ---: | ---: |
| Final height, 100 cm | 0 of 20 | 12 of 20 | 0 of 20 |
| Average estimate | 91.4 | 91.4 | 91.1 |
| Average SD | 1.4 | 5.6 | 2.6 |
| Midpoint, day 30 | 0 of 20 | 10 of 20 | 0 of 20 |
| Time scale, 8 days | 15 of 20 | 20 of 20 | 20 of 20 |

All three fits put the final height near 91 cm. The readings only show the sum of the formula and the gap. A plant
that would reach 100 cm and lost 10 looks like one that would reach 90. The prior says that a gap near zero is more
likely than a large one, so the fit lowers the final height instead.

- **No gap.** The estimate is wrong and the fit is sure of it. Every sampling check passes, because those checks
  compare the draws with the model and not with the plants.
- **Larger gap.** The estimate is no closer. The interval is four times as wide, and still misses the truth in 8 of 20
  datasets.
- **Smaller gap.** This interval never contains the truth. The conclusion depends on the prior for the size of the gap.

[Brynjarsdóttir and O'Hagan (2014)](https://doi.org/10.1088/0266-5611/30/11/114007) found the same in another example.
A gap corrects predictions within the range of the data, but only realistic knowledge about the gap uncovers the
settings. Here that knowledge would be the date of the dry spell, or plants that were watered.

## Are the heights right?

The program predicts the average height, without reading noise. The first table is for days between the readings.

| Day | No gap | Larger gap | Smaller gap |
| --- | ---: | ---: | ---: |
| 10 | 5 of 20 | 18 of 20 | 18 of 20 |
| 22 | 9 of 20 | 17 of 20 | 16 of 20 |
| 34 | 16 of 20 | 16 of 20 | 16 of 20 |
| 46 | 14 of 20 | 18 of 20 | 16 of 20 |
| 58 | 18 of 20 | 19 of 20 | 19 of 20 |

The gap helps most near the dry spell, on days 10 and 22. There are readings nearby, so the sum of the formula and the
gap is well known even though its parts are not.

The next table is for days after the last reading, with the average SD in centimeters.

| Day | No gap | Larger gap | Smaller gap |
| --- | ---: | ---: | ---: |
| 65 | 18 of 20, SD 1.1 | 20 of 20, SD 2.0 | 20 of 20, SD 1.5 |
| 75 | 17 of 20, SD 1.3 | 20 of 20, SD 4.3 | 20 of 20, SD 2.3 |
| 90 | 17 of 20, SD 1.3 | 20 of 20, SD 6.2 | 20 of 20, SD 2.9 |

The formula alone does well here, but for a lucky reason. The plants have stopped growing at about 90 cm, and its
wrong final height is also about 90. With a gap the predictions grow uncertain, because readings from before day 60
say little about a gap on day 90. None of the three could foresee a second dry spell.

These counts are from 20 datasets. If an interval contained the truth 90% of the time, 15 to 20 would be usual.

## Limits and seeds

The tests compare every mean, SD and count with a separate sum over a grid. The limits for the means, the SDs and the
number of warnings were set before the first fit to these data. The rule for the counts was made stricter twice after
that fit, because it could not reject a count that was too high. The [test notes][notes] give every limit and list all
the changes.

Dataset i uses seed 2826000 + 10i for its readings and the next three for the fits. The two after those draw the gap
on new days. No fit was repeated with another seed. `stopped` counts fits without draws, and `failed a sampling check`
counts fits with a warning. In these runs both are zero.

[notes]: ../../test/Axiotypic.Statistics.Bayesian.Samples.Tests/ReferenceValues/README.md#growthdiscrepancy
