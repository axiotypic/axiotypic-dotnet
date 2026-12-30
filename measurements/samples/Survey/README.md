# Define a survey question and a practice time

[Survey.cs](Survey.cs) and [Survey.fsx](Survey.fsx) check a valid survey code, reject an unknown code and convert a
practice time to minutes before checking its bounds. The [guide](../../../site/guides/measurements/define-variables.qmd)
includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file measurements/samples/Survey/Survey.cs -c Release --
dotnet fsi measurements/samples/Survey/Survey.fsx
```

Both print the text in [Survey.txt](Survey.txt), which a test compares and the guide includes.
