// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class TutoringTrialSampleTests
{
    [Theory]
    [InlineData("TutoringTrial.cs")]
    [InlineData("TutoringTrial.fsx")]
    public async Task TheProgramPlansTheTrialAndEstimatesTheGain(string sample)
    {
        // C# writes the numbers in the culture of the machine, and F# in the invariant culture.
        var separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        var output = await SampleProgram.OutputAsync(sample);
        string[] lines = [.. output.Select(line => line.Replace(separator, ".", StringComparison.Ordinal))];
        Assert.Equal(["False", "True", "64", "0.67", "148", "True"], lines[..^1]);

        // The scores have means of 50.767981646981276 and 54.64785614777303, and sums of squares about them of
        // 14301.091297285715 and 14695.214015962876, for 148 students each. Integrating the average and the gain exactly,
        // and the noise on a grid of 7,001 points from 7 to 14, gives a 95% interval from 1.4666 to 5.8963.
        // An end of the interval has a Monte Carlo standard error of about 0.07. Allow four of them and the rounding.
        var interval = Regex.Match(lines[^1], @"^(\S+) to (\S+)$");
        Assert.True(interval.Success, lines[^1]);
        Assert.Equal(1.4666, double.Parse(interval.Groups[1].Value, CultureInfo.InvariantCulture), 0.33);
        Assert.Equal(5.8963, double.Parse(interval.Groups[2].Value, CultureInfo.InvariantCulture), 0.33);
    }

    [Fact]
    public async Task TheReadmeShowsTheCodeOfTheSample()
    {
        var readme = await ReadAsync("README.md");
        var blocks = Regex.Matches(readme, "^```csharp\n(.*?)^```$", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.Equal(3, blocks.Count);

        // The sample starts with its project references and the license.
        var program = await ReadAsync("TutoringTrial.cs");
        var code = program[program.IndexOf("using ", StringComparison.Ordinal)..];
        Assert.Equal(code, string.Join('\n', blocks.Select(block => block.Groups[1].Value)));
    }

    // Git can write the files with Windows line endings.
    private static async Task<string> ReadAsync(string name) =>
        (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TutoringTrial", name),
            TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
}
