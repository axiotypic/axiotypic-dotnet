// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Numerics.Samples;

[Trait("Tier", "Functional")]
public sealed class RaschModelSampleTests
{
    // SciPy 1.18.1 maximized the likelihood of the 16 patterns of answers on 101 Gauss-Hermite nodes and on 1,201 evenly
    // spaced nodes from -9 to 9. The two results agree to ten decimals.
    private const double Spread = 1.3445563874;
    private const double LogLikelihood = -2437.846582864;
    private static readonly double[] s_difficultiesInSpreads = [-0.8832855679, -0.3017947826, 0.4058863428, 0.8325656472];

    [Fact]
    public async Task WordsKeepTheirOrderAndMatchTheReference()
    {
        var lines = await BothLanguagesAsync();
        Assert.Equal(Spread, Number(lines, "Quadrature", 2), 0.00001);
        Assert.Equal(LogLikelihood, Number(lines, "Quadrature", 3), 0.000001);

        // Laplace makes the children look more alike.
        Assert.True(Number(lines, "Laplace", 2) < Spread - 0.05);

        (string Word, string Yes)[] words = [("cup", "709"), ("boat", "575"), ("bridge", "400"), ("umbrella", "302")];
        for (var i = 0; i < words.Length; i++)
        {
            Assert.Equal(words[i].Yes, Row(lines, words[i].Word)[1]);
            Assert.Equal(Spread * s_difficultiesInSpreads[i], Number(lines, words[i].Word, 2), 0.00001);
            Assert.Equal(s_difficultiesInSpreads[i], Number(lines, words[i].Word, 4), 0.00001);
        }
    }

    [Fact]
    public async Task AbilityIsTheMostLikelyValueForEachNumberOfAnswers()
    {
        var lines = await BothLanguagesAsync();
        int[] children = [138, 228, 274, 230, 130];
        for (var yes = 0; yes < children.Length; yes++)
        {
            var label = yes.ToString(CultureInfo.InvariantCulture);
            Assert.Equal(children[yes], Number(lines, label, 1));
            var ability = MostLikely(yes);
            Assert.Equal(ability, Number(lines, label, 2), 0.001);
            Assert.Equal(ability / Spread, Number(lines, label, 3), 0.001);
        }
    }

    [Fact]
    public async Task OneModelFindsTheEffectsOfAgeAndLength()
    {
        var lines = await BothLanguagesAsync();
        Assert.True(Math.Abs(Number(lines, "Age, one model", 2) - 0.8) < 4 * Number(lines, "Age, one model", 3));
        Assert.True(Math.Abs(Number(lines, "Length, one model", 2) + 0.5) < 4 * Number(lines, "Length, one model", 3));

        // An effect of zero must not pass the two checks above.
        Assert.True(Number(lines, "Age, one model", 3) < 0.1);
        Assert.True(Number(lines, "Length, one model", 3) < 0.1);

        // Scores are pulled toward the average, so a line through them is less steep.
        Assert.True(Number(lines, "Age, from scores", 2) < Number(lines, "Age, one model", 2) - 0.05);

        // The standard deviation of n known effects has a standard error of about sd / sqrt(2 (n - 1)).
        Check("Children", 1, 400);
        Check("Schools", 0.5, 20);
        Check("Words", 0.5, 24);

        void Check(string label, double truth, int count) =>
            Assert.Equal(truth, Number(lines, label, 2), 4 * truth / Math.Sqrt(2 * (count - 1)));
    }

    /// <summary>Finds where the derivative of the log posterior is zero, by halving an interval.</summary>
    private static double MostLikely(int yes)
    {
        var (low, high) = (-10.0, 10.0);
        for (var i = 0; i < 60; i++)
        {
            var middle = (low + high) / 2;
            var slope = yes - (middle / (Spread * Spread))
                - s_difficultiesInSpreads.Sum(difficulty => 1 / (1 + Math.Exp((Spread * difficulty) - middle)));
            (low, high) = slope > 0 ? (middle, high) : (low, middle);
        }

        return low;
    }

    private static async Task<string[]> BothLanguagesAsync()
    {
        var lines = await SampleProgram.OutputAsync("RaschModel.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("RaschModel.fsx"));
        return lines;
    }

    private static double Number(string[] lines, string label, int column) =>
        double.Parse(Row(lines, label)[column], CultureInfo.InvariantCulture);

    /// <summary>The cells of the one row of a table that starts with this label.</summary>
    private static string[] Row(string[] lines, string label) =>
        lines.Select(line => line.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Single(cells => cells.Length > 1 && cells[0] == label);
}
