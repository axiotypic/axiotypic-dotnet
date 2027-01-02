# Score visits in batches

The [C# program](ScoreBatches.cs) and [F# script](ScoreBatches.fsx) read three new visits from CSV and predict a score
for each visit. They use the same [C#](../AttendanceStudy.cs) and [F#](../AttendanceStudy.fs) helpers as
[SavedAttendance](../SavedAttendance/README.md) to fit ridge regression once, before reading any batches.

From the repository root, run either file with the SDK in `global.json`.

```shell
dotnet run --file learning/samples/ScoreBatches/ScoreBatches.cs -c Release --
dotnet fsi learning/samples/ScoreBatches/ScoreBatches.fsx
```

The default batch size is two. Each batch has a table of its own, so the program prints two.

```text
Case     Predicted score
----  ------------------
006    6.181818181818182
007   7.5606060606060606

Case    Predicted score
----  -----------------
008   6.181818181818182
```

Add `3` after `--` in the C# command or after the script name in the F# command to read all three visits together.
The program then prints the same scores in one table.

## Why cases 006 and 008 agree

Training visits recorded 0, 2, 0 and 2 hours. A fifth visit had no recorded hours. The fitted model fills
missing hours with the mean of the four observations, one hour. It also trims the site name. Cases 006 and
008 both have site A and no recorded hours. With two rows per batch, the second batch contains only case 008.
It has no hours from which to compute a mean. It uses the one learned during training.

## Read a larger file

The examples use a short in-memory stream so you can run them without a data file. Replace it with
`File.OpenRead(path)` to read a file. The caller disposes the stream. `CsvFrames.ReadBatchesAsync` reads the header once
and returns each batch in file order. Write the scores before requesting the next batch to keep memory use
proportional to the batch size. If a later record fails, scores you already wrote remain.

See [CSV import](../../../numerics/src/Axiotypic.DataFrames.Csv/README.md#read-in-batches) for limits
and [other inputs](../../../numerics/src/Axiotypic.DataFrames.Import/README.md#read-in-batches) for query results and records.
