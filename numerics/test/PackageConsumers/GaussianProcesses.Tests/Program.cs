// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

// The package checks also publish this program for the browser, where it must print the same lines. The last bits of a
// result can differ there, so a result is checked to a tolerance and printed with six decimals.
// Every expected value is at most 5.5, so this absolute tolerance allows for rounding only.
const double Tolerance = 1e-12;

// Three rows of two features. The squared distances between them are 1, 5 and 4. The dot products are 0 with the first
// row, 1 for the second row with itself or the third, and 5 for the third row with itself. The expected values come from
// the formula of each kernel, worked out to 50 digits outside .NET.
double[] rows = [0, 0, 1, 0, 1, 2];
double[] constant = [2, 2, 2, 2, 2, 2, 2, 2, 2];
double[] linear = [0, 0, 0, 0, 0.5, 0.5, 0, 0.5, 2.5];

// exp(-d² / 8) for a variance of 1 and a length scale of 2.
const double Near1 = 0.88249690258459540286;
const double Near4 = 0.60653065971263342360;
const double Near5 = 0.53526142851899024196;
double[] smooth = [1, Near1, Near5, Near1, 1, Near4, Near5, Near4, 1];

// exp(-d / 2) for a variance of 1 and a length scale of 2.
const double Rough1 = 0.60653065971263342360;
const double Rough4 = 0.36787944117144232160;
const double Rough5 = 0.32692189535175791127;
double[] rough = [1, Rough1, Rough5, Rough1, 1, Rough4, Rough5, Rough4, 1];

// The Matérn formulas for a variance of 1 and a length scale of 2.
const double Slope1 = 0.78488765395745065448;
const double Slope4 = 0.48335772459650765060;
const double Slope5 = 0.42346851483873414486;
double[] slope = [1, Slope1, Slope5, Slope1, 1, Slope4, Slope5, Slope4, 1];
const double Curve1 = 0.82864914241812531308;
const double Curve4 = 0.52399410883182031059;
const double Curve5 = 0.45830790898343493970;
double[] curve = [1, Curve1, Curve5, Curve1, 1, Curve4, Curve5, Curve4, 1];
var sum = new double[9];
for (var i = 0; i < sum.Length; i++)
{
    sum[i] = constant[i] + linear[i] + smooth[i];
}

var constantKernel = Kernels.Constant(variance: 2);
var linearKernel = Kernels.Linear(variance: 0.5);
var smoothKernel = Kernels.SquaredExponential(variance: 1, lengthScale: 2);
CheckFeatures("constant", constantKernel, constant);
CheckFeatures("linear", linearKernel, linear);
CheckFeatures("squared exponential", smoothKernel, smooth);
CheckFeatures("Matern 3/2", Kernels.Matern32(variance: 1, lengthScale: 2), slope);
CheckFeatures("Matern 5/2", Kernels.Matern52(variance: 1, lengthScale: 2), curve);
CheckFeatures("exponential", Kernels.Exponential(variance: 1, lengthScale: 2), rough);
CheckFeatures("sum by operator", constantKernel + linearKernel + smoothKernel, sum);
CheckFeatures("sum by method", Kernels.Sum(constantKernel, linearKernel).Add(smoothKernel), sum);

// One kernel for each column. The first two rows differ in the first column, and the last two in the second.
const double Near = 0.60653065971263342360; // exp(-1/2)
const double Both = 0.36787944117144232160; // exp(-1)
double[] product = [1, Near, Both, Near, 1, Near, Both, Near, 1];
string[] names = ["place", "day"];
var onPlace = Kernels.Exponential(variance: 1, lengthScale: 2).OnColumns(["place"], names);
var onDay = Kernels.SquaredExponential(variance: 1, lengthScale: 2).OnColumns(["day"], names);
CheckFeatures("product by operator", onPlace * onDay, product);
CheckFeatures("product by method", Kernels.Product(onPlace, onDay), product);
if (!(onPlace * onDay).FeatureNames.SequenceEqual(names))
{
    throw new InvalidOperationException("The product does not report the order of its features.");
}

try
{
    smoothKernel.OnColumns(["Day"], names);
    throw new InvalidOperationException("An unknown column was accepted.");
}
catch (ArgumentException)
{
    // The names are compared exactly.
}

// The covariances at distances 1, 2 and 3, for a variance of 3 and a length scale of 2.
CheckInputs(GaussianProcessKernel.SquaredExponential,
    [2.64749070775378620859, 1.81959197913790027081, 0.97395740207504918939]);
CheckInputs(GaussianProcessKernel.Matern32,
    [2.35466296187235196344, 1.45007317378952295179, 0.80326982059322800442]);
CheckInputs(GaussianProcessKernel.Matern52,
    [2.48594742725437593923, 1.57198232649546093178, 0.84948981401939760674]);
CheckInputs(GaussianProcessKernel.Exponential,
    [1.81959197913790027081, 1.10363832351432696479, 0.66939048044528948680]);

void CheckFeatures(string label, Kernel kernel, double[] expected)
{
    var features = new ReadOnlyTensorSpan<double>(rows, [3, 2]);
    var symmetric = new double[9];
    kernel.Symmetric(features, symmetric);
    AllNear($"{label}, symmetric", expected, symmetric);

    // The covariances of every row with the last two.
    var cross = new double[6];
    kernel.Cross(features, new ReadOnlyTensorSpan<double>(rows.AsSpan(2), [2, 2]), cross);
    AllNear($"{label}, cross", [expected[1], expected[2], expected[4], expected[5], expected[7], expected[8]], cross);

    var diagonal = new double[3];
    kernel.Diagonal(features, diagonal);
    AllNear($"{label}, diagonal", [expected[0], expected[4], expected[8]], diagonal);
}

void CheckInputs(GaussianProcessKernel family, double[] atDistance)
{
    var kernel = new StationaryCovariance(lengthScale: 2, variance: 3, family);
    if (kernel.LengthScale != 2 || kernel.Variance != 3 || kernel.Kernel != family)
    {
        throw new InvalidOperationException($"{family}: the kernel does not report the parameters it was given.");
    }

    double[] inputs = [0, 1, 3];
    var (one, two, three) = (atDistance[0], atDistance[1], atDistance[2]);
    AllNear($"{family}, evaluate", atDistance, [kernel.Evaluate(0, 1), kernel.Evaluate(3, 1), kernel.Evaluate(0, 3)]);

    var symmetric = new double[9];
    kernel.Fill(inputs, new TensorSpan<double>(symmetric, [3, 3]));
    AllNear($"{family}, symmetric", [3, one, three, one, 3, two, three, two, 3], symmetric);

    var cross = new double[6];
    kernel.Cross(inputs, inputs.AsSpan(1), new TensorSpan<double>(cross, [3, 2]));
    AllNear($"{family}, cross", [one, three, 3, two, two, 3], cross);

    var diagonal = new double[3];
    kernel.Diagonal(inputs, diagonal);
    AllNear($"{family}, diagonal", [3, 3, 3], diagonal);
}

static void AllNear(string label, double[] expected, double[] actual)
{
    for (var i = 0; i < expected.Length; i++)
    {
        // The comparison is false for NaN, so NaN fails too.
        if (!(Math.Abs(actual[i] - expected[i]) <= Tolerance))
        {
            throw new InvalidOperationException(
                $"{label}: expected element {i} to be {expected[i]:R}, found {actual[i]:R}.");
        }
    }

    Console.WriteLine($"{label}: {string.Join(", ", actual.Select(Text))}");
}

static string Text(double value) => value.ToString("F6", CultureInfo.InvariantCulture);
