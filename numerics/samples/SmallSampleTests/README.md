# Test a lesson in six schools

[SmallSampleTests.cs](SmallSampleTests.cs) and [SmallSampleTests.fsx](SmallSampleTests.fsx) test the gain from a lesson
with two approximations and a bootstrap. The [guide](../../../site/guides/regression/test-a-mixed-model.qmd) includes
both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/SmallSampleTests/SmallSampleTests.cs -c Release --
dotnet fsi numerics/samples/SmallSampleTests/SmallSampleTests.fsx
```

Both print the text in [SmallSampleTests.txt](SmallSampleTests.txt), which a test compares and the guide includes.
