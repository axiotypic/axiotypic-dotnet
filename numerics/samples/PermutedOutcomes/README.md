# Test a randomized treatment by shuffling

[PermutedOutcomes.cs](PermutedOutcomes.cs) and [PermutedOutcomes.fsx](PermutedOutcomes.fsx) test a treatment of six
people by shuffling their outcomes, first freely and then within pairs. The
[guide](../../../site/guides/regression/permutation-tests.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/PermutedOutcomes/PermutedOutcomes.cs -c Release --
dotnet fsi numerics/samples/PermutedOutcomes/PermutedOutcomes.fsx
```

Both print the text in [PermutedOutcomes.txt](PermutedOutcomes.txt), which a test compares and the guide includes.
