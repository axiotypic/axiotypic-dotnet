// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning;

internal static class RegressionStudy
{
    public static Tensor<double> Inputs { get; } = Tensor.Create<double>([-1, 0, 1], [3, 1]);
    public static double[] Targets { get; } = [1, 4, 4];
    public static Tensor<double> Query { get; } = Tensor.Create<double>([2], [1, 1]);

    public static FittedPipeline<RidgeRegressionModel> FitRidge()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 3));
        return plan.Fit(Inputs, Targets);
    }
}
