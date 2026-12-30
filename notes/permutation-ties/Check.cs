#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../numerics/src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
#:include ../../numerics/src/Axiotypic.Numerics/ExactDotProduct.cs
#:include ../../numerics/src/Axiotypic.Numerics/ExactProductSum.cs
#:include ../../numerics/src/Axiotypic.Numerics/ExactDouble.cs
#:include ../../numerics/src/Axiotypic.Numerics/FloatingPointSummation.cs
#:include ../../numerics/src/Axiotypic.Numerics/UnboundedSum.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

const AlternativeHypothesis upper = AlternativeHypothesis.Greater;
const int pairings = 720;
Console.WriteLine($"Last value | Pearson | Narrow | Strict | Exact products (of {pairings})");
foreach (var last in new[] { 10_000, 100_000, 200_000, 500_000, 1_000_000, 10_000_000, 100_000_000, 1_000_000_000 })
{
    double[] x = [0, 1, 2, 3, 4, last];
    var observed = Stats.PearsonCorrelation(x, x);
    var current = PermutationTest.Pairings(x, x, Stats.PearsonCorrelation, pairings, new Philox(42), upper);
    var narrow = PermutationTest.Pairings<double>(x, x,
        (a, b) => Compare(Stats.PearsonCorrelation(a, b), observed), pairings, new Philox(42), upper);
    var strict = PermutationTest.Pairings<double>(x, x,
        (a, b) => Stats.PearsonCorrelation(a, b).CompareTo(observed), pairings, new Philox(42), upper);
    var exact = Pearson(x, x, upper);
    Check(exact, 1, pairings);
    Console.WriteLine($"{last} | {Count(current)} | {Count(narrow)} | {Count(strict)} | {Count(exact)}");
}

const int partitions = 924;
Console.WriteLine($"Origin | Difference of means | Narrow | Integer tenths (of {partitions})");
int[] first = [2, 5, 7, 4, 3, 5];
int[] second = [3, 4, 5, 5, 4, 7];
var reference = PermutationTest.TwoSample<int>(first, second,
    (a, b) => Stats.SumChecked(a) - Stats.SumChecked(b), partitions, new Philox(42), upper);
Check(reference, 659, partitions);
foreach (var origin in new[] { 0, 1000, 10_000, 100_000 })
{
    var x = Array.ConvertAll(first, value => (double)(origin + (value / 10m)));
    var y = Array.ConvertAll(second, value => (double)(origin + (value / 10m)));
    var observed = Difference(x, y);
    var current = PermutationTest.TwoSample(x, y, Difference, partitions, new Philox(42), upper);
    var narrow = PermutationTest.TwoSample<double>(x, y,
        (a, b) => Compare(Difference(a, b), observed), partitions, new Philox(42), upper);
    Console.WriteLine($"{origin} | {Count(current)} | {Count(narrow)} | {Count(reference)}");
}

// The observed product is 50, equal to the product of the two sums divided by six.
double[] xZero = [0, 1, 2, 3, 4, 10];
double[] yZero = [4, 1, 0, 3, 5, 2];
var zero = PermutationTest.Pairings(xZero, yZero, Stats.PearsonCorrelation, pairings, new Philox(42), upper);
var zeroReference = Pearson(xZero, yZero, upper);
Check(zeroReference, 366, pairings);
Console.WriteLine($"Zero correlation | {zero.Statistic:R} | {Count(zero)} | {Count(zeroReference)}");

// Two equal observations give two orders at the maximum. Reversing the sign exchanges tails.
double[] repeated = [0, 1, 1, 3, 4, 1e9];
Check(Pearson(repeated, repeated, upper), 2, 720);
Check(Pearson(repeated, repeated, AlternativeHypothesis.TwoSided), 4, 720);
Check(Pearson(repeated, Array.ConvertAll(repeated, v => -v), AlternativeHypothesis.Less), 2, 720);
Check(Pearson([0, double.Epsilon, double.MaxValue], [0, 1, 2], upper), 1, 6);

