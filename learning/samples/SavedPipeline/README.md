# Save a ridge pipeline and use it in another program

The [ridge pipeline](../RidgeRegression/README.md) learns an input scale and fits a line to the scaled values.
Saving both steps lets another program predict from an input in its original units.

## Run the sample

Run [SavedPipeline.cs](SavedPipeline.cs) or [SavedPipeline.fsx](SavedPipeline.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/SavedPipeline/SavedPipeline.cs -c Release --
dotnet fsi learning/samples/SavedPipeline/SavedPipeline.fsx
```

Without arguments, each program saves the pipeline to memory, loads it and predicts at input 2.

## Exchange a file

To fit in C# and predict in F#, choose a new path. The writer refuses to overwrite an existing file.

```shell
dotnet run --file learning/samples/SavedPipeline/SavedPipeline.cs -c Release -- save ridge.pipeline
dotnet fsi learning/samples/SavedPipeline/SavedPipeline.fsx load ridge.pipeline
```

To fit in F# and predict in C#, use a second path.

```shell
dotnet fsi learning/samples/SavedPipeline/SavedPipeline.fsx save another.pipeline
dotnet run --file learning/samples/SavedPipeline/SavedPipeline.cs -c Release -- load another.pipeline
```

## Check the result

The writer prints the scale and prediction from the original fit. The reader loads the pipeline from the file
without fitting it again. Both print enough digits to recover the exact values.

```text
The input scale is 0.816496580927726.
The ridge prediction at input 2 is 4.5.
```

The [file](../../../docs/saved-files.md#the-fields-of-a-pipeline) contains quantities derived from the training
data. With very few observations, these can reveal individual values.
