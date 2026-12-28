# Compare standard errors for one fitted slope

Ten students from five schools have a score and an age measured in years relative to a reference age. The fitted
line rises by about 2.26 score points per year. How much uncertainty surrounds that slope?

## Run the sample

From the repository root, run [StandardErrors.cs](StandardErrors.cs) or [StandardErrors.fsx](StandardErrors.fsx)
with the .NET SDK. Both commands build the local libraries as needed.

```shell
dotnet run --file numerics/samples/StandardErrors/StandardErrors.cs -c Release --
dotnet fsi numerics/samples/StandardErrors/StandardErrors.fsx
```

On macOS and Linux, you can also run `./numerics/samples/StandardErrors/StandardErrors.cs` or
`./numerics/samples/StandardErrors/StandardErrors.fsx` directly.

## Read the output

Each program fits the line once. `WithErrors` changes how the program estimates the uncertainty of the slope.
The standard error estimates how much the fitted slope would vary across repeated samples.

```text
Method    Slope  Std. error  df  Lower 95%  Upper 95%
------  -------  ----------  --  ---------  ---------
Usual   2.26061    0.217761   8    1.75845    2.76276
HC3     2.26061    0.279899   8    1.61516    2.90605
Groups  2.26061    0.273099   4    1.50236    3.01885

Some numbers are rounded to 6 significant digits or to a whole number.
```

- **Usual** assumes independent errors with the same variance for every student.
- **HC3** allows the variance to differ between students. It still assumes independence.
- **Groups** allows the two students in each school to have correlated errors. It assumes independent schools.

Why does the school method give the widest 95% confidence interval when HC3 has the largest standard error?
The interval also depends on the degrees of freedom (`df`). The first two methods use 10 students minus the two
fitted coefficients, or 8. The school method uses 5 schools minus 1, or 4. That raises the multiplier on the standard
error from about 2.31 to 2.78.

Five schools are too few to rely on the grouped interval for a real study. The example shows how the calculation
changes when students share a school.
