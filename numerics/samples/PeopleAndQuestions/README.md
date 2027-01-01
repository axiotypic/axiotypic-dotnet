# Fit few answers from each person

[PeopleAndQuestions.cs](PeopleAndQuestions.cs) and [PeopleAndQuestions.fsx](PeopleAndQuestions.fsx) compare the Laplace
approximation with quadrature, and two formulas for standard errors. The
[guide](../../../site/guides/regression/mixed-models-of-counts.qmd) includes both programs and explains them.

From the repository root, run either program with the .NET SDK in `global.json`. It builds the local libraries as needed.

```shell
dotnet run --file numerics/samples/PeopleAndQuestions/PeopleAndQuestions.cs -c Release --
dotnet fsi numerics/samples/PeopleAndQuestions/PeopleAndQuestions.fsx
```

Both print the text in [PeopleAndQuestions.txt](PeopleAndQuestions.txt), which a test compares and the guide includes.
