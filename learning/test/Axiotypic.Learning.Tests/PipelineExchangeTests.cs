// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>The C# half of a check that a pipeline saved in one language gives the same predictions in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. The files in it are
/// <c>*.pipeline</c>, and <c>*.bits</c> for the predictions as they were before the pipeline was saved.
/// Run alone, each test uses its own folder and does both halves.
/// </remarks>
public sealed class PipelineExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_PIPELINE_EXCHANGE";

    // A factorial design has means of 0 and scales of 1. The ridge slopes are 2 and 2/3, so they cancel on the first
    // new row, and the model must solve again.
    private static readonly double[] s_x = [-1, -1, -1, 1, 1, -1, 1, 1, -1, -1, -1, 1, 1, -1, 1, 1];
    private static readonly double[] s_y = [-3, -1, 3, 5, -3, -1, 3, 5];
    private static readonly double[] s_uneven = [0.1, 7, 0.4, -3, 1.9, 8, 2.2, 6, -1.3, 2, 0.7, 11, 5.1, -4, 0.3, 9];

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(10, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            SaveAll(folder);
        }

        Check<RidgeRegressionModel>("ridge");
        Check<RidgeRegressionModel>("solved");
        Check<RidgeRegressionModel>("uneven");
        Check<OrdinaryLeastSquaresRegressionModel>("leastSquares");
        Check<MeanRegressionModel>("mean");

        void Check<TModel>(string name) where TModel : IRegressionModel
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var pipeline = Pipeline.Load<TModel>(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(pipeline.Predict(NewRows())));
            Assert.Throws<ArgumentException>(() => pipeline.Predict(Matrix([1, 2, 3], 3)));
        }
    });

    private static void SaveAll(string folder)
    {
        var start = Pipeline.Start(Transforms.Standardize());
        var ridge = start.Then(Regressors.Ridge(penalty: 4)).Fit(Matrix(s_x, 2), s_y);
        SavePipeline("ridge", ridge);
        Assert.Equal(1, ridge.Predict(NewRows())[0]);
        SavePipeline("solved", ridge);
        SavePipeline("uneven", start.Then(Regressors.Ridge(0.3, penalizeIntercept: true)).Fit(Matrix(s_uneven, 2), s_y));
        SavePipeline("leastSquares", start.Then(Regressors.OrdinaryLeastSquares()).Fit(Matrix(s_uneven, 2), s_y));
        SavePipeline("mean", start.Then(Regressors.Mean()).Fit(Matrix(s_uneven, 2), s_y));

        void SavePipeline<TModel>(string name, FittedPipeline<TModel> pipeline) where TModel : IRegressionModel
        {
            // Save first, because a prediction can change the state that the file holds.
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                pipeline.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(pipeline.Predict(NewRows())));
        }
    }

    private static Tensor<double> NewRows()
    {
        var large = Math.ScaleB(1, 100);
        return Matrix([large, -3 * large, 0, 0, 0.1, 0.7, 5, -2], 2);
    }

    private static Tensor<double> Matrix(double[] values, int columns) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    private static byte[] Bits(double[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-pipeline-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
