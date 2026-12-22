// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

public sealed class LossReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("losses.json").GetProperty("cases");

    public static TheoryData<string> Batches => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Batches))]
    public void BatchValuesAndGradientsMatchNumPyAndSciPy(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        if (entry.GetProperty("single").GetBoolean())
        {
            Check<float>(entry);
        }
        else
        {
            Check<double>(entry);
        }
    }

    private static void Check<T>(JsonElement entry) where T : struct, IFloatingPointIeee754<T>
    {
        T[] Values(string key) => Array.ConvertAll(ReferenceFile.Doubles(entry.GetProperty(key)), T.CreateChecked);
        int[] Labels(string key) => [.. entry.GetProperty(key).EnumerateArray().Select(x => x.GetInt32())];

        var scores = Values("scores");
        var targets = Values("targets");
        var binary = Labels("binary");
        var logits = Values("logits");
        var labels = Labels("labels");
        var rows = scores.Length;
        var classes = logits.Length / rows;
        foreach (var reduction in new[] { LossReduction.Mean, LossReduction.Sum })
        {
            var divisor = reduction == LossReduction.Mean ? rows : 1;
            var gradient = new T[rows];
            Compare("squared", Losses.HalfSquaredError<T>(scores, targets, gradient, reduction), gradient);
            Compare("logistic", Losses.BinaryCrossEntropyFromLogits<T>(scores, binary, gradient, reduction), gradient);

            var matrix = new ReadOnlyTensorSpan<T>(logits, [rows, classes]);
            var output = new T[logits.Length];
            var destination = new TensorSpan<T>(output, [rows, classes]);
            Compare("multiclass", Losses.CrossEntropyFromLogits(matrix, labels, destination, reduction), output);

            void Compare(string key, double value, T[] actual)
            {
                var reference = entry.GetProperty(key);
                Assert.Equal(reference.GetProperty("value").GetDouble() / divisor, value, 2e-14);
                var expected = ReferenceFile.Doubles(reference.GetProperty("gradient"));
                Assert.Equal(expected.Length, actual.Length);
                for (var i = 0; i < actual.Length; i++)
                {
                    var rounded = T.CreateChecked(expected[i] / divisor);
                    Assert.Equal(double.CreateChecked(rounded), double.CreateChecked(actual[i]), 2e-15);
                }
            }
        }
    }
}
