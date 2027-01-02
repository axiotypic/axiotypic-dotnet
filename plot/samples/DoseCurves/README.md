# Compare two dose curves

At each of five doses, 20 subjects were tested. The numbers that responded are 1, 4, 9, 15 and 19. The sample fits
two curves to the logarithm of the dose. The logit curve uses the logistic distribution and the probit curve uses the
normal distribution.

Both curves use the same domain and the same number of samples, so you can compare them at each position. The grid has
121 positions from 0.5 to 8, one every 1/16. It includes all five tested doses.

| Dose | Observed share | Logit | Probit |
| ---: | ---: | ---: | ---: |
| 0.5 | 0.05 | 0.0526 | 0.0465 |
| 1 | 0.20 | 0.1797 | 0.1897 |
| 2 | 0.45 | 0.4636 | 0.4687 |
| 4 | 0.75 | 0.7733 | 0.7648 |
| 8 | 0.95 | 0.9308 | 0.9360 |

The two curves differ by about 0.01 or less at these doses, so these data say little about which one is right. Outside
the tested doses the choice matters more. At a dose of 0.25 the logit curve would give 0.014, about twice the 0.007 of
the probit curve, and no data can confirm either. The grid therefore stops at the lowest and the highest tested dose.

The logarithm needs a dose above zero. A grid that contains zero fails, because the link refuses an infinite value. A
negative dose gives no number, so the curve has a gap there and the summary counts it as nonfinite. To find the dose
for a given response, see the [median dose sample](../../../numerics/samples/MedianDose/), which uses the same data.

## Run the sample

Run [DoseCurves.cs](DoseCurves.cs) or [DoseCurves.fsx](DoseCurves.fsx) from the repository root.
Each command uses the SDK in `global.json` and builds what it needs on the first run.

```shell
dotnet run --file plot/samples/DoseCurves/DoseCurves.cs -c Release --
dotnet fsi plot/samples/DoseCurves/DoseCurves.fsx
```

Both commands write `artifacts/plots/DoseCurves.svg` and print its description and path. Open the file in a browser. To
choose another directory, pass its path after `--` in C# or after the script name in F#.
