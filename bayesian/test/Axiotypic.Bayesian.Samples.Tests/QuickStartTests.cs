// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Runs both versions of QuickStart and compares the numbers they print with NetMC.</summary>
/// <remarks>ReferenceValues/README.md says where the reference and the bounds come from.</remarks>
[Trait("Tier", "Functional")]
public sealed class QuickStartTests
{
    private const string CSharp = "Axiotypic.Bayesian.Samples.QuickStart";
    private const string FSharp = "Axiotypic.Bayesian.Samples.QuickStart.FSharp";

    // Each sample runs once, and every test reads the same output.
    private static readonly ConcurrentDictionary<string, Lazy<Task<string[]>>> Outputs = new();

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task EstimatesAgreeWithNetMC(string sample)
    {
        var lines = await Run(sample);
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "quickstart.json"));
        var reference = await JsonSerializer.DeserializeAsync<Row[]>(
            file, JsonSerializerOptions.Web, TestContext.Current.CancellationToken);
        Assert.NotNull(reference);
        Assert.Equal(19, reference.Length);

        foreach (var row in reference)
        {
            var printed = Numbers(lines, row.Name);
            for (var i = 0; i < 4; i++)
            {
                var bound = 5 * row.Error[i] * Math.Sqrt(1 + (1 / 200.0));
                Assert.True(Math.Abs(printed[i] - row.Average[i]) <= bound,
                    $"{row.Name}, column {i + 1}: {printed[i]} is not within {bound:F4} of {row.Average[i]}.");
            }

            // The new group comes from an update, which gives no R-hat.
            Assert.True(row.Name == "newRate" ? double.IsNaN(printed[5]) : printed[5] < 1.05, $"{row.Name}: R-hat {printed[5]}");
        }
    }

    [Theory]
    [InlineData(CSharp)]
    [InlineData(FSharp)]
    public async Task SavedDrawsGiveTheSameAnswers(string sample) =>
        Assert.Equal("Same answers from the saved file: True", (await Run(sample))[^1]);

    [Fact]
    public async Task BothLanguagesPrintTheSame() => Assert.Equal(await Run(CSharp), await Run(FSharp));

    private static double[] Numbers(string[] lines, string name)
    {
        var line = Assert.Single(lines, line => line.StartsWith(name + " ", StringComparison.Ordinal));
        return [.. line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(text => double.Parse(text, CultureInfo.InvariantCulture))];
    }

    private static Task<string[]> Run(string sample) =>
        Outputs.GetOrAdd(sample, static name => new Lazy<Task<string[]>>(() => Start(name))).Value;

    private static async Task<string[]> Start(string sample)
    {
        // Every project has the same layout below its own folder.
        var folder = AppContext.BaseDirectory.Replace(
            Path.Combine("test", "Axiotypic.Bayesian.Samples.Tests"), Path.Combine("samples", sample), StringComparison.Ordinal);
        var start = new ProcessStartInfo("dotnet", [Path.Combine(folder, sample + ".dll")])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var child = Process.Start(start)!;
        var token = TestContext.Current.CancellationToken;
        var errors = child.StandardError.ReadToEndAsync(token);
        var output = await child.StandardOutput.ReadToEndAsync(token).ConfigureAwait(false);
        await child.WaitForExitAsync(token).ConfigureAwait(false);
        Assert.True(child.ExitCode == 0, $"{sample} failed:\n{output}\n{await errors.ConfigureAwait(false)}");
        return output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
    }

    /// <summary>The mean, standard deviation, 5% and 95% quantiles, averaged over runs, and their spread between runs.</summary>
    private sealed record Row(string Name, double[] Average, double[] Error);
}
