// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#:project ../numerics/src/Axiotypic.DataFrames/Axiotypic.DataFrames.csproj
#:project ../numerics/src/Axiotypic.Statistics/Axiotypic.Statistics.csproj

// Run from the repository root with dotnet run --file docs/plotting-reference.cs
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;

static void Check(string label, bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException(label);
    }

    Console.WriteLine(label);
}

int[] x = [0, 1, 10];
double[] y = [10, -7, 22];
var fit = LinearRegression.Fit(x, y);
Check("Fitted endpoints at x = 0 and 10 are 1 and 21",
    Math.Abs(fit.Predict(0) - 1) < 1e-12 && Math.Abs(fit.Predict(10) - 21) < 1e-12);
Check("Middle observation is 30 units into a 300-unit linear plot",
    300.0 * (x[1] - x[0]) / (x[2] - x[0]) == 30);

double[] padded = [10, 999, -7, 999, 22];
var view = new ReadOnlyTensorSpan<double>(padded, [3], [2]);
var sample = Series.Create(view);
Check("Linear quartiles ignore padding", sample.Quantiles().AsSpan().SequenceEqual([1.5, 10, 16]));

var stages = CategorySet.CreateOrdered(40, 10, 70);
int[] codes = [70, 40, 70];
var answers = Series.Create(codes, "stage", stages);
Check("Counts in declared order include the unused level",
    answers.CategoryCounts().AsSpan().SequenceEqual([1, 0, 2]));

long origin = 1L << 53;
long next = origin + 1;
Check("Subtracting the origin first preserves one step",
    (double)next == (double)origin && (double)(next - origin) == 1);
