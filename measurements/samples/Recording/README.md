# Record a duration and a survey answer

[Recording.cs](Recording.cs) and [Recording.fsx](Recording.fsx) record a duration, a survey answer and two missing
responses. The [guide](../../../site/guides/measurements/record-observations.qmd) includes both programs and explains
them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file measurements/samples/Recording/Recording.cs -c Release --
dotnet fsi measurements/samples/Recording/Recording.fsx
```

Both print the text in [Recording.txt](Recording.txt), which a test compares and the guide includes.
