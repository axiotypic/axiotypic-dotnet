// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples;

public sealed class PowerCheckProgramTests
{
    private const string CSharp = "PowerCheck.cs";
    private const string FSharp = "PowerCheck.fsx";

    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task NoArgumentsRunOnlyTheSixStudyExample(string program)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit);
        result.EnsureSuccess();
        Assert.Contains("6 scheduled, 6 completed", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("Illustration only.", result.StandardOutput, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData(CSharp, FSharp)]
    [InlineData(FSharp, CSharp)]
    public async Task BothLanguagesKeepTheFailedFitAndItsRetry(string writer, string reader)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "interrupt.studies");
            var output = await RunAsync(writer, "interrupt", path);
            Assert.Equal(output, await RunAsync(reader, "read", path));
            Assert.Contains("6 scheduled, 2 completed", output, StringComparison.Ordinal);
            Assert.Contains("Failed (InvalidOperationException)", output, StringComparison.Ordinal);
            Assert.Contains("Canceled", output, StringComparison.Ordinal);
            Assert.Contains("NotStarted", output, StringComparison.Ordinal);
            Assert.Contains("Power unresolved", output, StringComparison.Ordinal);

            var studies = Load(path);
            Assert.Equal(2, studies.Reports.Count);
            Assert.Equal(726001UL, studies.Reports[1].Seed);
            var retry = Assert.Single(studies.Reports[1].Outcomes);
            Assert.Contains($"Study 1, attempt 1, seed {retry.Study.AnalysisSeed}: Completed", output, StringComparison.Ordinal);
            Assert.Single(folder.GetFiles());

            var overwrite = await SampleProgram.RunSampleAsync(writer, SampleProgram.DefaultLimit, "short", path);
            Assert.Equal(2, overwrite.ExitCode);
            Assert.Equal(output, await RunAsync(reader, "read", path));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task BothLanguagesFitTheSameStudiesIndependently()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var csharp = await ShortAsync(CSharp);
            var fsharp = await ShortAsync(FSharp);
            Assert.Equal(6, csharp.Completed);
            Assert.Equal(6, fsharp.Completed);
            foreach (var (left, right) in csharp.Outcomes.Zip(fsharp.Outcomes))
            {
                Assert.Equal(left.Study, right.Study);
                Assert.Equal(left.Result["probability"], right.Result["probability"]);
                Assert.Equal(left.Result["probability"] > 0.975, right.Result["probability"] > 0.975);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        async Task<StudySimulationReport<SavedStudyResult>> ShortAsync(string program)
        {
            var path = Path.Combine(folder.FullName, program + ".studies");
            _ = await RunAsync(program, "short", path);
            return Assert.Single(Load(path).Reports);
        }
    }

    // Four standard errors exclude the 0.801 rate of a flat prior. Also compare the decisions on the same data.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public async Task PowerAtSeed726000MatchesTheNormalCalculation()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "power.studies");
            var output = await RunAsync(CSharp, "run", path);
            Assert.Equal(output, await RunAsync(FSharp, "read", path));
            Assert.Contains("Power check passed.", output, StringComparison.Ordinal);
            var primary = Assert.Single(Load(path).Reports);
            const double Expected = 0.765944;
            const int Studies = 4000;
            Assert.Equal(Studies, primary.Scheduled);
            Assert.Equal(Studies, primary.Completed);
            var rate = primary.GetRate(result => result["probability"] > 0.975);
            Assert.Equal(Expected, rate.Rate, 4 * Math.Sqrt(Expected * (1 - Expected) / Studies));

            // Derive the cutoff from the known variance and the prior precision of 4.
            const double Variance = 2.0 / 63;
            var cutoff = 1.95996398454 * Math.Sqrt(Variance * (1 + (4 * Variance)));
            var disagreements = 0;
            foreach (var outcome in primary.Outcomes)
            {
                var random = PhiloxStreams.Create(726000, RandomStreamOperation.NumericsStudySimulation, 63, outcome.Study.Index);
                Assert.Equal(outcome.Study.AnalysisSeed, random.NextUInt64());
                var difference = 0.5 + (Math.Sqrt(Variance) * NormalDistribution.Standard.Sample(random));
                if ((difference > cutoff) != (outcome.Result["probability"] > 0.975))
                {
                    disagreements++;
                }
            }

            Assert.InRange(disagreements, 0, 120);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static SavedStudies Load(string path)
    {
        using var file = File.OpenRead(path);
        return StudySimulation.Load(file);
    }

    private static async Task<string> RunAsync(string program, string mode, string path)
    {
        var result = await SampleProgram.RunSampleAsync(program, SampleProgram.DefaultLimit, mode, path);
        result.EnsureSuccess();
        return result.StandardOutput;
    }
}