// Decimal tenths have a tie that the nearest binary fractions do not.
Check(Pearson([0, 1, 2], [1, 3, 2], upper), 3, 6);
Check(Pearson([0, 1, 2], [0.1, 0.3, 0.2], upper), 2, 6);

static double Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) => Stats.Mean(x) - Stats.Mean(y);

// The same rounded statistic as the current test, with only its narrower tolerance.
static int Compare(double value, double observed)
{
    var tolerance = (100.0 / (1L << 52)) * Math.Abs(observed);
    return value < observed - tolerance ? -1 : value > observed + tolerance ? 1 : 0;
}

// Trial for finite, nonconstant samples. Compute the exact sign before the callback returns a double.
static PermutationTestResult Pearson(double[] x, double[] y, AlternativeHypothesis alternative)
{
    var correlation = Stats.PearsonCorrelation(x, y);
    if (!double.IsFinite(correlation))
    {
        throw new ArgumentException("This check needs a defined correlation.");
    }

    var negativeObserved = ExactDotProduct.Compute(x, y);
    negativeObserved.Multiply(-1);
    double Order(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
    {
        var difference = ExactDotProduct.Compute(a, b);
        difference.Add(negativeObserved);
        return difference.Sign;
    }

    // Cross-check with a separate integer calculation on each stream. Each sample has at least six orders.
    var left = Units(x);
    var right = Units(y);
    var observed = Product(left, right);
    double Reference(ReadOnlySpan<BigInteger> a, ReadOnlySpan<BigInteger> b) => Product(a, b).CompareTo(observed);
    var result = PermutationTest.PearsonPairings(x, y, pairings, new Philox(42), alternative);
    foreach (var budget in new[] { result.Permutations - 1, result.Permutations })
    {
        var serial = PermutationTest.Pairings(x, y, Order, budget, new Philox(42), alternative);
        var expected = PermutationTest.Pairings(left, right, Reference, budget, new Philox(42), alternative);
        if (serial != expected)
        {
            throw new InvalidOperationException("The serial test disagrees with the integer reference.");
        }

        CheckPublicResult(PermutationTest.PearsonPairings(x, y, budget, new Philox(42), alternative), expected);
        var seeded = PermutationTest.Pairings(left, right, Reference, budget, 42, 1, alternative);
        foreach (var workers in new[] { 1, 3 })
        {
            var actual = PermutationTest.Pairings(x, y, Order, budget, 42, workers, alternative);
            if (actual != seeded || (actual.IsExact && actual != serial))
            {
                throw new InvalidOperationException("The seeded test disagrees with the integer reference.");
            }

            CheckPublicResult(PermutationTest.PearsonPairings(x, y, budget, 42, workers, alternative), seeded);
        }
    }

    return result;

    void CheckPublicResult(PermutationTestResult actual, PermutationTestResult reference)
    {
        // The reference reports the sign of the change in the sum of products. The public method reports r.
        var expected = reference with { Statistic = correlation };
        if (actual != expected)
        {
            throw new InvalidOperationException($"PearsonPairings returned {actual}. Expected {expected}.");
        }
    }
}

static BigInteger Product(ReadOnlySpan<BigInteger> x, ReadOnlySpan<BigInteger> y)
{
    var sum = BigInteger.Zero;
    for (var i = 0; i < x.Length; i++)
    {
        sum += x[i] * y[i];
    }

    return sum;
}

// Each nonzero value is a signed integer times a power of two. Use the same power for the whole sample.
static BigInteger[] Units(double[] values)
{
    var least = values.Where(v => v != 0).Min(v => Math.ILogB(v));
    return Array.ConvertAll(values, value =>
    {
        if (value == 0)
        {
            return BigInteger.Zero;
        }

        var exponent = Math.ILogB(value);
        var digits = (long)Math.ScaleB(value, 52 - exponent);
        return (BigInteger)digits << (exponent - least);
    });
}

static int Count(PermutationTestResult result) => (int)Math.Round(result.PValue * result.Permutations);

static void Check(PermutationTestResult result, int count, int total)
{
    if (!result.IsExact || result.Permutations != total || result.PValue != (double)count / total)
    {
        throw new InvalidOperationException($"Expected {count} of {total}, got {result}.");
    }
}
