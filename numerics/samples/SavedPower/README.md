# Save simulated studies and ask about them later

[SavedPower.cs](SavedPower.cs) and [SavedPower.fsx](SavedPower.fsx) simulate a study of a new lesson 4,000 times. They
save three numbers from each analysis, load the file and count the studies that reach two goals. The
[guide](../../src/Axiotypic.Statistics/README.md#save-the-studies) explains the calls.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as
needed.

```shell
dotnet run --file numerics/samples/SavedPower/SavedPower.cs -c Release -- lesson.studies
dotnet fsi numerics/samples/SavedPower/SavedPower.fsx lesson.studies
```

The first command writes `lesson.studies`. The second finds the file, so it simulates nothing and prints the same text.
The order of the two does not matter. Without a name, each program uses a temporary file and deletes it.

## Read the output

Both print the text in [SavedPower.txt](SavedPower.txt), which a test compares.

- **Studies without a result.** One pupil in ten leaves the new lesson. If fewer than 33 stay, the analysis throws an
  exception. This happens in some of the studies with 40 pupils in each group. Nobody knows what those studies would
  have found, so each rate is a range, such as `38.6-42.1%`. It is still a range after the file is loaded.
- **Two seeds.** The program runs 1,000 studies of each size with seed 11 and then 1,000 more with seed 12. With the
  same seed, the second run would repeat the first, and `Save` would refuse the two together.
- **A new question.** The program saves the ends of each confidence interval. A reader can therefore ask how often the
  interval is no wider than 11 points, although the settings name only the rule for a claim.
