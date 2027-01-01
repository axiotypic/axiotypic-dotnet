# Name the code of a method

[MethodCode.cs](MethodCode.cs) and [MethodCode.fsx](MethodCode.fsx) record a method that no library has. The plan says
where its code is, which version it is and what to start. The first version has a mistake in its interval, so the
program corrects it in another analysis of the same rows. The [guide](../../../site/guides/modeling/record-a-run.qmd)
includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/MethodCode/MethodCode.cs -c Release --
dotnet fsi numerics/samples/MethodCode/MethodCode.fsx
```

Both print the text in [MethodCode.txt](MethodCode.txt), which a test compares and the guide includes.
