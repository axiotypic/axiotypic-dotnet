# Compare success rates across ages and groups

Each of three groups makes ten attempts at each of three ages. The model lets the effect of age on the log odds
of success vary by group. The simpler model gives all groups the same slope. The likelihood ratio test compares
the two fits.

The builder, series formula and named formula give the same fit. At age 12, group B has a fitted probability of
0.7. The last section compares its log odds with those of group A at the same age.

The [guide](../../../site/guides/regression/fit-logistic-regression.qmd) includes both programs and the text that they print.
That text is in [LogisticRegression.txt](LogisticRegression.txt), and a test compares it.

## Run the sample

From the repository root, run [LogisticRegression.cs](LogisticRegression.cs) or [LogisticRegression.fsx](LogisticRegression.fsx)
with the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/LogisticRegression/LogisticRegression.cs -c Release --
dotnet fsi numerics/samples/LogisticRegression/LogisticRegression.fsx
```

On macOS and Linux, you can also run `./numerics/samples/LogisticRegression/LogisticRegression.cs`
or `./numerics/samples/LogisticRegression/LogisticRegression.fsx` directly.
