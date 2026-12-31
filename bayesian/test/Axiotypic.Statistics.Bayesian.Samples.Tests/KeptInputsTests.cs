// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class KeptInputsTests
{
    [Fact]
    public async Task BothProgramsShowThatAKeptClassAverageLeaksTheHeldOutGain()
    {
        var outputs = await Task.WhenAll(SampleProgram.OutputAsync("KeptInputs.cs"), SampleProgram.OutputAsync("KeptInputs.fsx"));
        var lines = outputs[0];
        Assert.Equal(lines, outputs[1]);

        double[] hours = [-1.5, 0.5, 1, -1, 0, 1.5, -0.5, 0.5, -0.5];
        double[] gain = [-0.4, 1.6, 0.9, -1.4, 0.5, 1.2, 0.1, -0.9, -1.3];
        var all = Enumerable.Range(0, gain.Length).ToArray();
        Check("Hours", kept: true, _ => hours);
        Check("Class average, kept", kept: true, _ => Averages(all));
        Check("Class average, calculated again", kept: false, Averages);

        void Check(string heading, bool kept, Func<int[], double[]> input)
        {
            var section = SampleTable.Section(lines, heading);
            Assert.Equal(kept, section.Any(line => line.StartsWith("Each fit kept the priors and inputs", StringComparison.Ordinal)));
            var exact = all.Sum(row =>
            {
                int[] training = [.. all.Where(other => other != row)];
                var x = input(training);
                return LogPredictiveDensity(training.Select(other => (x[other], gain[other])), x[row], gain[row]);
            });
            Assert.Equal(exact, SampleTable.Value(section.Select(line => line.TrimEnd('.')).ToArray(), "Total ELPD = "), 0.1);
        }

        // The average gain in the class of each pupil, from some of the pupils. Each class has three.
        double[] Averages(int[] rows) => [.. all.Select(row => rows.Where(other => other / 3 == row / 3).Average(other => gain[other]))];
    }

    // The two coefficients have variance 4 before the data, and the noise has variance 1.
    private static double LogPredictiveDensity(IEnumerable<(double X, double Y)> training, double x, double y)
    {
        double p11 = 0.25, p12 = 0, p22 = 0.25, sumY = 0, sumXY = 0;
        foreach (var row in training)
        {
            p11 += 1;
            p12 += row.X;
            p22 += row.X * row.X;
            sumY += row.Y;
            sumXY += row.X * row.Y;
        }

        var determinant = (p11 * p22) - (p12 * p12);
        var a = ((p22 * sumY) - (p12 * sumXY)) / determinant;
        var b = ((p11 * sumXY) - (p12 * sumY)) / determinant;
        var variance = 1 + ((p22 - (2 * x * p12) + (x * x * p11)) / determinant);
        var error = y - a - (b * x);
        return -0.5 * (Math.Log(2 * Math.PI * variance) + (error * error / variance));
    }
}
