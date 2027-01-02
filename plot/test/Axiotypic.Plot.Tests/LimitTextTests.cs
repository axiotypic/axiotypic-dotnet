// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks how the summary writes the limits of an axis. The labels on the axes are separate.</summary>
public partial class LimitTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const long LargeInteger = 1152921504606846976;

    [Fact]
    public void ALimitFromADoubleHasItsShortestText()
    {
        Assert.Equal("X from 1.2 to 3.", Limits(Plots.Points([1.2, 3], [0, 1])));
        Assert.Equal("X from 1.2 to 3.", Limits(OnAxis(Axis.Linear(new Range<double>(1.2, 3)))));
        Assert.Equal("X from 1.2 to 3.", Limits(Plots.Points([new NaFloat<double>(1.2), new(3)], [0, 1])));
        Assert.Equal("X from -1E+300 to 1E-300.", Limits(Plots.Points([-1e300, 1e-300], [0, 1])));
    }

    [Fact]
    public void ALimitFromAnIntegerOrADecimalKeepsEveryDigit()
    {
        const string integers = "X from 0 to 1152921504606846976.";
        Assert.Equal(integers, Limits(Plots.Points([0, LargeInteger], [0, 1])));
        Assert.Equal(integers, Limits(OnAxis(Axis.Linear(new Range<long>(0, LargeInteger)))));
        Assert.Equal("X from 0.1 to 1.0000000000000000000000000001.",
            Limits(Plots.Points([0.1m, 1.0000000000000000000000000001m], [0, 1])));

        // The same value has another text when it is a double.
        Assert.Equal("X from 0 to 1.152921504606847E+18.", Limits(Plots.Points([0, (double)LargeInteger], [0, 1])));
    }

    [Fact]
    public void ASmallerBinaryTypeCountsAsADouble()
    {
        // The float nearest to 1.2 is 1.2000000476837158203125.
        Assert.Equal("X from 1.2000000476837158 to 3.", Limits(Plots.Points([1.2f, 3f], [0, 1])));
    }

    [Fact]
    public void EachLimitKeepsTheSourceOfItsOwnValue()
    {
        var doubles = Mark.Points(Column.Copy([-1.2, 1]), Column.Copy([0, 1]));
        var integers = Mark.Points(Column.Copy([0, LargeInteger]), Column.Copy([0, 1]));
        const string expected = "X from -1.2 to 1152921504606846976.";
        Assert.Equal(expected, Limits(Panel.Create(doubles, integers)));
        Assert.Equal(expected, Limits(Panel.Create(integers, doubles)));

        // A limit that both types supply does not come only from integers, in either order.
        var same = Mark.Points(Column.Copy([0, (double)LargeInteger]), Column.Copy([0, 1]));
        Assert.Equal("X from 0 to 1.152921504606847E+18.", Limits(Panel.Create(same, integers)));
        Assert.Equal("X from 0 to 1.152921504606847E+18.", Limits(Panel.Create(integers, same)));
    }

    [Fact]
    public void ShorteningOneLimitCannotReverseOrHideTheRange()
    {
        // The double nearest to one tenth is above this decimal, but its shortest text is below it.
        var tenths = Mark.Points(Column.Copy([0.1]), Column.Copy([0]));
        var lower = Mark.Points(Column.Copy([0.100000000000000001m]), Column.Copy([1]));
        Assert.Equal("X from 0.100000000000000001 to 0.1000000000000000055511151231257827021181583404541015625.",
            Limits(Panel.Create(lower, tenths)));

        // The shortest text for 2^60 is 1.152921504606847E+18, which equals the upper limit.
        var power = Mark.Points(Column.Copy([(double)LargeInteger]), Column.Copy([0]));
        var upper = Mark.Points(Column.Copy([LargeInteger + 24]), Column.Copy([1]));
        Assert.Equal("X from 1152921504606846976 to 1152921504606847000.", Limits(Panel.Create(power, upper)));

        // These limits also round to the same double, but the shorter text keeps their order.
        var higher = Mark.Points(Column.Copy([0.10000000000000001m]), Column.Copy([1]));
        Assert.Equal("X from 0.1 to 0.10000000000000001.", Limits(Panel.Create(tenths, higher)));
    }

    [Fact]
    public void SharedAxesKeepTheSourceOfEachLimit()
    {
        var grid = Figure.Grid(
                1, 2, Plots.Points([1, LargeInteger], [0, 1]).WithoutMargins(), Plots.Points([-1.2, 1], [0, 1]).WithoutMargins())
            .WithSharedX(AxisSharing.Grid);
        Assert.Equal(["X from -1.2 to 1152921504606846976.", "X from -1.2 to 1152921504606846976."],
            LimitPattern().Matches(grid.Prepare(Token).Summary).Where(match => match.Value[0] == 'X').Select(match => match.Value));
    }

    [Fact]
    public void EqualFixedLimitsOfTwoTypesCanBeShared()
    {
        var grid = Figure.Grid(1, 2, OnAxis(Axis.Linear(new Range<int>(0, 3))), OnAxis(Axis.Linear(new Range<double>(0, 3))))
            .WithSharedX(AxisSharing.Grid);
        Assert.True(grid.TryPrepare(out _, out _));
    }

    [Fact]
    public void ADensityIsExactUnlessTheEdgesAreDoubles()
    {
        // One and four of five observations, over widths of one and three.
        Assert.Equal("Y from 0 to 4/15.", Density<int>([0, 1, 4]));
        Assert.Equal("Y from 0 to 4/15.", Density<decimal>([0, 1, 4]));
        Assert.Equal("Y from 0 to 0.26666666666666666.", Density<double>([0, 1, 4]));

        static string Density<T>(T[] edges)
            where T : notnull
        {
            var layer = Mark.Histogram<int>([0, 1, 1, 2, 4], Bins.Edges(edges), HistogramScale.Density);
            return Limits(Panel.Create(layer), 'Y');
        }
    }

    // Python calculated the expected values, by rounding exact fractions to the nearest double.
    [Theory]
    [InlineData("linear", "X from 1.08 to 1.3199999999999998.")]
    [InlineData("log", "X (log10) from 0.12 to 12.")]
    [InlineData("root", "X (square root) from 0 to 4.8.")]
    public void LimitsAroundOneDoubleAreRoundedToDoubles(string kind, string expected)
    {
        var axis = kind switch
        {
            "linear" => Axis.Linear(),
            "log" => Axis.Log10(),
            _ => Axis.SquareRoot(),
        };
        var summary = Limits(Plots.Points([1.2], [0]).WithX(axis));
        Assert.Equal(expected, summary);
        foreach (var text in LimitTexts(summary))
        {
            Assert.Equal(text, double.Parse(text, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture));
        }

        Assert.Equal("X from 1.08 to 1.32.", Limits(Plots.Points([1.2m], [0])));
    }

    [Fact]
    public void ACalculatedLimitThatNoDoubleCanShowStaysExact()
    {
        // A tenth above the largest double is out of range. Ten times below the smallest one rounds to zero.
        var large = Limits(Plots.Points([double.MaxValue], [0]));
        Assert.StartsWith("X from 1.6179238213760842E+308 to 19774", large, StringComparison.Ordinal);
        Assert.DoesNotContain("Infinity", large, StringComparison.Ordinal);
        Assert.StartsWith("X (log10) from 0.000", Limits(Plots.Points([double.Epsilon], [0]).WithX(Axis.Log10())), StringComparison.Ordinal);

        // A tenth to each side of the smallest double rounds back to it.
        var texts = LimitTexts(Limits(Plots.Points([double.Epsilon], [0])));
        Assert.NotEqual(texts[0], texts[1]);
    }

    [Fact]
    public void TheTextOfALimitReadsBackAsTheSameDouble()
    {
        const int count = 100_000;
        const int seed = 909;
        var random = new Philox(seed);
        for (var i = 0; i < count; i += 4)
        {
            var (x, y) = (NextPair(), NextPair());
            // One pair comes from the data, and the caller sets the other.
            var summary = Figure.Single(Plots.Points(x, [0, 1]).WithY(Axis.Linear(new Range<double>(y[0], y[1]))).WithoutMargins()).Prepare(Token).Summary;
            var actual = LimitTexts(summary).Select(text => double.Parse(text, CultureInfo.InvariantCulture)).ToArray();
            Assert.True(actual.AsSpan().SequenceEqual([.. x, .. y]), $"Seed {seed}, figure {i / 4}: {summary}");
        }

        double[] NextPair()
        {
            double[] pair;
            do
            {
                pair = [NextFinite(), NextFinite()];
            }
            while (pair[0] == pair[1]);

            Array.Sort(pair);
            return pair;
        }

        double NextFinite()
        {
            double value;
            do
            {
                value = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            }
            while (!double.IsFinite(value));

            return value;
        }
    }

    [Fact]
    public void TheSvgDescriptionIsTheSummary()
    {
        var figure = Figure.Single(Plots.Points([1.2], [0.1]));
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        stream.Position = 0;
        var root = XDocument.Load(stream).Root!;
        // The SVG writer appends the labels, one to a line.
        var description = root.Element(root.Name.Namespace + "desc")!.Value.Split('\n')[0];
        Assert.Equal("X from 1.08 to 1.3199999999999998. Y from 0.09000000000000001 to 0.11. layer-1 (Points), 1 row.", description);
        Assert.Equal(figure.Prepare(Token).Summary, description);
    }

    private static Panel OnAxis(Axis axis) => Plots.Points([1, 2], [0, 1]).WithX(axis);

    private static string Limits(Panel panel, char axis = 'X') =>
        LimitPattern().Matches(Figure.Single(panel.WithoutMargins()).Prepare().Summary).Single(match => match.Value[0] == axis).Value;

    private static string[] LimitTexts(string summary) =>
        [.. LimitPattern().Matches(summary).SelectMany(match => new[] { match.Groups[1].Value, match.Groups[2].Value })];

    [GeneratedRegex(@"[XY](?: \([^)]*\))? from (\S+) to (\S+)\.(?= |$)")]
    private static partial Regex LimitPattern();
}
