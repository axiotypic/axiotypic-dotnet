# Save a predictor and use it in another program

The [C# app](SavedAttendance.cs) and [F# script](SavedAttendance.fsx) use the same file format.
The program that saves the file fits ridge regression on all five [attendance records](../Attendance/README.md).
The program that loads it sees only the file and two new visits. It has no need for the training scores.

## Run the examples

From the repository root, run either file with the SDK in `global.json`. Without arguments each example
saves to memory, loads the predictor and prints the scores.

```shell
dotnet run --file learning/samples/SavedAttendance/SavedAttendance.cs -c Release --
dotnet fsi learning/samples/SavedAttendance/SavedAttendance.fsx
```

To fit in C# and predict in F#, use a new path for the file. The writer refuses to overwrite an existing file.

```shell
dotnet run --file learning/samples/SavedAttendance/SavedAttendance.cs -c Release -- save visits.frame
dotnet fsi learning/samples/SavedAttendance/SavedAttendance.fsx load visits.frame
```

To fit in F# and predict in C#, use a second path.

```shell
dotnet fsi learning/samples/SavedAttendance/SavedAttendance.fsx save another.frame
dotnet run --file learning/samples/SavedAttendance/SavedAttendance.cs -c Release -- load another.frame
```

## Check the predictions

The writer prints the predictions from the original fit. The reader prints the predictions from the file.
Both print enough digits to recover the exact values.

```text
Visit                     Predicted score
---------------------  ------------------
Site A, hours missing   6.181818181818182
Site B, two hours      7.5606060606060606
```

The rule trims A and fills missing hours with 1. Both the scaled hours and the site indicator are zero, so the
prediction equals the intercept. It differs from 6.25 because this fit includes the fifth visit. At B the model
adds the site effect and the effect of one hour above the mean.

The [file](../../../docs/saved-files.md#the-fields-of-a-frame-predictor) contains category keys and
quantities derived from the training data. Treat it as sensitive when those values could identify people.
