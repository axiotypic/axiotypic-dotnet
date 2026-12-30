# Explain a prediction with TreeSHAP

The [two-tree model](../BoostedTrees/README.md) predicts 1.25 at input 1 and 8.75 at input 4.
TreeSHAP measures how much each input contributes to the difference from a reference mean.

## Run the sample

Run [TreeShap.cs](TreeShap.cs) or [TreeShap.fsx](TreeShap.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/TreeShap/TreeShap.cs -c Release --
dotnet fsi learning/samples/TreeShap/TreeShap.fsx
```

## Check the contributions

The sample gives equal weight to the four training rows from the [C#](../TreeStudy.cs) and [F#](../TreeStudy.fs)
helpers. Their predictions are 1.25, 1.25, 8.75 and 8.75, so the reference mean is 5.

```text
The reference mean is 5.

Input  Contribution  Prediction
-----  ------------  ----------
    1         -3.75        1.25
    4         +3.75        8.75
```

The model uses only one input, so it gets the whole difference. Add its contribution to the mean to recover
each prediction. If you used only inputs 3 and 4 as the reference, the mean would be 8.75 and the contribution
at input 4 would be zero. The model would still predict 8.75.
