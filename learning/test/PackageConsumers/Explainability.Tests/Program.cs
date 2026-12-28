// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Learning;
using Axiotypic.Learning.Explainability;

var reference = Tensor.Create<double>([8, 1, 8, 7, 12, 1, 12, 7], [4, 2]);
var rows = Tensor.Create<double>([12, 7], [1, 2]);
var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 1));
var model = plan.Fit(reference, [2, 4, 5, 15]);
CheckRidge(Shap.Exact(model, reference, rows));
CheckRidge(Shap.Linear(model, reference, rows));

// Each of the three inputs is last twice in the six orders for this seed.
var zeros = Tensor.Create<double>([0, 0, 0], [1, 3]);
var ones = Tensor.Create<double>([1, 1, 1], [1, 3]);
var sampled = Shap.Permutation(new Product(), zeros, ones, pairs: 3, seed: 4);
Check(0, sampled.BaseValue);
Check(1, sampled.Predictions[0]);
for (var i = 0; i < 3; i++)
{
    Check(1.0 / 3, sampled.GetValues(0)[i]);
    Check(1.0 / 6, sampled.GetStandardErrors(0)[i]);
}

static void CheckRidge(ShapResult result)
{
    Check(6.5, result.BaseValue);
    Check(2.8, result.GetValues(0)[0]);
    Check(2.4, result.GetValues(0)[1]);
    Check(11.7, result.Predictions[0]);
    var printed = result.ToString();
    if (!printed.Contains("\n0                           2.8\n1                           2.4\n", StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"The table lacks a mean absolute value:\n{printed}");
    }

    Console.WriteLine(printed);
}

static void Check(double expected, double actual)
{
    if (!(Math.Abs(actual - expected) <= 1e-12))
    {
        throw new InvalidOperationException($"Expected {expected:R}, got {actual:R}.");
    }

    Console.WriteLine(actual.ToString("F6", CultureInfo.InvariantCulture));
}

sealed class Product() : RegressionModel(3)
{
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = features[i, 0] * features[i, 1] * features[i, 2];
        }
    }
}
