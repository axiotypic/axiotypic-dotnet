// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Testing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class ExactScaleTests
{
    private const long Limit = 1L << 53;

    // What the documentation of ToValue promises.
    private const double Tolerance = 1e-9;

    private static readonly SizeD _page = new(640, 480);
    private static readonly Range<int> _ten = new(0, 10);

    [Fact]
    public void NeighborsPastTheLimitOfADoubleHaveTheirOwnPlacesAndLabels()
    {
        var layout = Layout(Panel.Create(Mark.Points(Column.Copy([Limit, Limit + 1]), Column.Copy([0, 1]))), _page);
        var panel = layout.Panels[0];

        // As doubles, the two are equal.
        Assert.Equal((double)Limit, (double)(Limit + 1));
        Assert.Equal(panel.PlotArea.Width, panel.X!.ToPosition(Limit + 1) - panel.X.ToPosition(Limit), Tolerance);
        Assert.Equal(["9007199254740992", "9007199254740993"], Labels(layout, LabelRole.XTick));
        Assert.Equal(Limit, panel.X.ToValue<long>(panel.PlotArea.X));
        Assert.Equal(Limit + 1, panel.X.ToValue<long>(panel.PlotArea.Right));
        Assert.Empty(layout.Diagnostics);
    }

    [Fact]
    public void DecimalSecondsKeepTheirMean()
    {
        decimal[] seconds = [1.0000000000000000m, 1.0000000000000001m];
        var mean = seconds.Average();
        Assert.Equal(1.00000000000000005m, mean);

        // As doubles, all three are 1.
        var layout = Layout(Plot.Points([.. seconds, mean], [0, 1, 2]), _page);
        var panel = layout.Panels[0];
        var middle = panel.PlotArea.X + (panel.PlotArea.Width / 2);

        Assert.Equal(middle, panel.X!.ToPosition(mean), Tolerance);
        Assert.Empty(layout.Diagnostics);

        // A position is a double, so it points at a value beside the mean. The difference is less than 1e-9 units on the page.
        var back = panel.X.ToValue<decimal>(panel.X.ToPosition(mean));
        Assert.InRange(back, mean - 1e-28m, mean + 1e-28m);

        var domain = new PreparedDomain(ExactNumber.FromDecimal(seconds[0]), ExactNumber.FromDecimal(seconds[1]));
        Assert.Equal(
            ["1.00000000000000000", "1.00000000000000005", "1.00000000000000010"],
            Ticks.Choose(domain, 2).Select(tick => tick.Label));
    }

    [Fact]
    public void APositionMapsBackToItsValue()
    {
        var random = new Philox(126);
        var checks = 0;
        while (checks < 2000)
        {
            // Random bits cover every exponent, so most of the domains are far wider than a double is precise. That does not matter,
            // because the values near a position are then very close on the page.
            var first = BitConverter.UInt64BitsToDouble(random.NextUInt64());
            var second = checks % 2 == 0 ? BitConverter.UInt64BitsToDouble(random.NextUInt64()) : first * (1 + random.NextDouble());
            if (!double.IsFinite(first) || !double.IsFinite(second) || first == second || Math.Abs(first) < 1e-300)
            {
                continue;
            }

            var domain = new PreparedDomain(
                ExactNumber.FromDouble(Math.Min(first, second)), ExactNumber.FromDouble(Math.Max(first, second)));
            var length = 1 + (random.NextDouble() * 99_000);
            var scale = checks % 4 < 2 ? new PlotScale(domain, 50, 50 + length) : new PlotScale(domain, 50 + length, 50);
            var position = 50 + (random.NextDouble() * length);

            var value = scale.ToValue<double>(position);

            // Half of the distance on the page to the next double.
            var half = Math.Abs(scale.ToPosition(ExactNumber.FromDouble(value))
                - scale.ToPosition(ExactNumber.FromDouble(Math.BitIncrement(value)))) / 2;
            Assert.Equal(position, scale.ToPosition(value), half + Tolerance);
            checks++;
        }
    }

    [Fact]
    public void AnIntegerIsTheNearestOneToThePosition()
    {
        var scale = Layout(Plot.Points([0, 1, 10], [0, 1, 2]), _page).Panels[0].X!;
        var unit = scale.ToPosition(1) - scale.ToPosition(0);

        Assert.All(Enumerable.Range(-2, 15), value =>
        {
            Assert.Equal(value, scale.ToValue<int>(scale.ToPosition(value)));
            Assert.Equal(value, scale.ToValue<int>(scale.ToPosition(value) + (0.499 * unit)));
            Assert.Equal(value + 1, scale.ToValue<int>(scale.ToPosition(value) + (0.501 * unit)));
        });
    }

    [Fact]
    public void EveryNumberTypeComesBack()
    {
        var scale = new PlotScale(new(ExactNumber.FromInteger(0), ExactNumber.FromInteger(16)), 0, 512);

        // A sixteenth of the axis is 32 units, so all of these are exact.
        AssertBack<sbyte>(3);
        AssertBack<byte>(3);
        AssertBack<short>(3);
        AssertBack<ushort>(3);
        AssertBack<uint>(3);
        AssertBack<ulong>(3);
        AssertBack<nint>(3);
        AssertBack<nuint>(3);
        AssertBack<Int128>(3);
        AssertBack<UInt128>(3);
        AssertBack<BigInteger>(3);
        AssertBack<NaInt<int>>(3);
        AssertBack((Half)3.5);
        AssertBack((BFloat16)3.5f);
        AssertBack(3.5f);
        AssertBack(3.5);
        AssertBack((NFloat)3.5);
        AssertBack(new NaFloat<double>(3.5));
        AssertBack(3.5m);
        AssertBack(-3.5m);
        AssertBack(0m);

        void AssertBack<T>(T value)
            where T : INumber<T>
        {
            Assert.Equal(value, scale.ToValue<T>(double.CreateChecked(value) * 32));
        }
    }

    [Fact]
    public void AValueOutsideTheTypeIsNotReturned()
    {
        var scale = new PlotScale(new(ExactNumber.FromInteger(0), ExactNumber.PowerOfTen(30)), 0, 100);

        Assert.Throws<OverflowException>(() => scale.ToValue<int>(50));
        Assert.Throws<OverflowException>(() => scale.ToValue<ulong>(-1));
        Assert.Throws<OverflowException>(() => scale.ToValue<decimal>(50));
        Assert.Throws<OverflowException>(() => scale.ToValue<Half>(50));
        Assert.Throws<ArgumentOutOfRangeException>("position", () => scale.ToValue<double>(double.NaN));
        Assert.Throws<ArgumentException>(() => scale.ToValue<char>(50));

        // One integer stands for a missing value.
        var large = new PlotScale(new(ExactNumber.FromInteger(0), ExactNumber.FromInteger(int.MaxValue)), 0, 100);
        Assert.Equal(int.MaxValue, large.ToValue<int>(100));
        Assert.Throws<OverflowException>(() => large.ToValue<NaInt<int>>(100));
    }

    [Fact]
    public void AFloatIsRoundedOnce()
    {
        // Rounded to a double first, this number becomes a tie, and the tie then goes down to 1.
        var number = ExactNumber.FromInteger(1) + ExactNumber.FromDouble(Math.ScaleB(1, -24)) + ExactNumber.FromDouble(Math.ScaleB(1, -80));
        Assert.Equal(1f, (float)number.ToDouble());

        Assert.Equal(MathF.BitIncrement(1f), NumberReader.Find<float>()!.Round(number));
    }

    [Fact]
    public void EverySmallFormatRoundsToItself()
    {
        // All values of the two formats with 16 bits, which include the smallest and the largest.
        for (var bits = 0; bits <= ushort.MaxValue; bits++)
        {
            var half = BitConverter.UInt16BitsToHalf((ushort)bits);
            if (Half.IsFinite(half))
            {
                Assert.Equal(half, NumberReader.Find<Half>()!.Round(ExactNumber.FromDouble((double)half)));
            }

            var brain = BitConverter.UInt16BitsToBFloat16((ushort)bits);
            if (BFloat16.IsFinite(brain))
            {
                Assert.Equal(brain, NumberReader.Find<BFloat16>()!.Round(ExactNumber.FromDouble((double)brain)));
            }
        }

        Assert.Equal(float.Epsilon, NumberReader.Find<float>()!.Round(ExactNumber.FromDouble(float.Epsilon)));
        Assert.Equal(float.MaxValue, NumberReader.Find<float>()!.Round(ExactNumber.FromDouble(float.MaxValue)));
    }

    [Theory]
    [InlineData("2.5", 2)]
    [InlineData("3.5", 4)]
    [InlineData("-2.5", -2)]
    [InlineData("-3.5", -4)]
    [InlineData("2.51", 3)]
    [InlineData("-2.49", -2)]
    [InlineData("0", 0)]
    public void AnIntegerIsRoundedToTheNearestWithTiesToEven(string number, int expected)
    {
        Assert.Equal(expected, ExactNumber.FromDecimal(decimal.Parse(number, CultureInfo.InvariantCulture)).ToInteger());
    }

    [Fact]
    public void ADecimalKeepsAsManyDigitsAsItCan()
    {
        Assert.All(
            [0m, 1.5m, -0.1m, decimal.MaxValue, decimal.MinValue, 0.0000000000000000000000000001m, 7.9228162514264337593543950335m],
            value => Assert.Equal(value, ExactNumber.FromDecimal(value).ToDecimal()));

        // A third has 28 digits after the point. Two thirds end in a 7.
        var third = ExactNumber.FromInteger(1) / ExactNumber.FromInteger(3);
        Assert.Equal(0.3333333333333333333333333333m, third.ToDecimal());
        Assert.Equal(-0.6666666666666666666666666667m, (ExactNumber.FromInteger(0) - third - third).ToDecimal());
        Assert.Equal("1.5", ExactNumber.FromDecimal(1.500m).ToDecimal().ToString(CultureInfo.InvariantCulture));

        // Half of the smallest unit past the largest value is a tie, and the even neighbor is too large.
        var largest = ExactNumber.FromDecimal(decimal.MaxValue);
        Assert.Throws<OverflowException>(() => (largest + ExactNumber.FromDecimal(0.5m)).ToDecimal());
        Assert.Equal(decimal.MaxValue, (largest + ExactNumber.FromDecimal(0.4m)).ToDecimal());
    }

    [Theory]
    [InlineData("0", "7.9228162514264337593543950335")]
    [InlineData("0.5", "7.9228162514264337593543950335")]
    [InlineData("2.4", "7.9228162514264337593543950335")]
    [InlineData("2.5", "7.922816251426433759354395034")]
    [InlineData("2.6", "7.922816251426433759354395034")]
    [InlineData("5", "7.922816251426433759354395034")]
    public void ADecimalIsTheNearestOneWhereTheDigitsRunOut(string pastTheLast, string expected)
    {
        // The first value is the largest with 28 decimals, because its digits fill 96 bits. The next decimal is 5 of its last digit away.
        var unit = ExactNumber.PowerOfTen(-28);
        var past = ExactNumber.FromDecimal(decimal.Parse(pastTheLast, CultureInfo.InvariantCulture));
        var number = ExactNumber.FromDecimal(7.9228162514264337593543950335m) + (past * unit);
        var nearest = decimal.Parse(expected, CultureInfo.InvariantCulture);

        Assert.Equal(nearest, number.ToDecimal());
        Assert.Equal(-nearest, (ExactNumber.FromInteger(0) - number).ToDecimal());
    }

    [Fact]
    public void APositionGivesTheNearerOfTwoNeighboringDecimals()
    {
        // No decimal is between these two.
        const decimal first = 7.9228162514264337593543950335m;
        const decimal second = 7.922816251426433759354395034m;
        var domain = new PreparedDomain(ExactNumber.FromDecimal(first), ExactNumber.FromDecimal(second));

        Assert.All([new PlotScale(domain, 0, 100), new PlotScale(domain, 100, 0)], scale =>
        {
            var (start, end) = (scale.ToPosition(first), scale.ToPosition(second));
            Assert.Equal(first, scale.ToValue<decimal>(start + ((end - start) / 4)));
            Assert.Equal(second, scale.ToValue<decimal>(end - ((end - start) / 4)));
        });
    }

    [Fact]
    public void AReversedAxisRunsFromItsLargestValue()
    {
        // As on the page of the plain layout, 8 + 6 + 9 are on the left. On the right are half of "0" and a margin, 3 + 8.
        var panel = Plot.Points([0, 1, 10], [0, 1, 5]).WithX(Axis.Linear(_ten).Reversed()).WithY(Axis.Linear().Reversed());
        var layout = Layout(panel, new(334, 240));
        var place = layout.Panels[0];

        AssertEqual(new(23, 13, 300, 200), place.PlotArea);
        Assert.Equal(323, place.X!.ToPosition(0), Tolerance);
        Assert.Equal(293, place.X.ToPosition(1), Tolerance);
        Assert.Equal(23, place.X.ToPosition(10), Tolerance);
        Assert.Equal(1, place.X.ToValue<double>(293), Tolerance);

        // Zero is now at the top.
        Assert.Equal(13, place.Y!.ToPosition(0), Tolerance);
        Assert.Equal(213, place.Y.ToPosition(5), Tolerance);

        // The ticks are painted where the scale says too. The one at 2 is at a fifth from the right.
        Assert.Contains("M263 213L263 218", SvgFile.Write(layout.Picture), StringComparison.Ordinal);

        // The labels are where the scale says, from the left and from the bottom.
        Assert.Equal(["10", "8", "6", "4", "2", "0"], Labels(layout, LabelRole.XTick));
        Assert.Equal(["5", "4", "3", "2", "1", "0"], Labels(layout, LabelRole.YTick));
        Assert.All(layout.Labels, label =>
        {
            var value = int.Parse(label.Text, CultureInfo.InvariantCulture);
            var (actual, expected) = label.Role == LabelRole.XTick
                ? (label.Box.X + (label.Box.Width / 2), place.X.ToPosition(value))
                : (label.Box.Y + (label.Box.Height / 2), place.Y.ToPosition(value));
            Assert.Equal(expected, actual, Tolerance);
        });

        Assert.Equal(
            [new(323, 13), new(293, 53), new(23, 213)],
            SvgFile.Read(layout.Picture).Points);
    }

    [Theory]
    [InlineData(62, "10 5 0")]
    [InlineData(48, "10 0")]
    public void AReversedAxisOnANarrowPageKeepsItsDirection(int width, string expected)
    {
        // The margins take 23 on the left and 3 + 8 on the right. The three labels need 28 units and the two need 14.
        var layout = Layout(Plot.Points([0, 10], [0, 5]).WithX(Axis.Linear().Reversed()), new(width, 300));

        Assert.Equal(expected, string.Join(' ', Labels(layout, LabelRole.XTick)));
        Assert.Equal(23, layout.Labels.First(label => label.Role == LabelRole.XTick).Box.X + 6, Tolerance);
    }

    [Fact]
    public void ALineIsCutTheSameWayOnReversedAxes()
    {
        var line = Plot.Line([-5.0, 5, 20], [5.0, 5, 20]);

        // It comes in at x = 0 and leaves through the corner at (10, 10).
        Assert.All([Axis.Linear(_ten), Axis.Linear(_ten).Reversed()], axis =>
        {
            var layout = Layout(line.WithX(axis).WithY(axis), new(500, 400));
            var panel = layout.Panels[0];
            var points = Assert.Single(SvgFile.Read(layout.Picture).Lines);

            Assert.Equal(
                [(0, 5), (5, 5), (10, 10)],
                points.Select(point => (Read(panel.X!, point.X), Read(panel.Y!, point.Y))));
        });

        // The file has three decimals, which is a few millionths of the axis.
        static double Read(PlotScale scale, double position)
        {
            return Math.Round(scale.ToValue<double>(position), 3) + 0.0;
        }
    }

    [Fact]
    public void ReversingAnAxisKeepsTheRestOfIt()
    {
        var axis = Axis.Linear(_ten).WithTitle("Depth");

        Assert.Equal(axis.Reversed(), Axis.Linear(_ten).Reversed().WithTitle("Depth"));
        Assert.Equal(axis.Reversed().GetHashCode(), Axis.Linear(_ten).Reversed().WithTitle("Depth").GetHashCode());
        Assert.Equal(axis.Reversed(), axis.Reversed().Reversed());
        Assert.NotEqual(axis, axis.Reversed());

        var text = TableEmitter.Write(Figure.Single(Panel.Create().WithX(axis.Reversed())).Prepare());
        Assert.Contains("x: linear from 0 to 10, reversed, \"Depth\"\n", text, StringComparison.Ordinal);
        Assert.Contains("y: linear with no limits\n", text, StringComparison.Ordinal);

        // An axis with no limits can be reversed, and still has no scale.
        Assert.Null(Layout(Panel.Create().WithX(Axis.Linear().Reversed()), _page).Panels[0].X);
    }

    [Fact]
    public void DifferentValuesAtOnePositionAreReported()
    {
        // Next to 1e20, the first three values of x are too close together. Rows 0 and 2 are equal, so row 1 is the first that
        // differs from the one before. Two rows share a y, but their values are equal.
        double[] x = [1, 2, 1, 1e20, 5e19];
        double[] y = [0, 1, 2, 3, 3];
        var layout = Layout(Panel.Create(Mark.Points(Column.Copy(x), Column.Copy(y)).WithKey("near")), _page);

        var loss = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, loss.Code);
        Assert.Equal(("panel-1", "near", "x", 1), (loss.Panel, loss.Layer, loss.Channel, loss.Row));
        Assert.Equal(
            "Rows 0 and 1 of layer 'near' have the values 1 and 2 in the x channel. The difference is too small to show on this x axis, " +
            "so they share a position.",
            loss.Message);

        // The figure is drawn all the same.
        Assert.Equal(5, SvgFile.Read(layout.Picture).Points.Length);
    }

    [Fact]
    public void EachChannelAndLayerHasOneReportOfItsLosses()
    {
        var far = Int128.CreateChecked(1e20);
        Int128[] near = [0, 1, far, far + 1, 2, -1];
        Panel panel = Panel.Create(
            Mark.Line(Column.Copy(near), Column.Copy(near)).WithKey(new string('k', 100)),
            Mark.Points(Column.Copy([0, 1]), Column.Copy([0, 1])).WithKey("points"),
            Mark.FittedLine(LinearRegression.Fit<int, double>([0, 1, 2], [0, 1, 2]) with { Slope = 1, Intercept = 0 }, new Range<int>(0, 1))
                .WithKey("fit"));

        var losses = Layout(panel, _page).Diagnostics;

        Assert.Equal(["x", "y", "x", "y", "x", "y"], losses.Select(loss => loss.Channel));
        Assert.Equal([1, 1, 1, 1, null, null], losses.Select(loss => loss.Row));
        Assert.Equal(100, losses[0].Layer!.Length);
        Assert.Equal(
            $"Rows 0 and 1 of layer '{new string('k', 64)}…' have the values 0 and 1 in the x channel. The difference is too small to show " +
            "on this x axis, so they share a position. This happens at 2 positions.",
            losses[0].Message);
        Assert.StartsWith("The two ends of layer 'fit' have the values 0 and 1 in the x channel.", losses[4].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMessageOfALossShowsValuesAsTheCallerWroteThem()
    {
        // Nothing is wrong with these data. The message says how small the difference is, and does not depend on the culture.
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            var small = Assert.Single(Layout(Plot.Points([0.5, 0.0, 1e-30, 1.0], [0, 1, 2, 3]), _page).Diagnostics);
            Assert.StartsWith("Rows 1 and 2 of layer 'layer-1' have the values 0 and 1E-30 in the x channel.", small.Message, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        // A long integer is cut.
        var large = BigInteger.Pow(10, 5000);
        BigInteger[] integers = [large, large + 1, 3 * large];
        var message = Assert.Single(Layout(Plot.Points(integers, [0, 1, 2]), _page).Diagnostics).Message;
        Assert.Contains($"the values 1{new string('0', 63)}… and 1", message, StringComparison.Ordinal);
        Assert.InRange(message.Length, 1, 400);
    }

    [Fact]
    public void APositionOutsideThePlotAreaGivesAValueOutsideTheLimits()
    {
        var plain = Layout(Plot.Points([0, 10], [0, 1]), _page).Panels[0];
        var turned = Layout(Plot.Points([0, 10], [0, 1]).WithX(Axis.Linear().Reversed()), _page).Panels[0];

        Assert.Equal(-1, plain.X!.ToValue<double>(plain.PlotArea.X - (plain.PlotArea.Width / 10)), Tolerance);
        Assert.Equal(11, plain.X.ToValue<double>(plain.PlotArea.Right + (plain.PlotArea.Width / 10)), Tolerance);
        Assert.Equal(11, turned.X!.ToValue<double>(turned.PlotArea.X - (turned.PlotArea.Width / 10)), Tolerance);
        Assert.Equal(-1, turned.X.ToValue<double>(turned.PlotArea.Right + (turned.PlotArea.Width / 10)), Tolerance);
    }

    [Fact]
    public void ConstantDataMapBothWays()
    {
        // Integers get limits one step to each side, so 5 is in the middle of 4 to 6. Decimals get a tenth of the value.
        foreach (var axis in new[] { Axis.Linear(), Axis.Linear().Reversed() })
        {
            var layout = Layout(Plot.Points([5, 5], [1.5m, 1.5m]).WithX(axis).WithY(axis), _page);
            var (panel, area) = (layout.Panels[0], layout.Panels[0].PlotArea);

            Assert.Equal(5, panel.X!.ToValue<int>(area.X + (area.Width / 2)));
            Assert.Equal(area.X + (area.Width / 2), panel.X.ToPosition(5), Tolerance);
            Assert.Equal(5, (panel.X.ToValue<int>(area.X) + panel.X.ToValue<int>(area.Right)) / 2);
            Assert.Equal(1.5m, Math.Round(panel.Y!.ToValue<decimal>(area.Y + (area.Height / 2)), 12));
            Assert.Equal(axis == Axis.Linear() ? 1.65m : 1.35m, Math.Round(panel.Y.ToValue<decimal>(area.Y), 12));

            // The two rows are equal, so nothing is lost.
            Assert.Empty(layout.Diagnostics);
        }
    }

    [Fact]
    public void ARowBetweenTwoGapsIsReported()
    {
        // Rows 0 and 2 are drawn as dots, and next to 1e20 they are too close together.
        double[] x = [0, 1, 1, 2, 1e20];
        double[] y = [0, double.NaN, 1, double.NaN, 2];

        var loss = Assert.Single(Layout(Plot.Line(x, y), _page).Diagnostics);

        Assert.Equal((PlotDiagnosticCode.PrecisionLoss, "x", 2), (loss.Code, loss.Channel, loss.Row));
    }

    [Fact]
    public void AReportNamesTheFirstRowsEvenWhenManyShareAPosition()
    {
        // A sort does not keep the order of so many equal positions. Every row but the last has its own value.
        var x = Enumerable.Range(0, 1000).Select(row => (double)row).Append(1e30).ToArray();

        var loss = Assert.Single(Layout(Plot.Points(x, x.Select((_, row) => row).ToArray()), _page).Diagnostics);

        Assert.Equal(1, loss.Row);
        Assert.StartsWith("Rows 0 and 1 of layer 'layer-1' have the values 0 and 1 in the x channel.", loss.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEdgeOfThePlotAreaHasAValueWhenTheAxisEndsAtTheLargestOne()
    {
        // No type here has a value past the end of its axis, so a share just above 1 would fail.
        var style = new TextStyle(DejaVuSans.Regular, 11.3);
        Assert.All(Enumerable.Range(0, 100), i =>
        {
            var page = new SizeD(300 + (i * 1.1), 200 + (i * 0.7));
            AssertEdges(0L, long.MaxValue, page);
            AssertEdges(long.MinValue, long.MaxValue, page);
            AssertEdges(0m, decimal.MaxValue, page);
            AssertEdges(0.0, double.MaxValue, page);
        });
        AssertEdges(0L, long.MaxValue, new(1e18, 1e18));

        void AssertEdges<T>(T smallest, T largest, SizeD page)
            where T : struct, INumber<T>
        {
            var values = Column.Copy([smallest, largest]);
            foreach (var axis in new[] { Axis.Linear(), Axis.Linear().Reversed() })
            {
                var figure = Figure.Single(Panel.Create(Mark.Points(values, values)).WithX(axis).WithY(axis));
                var panel = figure.Prepare().Layout(page, style).Panels[0];
                var (left, bottom) = axis == Axis.Linear() ? (smallest, smallest) : (largest, largest);
                var (right, top) = axis == Axis.Linear() ? (largest, largest) : (smallest, smallest);

                Assert.Equal((panel.PlotArea.X, panel.PlotArea.Right), (panel.X!.ToPosition(left), panel.X.ToPosition(right)));
                Assert.Equal((panel.PlotArea.Bottom, panel.PlotArea.Y), (panel.Y!.ToPosition(bottom), panel.Y.ToPosition(top)));
                Assert.Equal((left, right), (panel.X.ToValue<T>(panel.PlotArea.X), panel.X.ToValue<T>(panel.PlotArea.Right)));
                Assert.Equal((bottom, top), (panel.Y.ToValue<T>(panel.PlotArea.Bottom), panel.Y.ToValue<T>(panel.PlotArea.Y)));
            }
        }
    }

    [Fact]
    public void RoundingNoiseInOrdinaryDataIsReported()
    {
        // Residuals that should be zero, and p values that are very close to it.
        AssertLoss([3, 0, 5.6e-17, -2], "0 and 5.6E-17");
        AssertLoss([0.5, 1e-20, 3e-25], "1E-20 and 3E-25");

        // A running sum of 0.1 beside the same numbers from a division. Most pairs differ in the last digit.
        var sum = 0.0;
        var sums = Enumerable.Range(0, 11).Select(_ => (Sum: sum, Next: sum += 0.1).Sum).ToArray();
        var quotients = Enumerable.Range(0, 11).Select(i => i / 10.0).ToArray();
        Assert.Contains("have the values 0.30000000000000004 and 0.3 in the y channel", Losses([.. sums, .. quotients]), StringComparison.Ordinal);

        // A smooth curve with two sides that should be equal. A sine and a bell curve do the same, but their last digits depend on
        // the platform. These need only products and sums.
        var curve = Enumerable.Range(0, 201).Select(i => -5 + (0.05 * i)).Select(x => x * x).ToArray();
        Assert.StartsWith(
            "Rows 99 and 101 of layer 'layer-1' have the values 0.0024999999999999823 and 0.002500000000000071 in the y channel.",
            Losses(curve),
            StringComparison.Ordinal);

        // The file rounds positions to three decimals. Values that share a point only there are not reported.
        Assert.Empty(Layout(Plot.Points([0, 1, 2], [0, 1e-9, 1]), _page).Diagnostics);

        static void AssertLoss(double[] values, string expected)
        {
            Assert.Contains($"have the values {expected} in the y channel", Losses(values), StringComparison.Ordinal);
        }

        static string Losses(double[] values)
        {
            var loss = Assert.Single(Layout(Plot.Points(Enumerable.Range(0, values.Length).ToArray(), values), _page).Diagnostics);
            Assert.Equal(PlotDiagnosticCode.PrecisionLoss, loss.Code);
            return loss.Message;
        }
    }

    [Fact]
    public void AMissingValueStaysMissingOnAnExactAxis()
    {
        // The hidden values would widen the limits, or share a position with a value that is drawn.
        bool[] present = [true, false, true, false, true];
        long[] hidden = [Limit, Limit, Limit + 1, long.MaxValue, Limit + 2];
        Column<long>[] columns =
        [
            Column.Copy(hidden, present),
            Column.FromNullable<long>([Limit, null, Limit + 1, null, Limit + 2]),
        ];

        Assert.All(columns, column =>
        {
            var line = Mark.Line(column, Column.Copy([0, 1, 2, 3, 4]));
            var figure = Figure.Single(Panel.Create(line).WithX(Axis.Linear().Reversed())).Prepare();
            var layout = Layout(Panel.Create(line).WithX(Axis.Linear().Reversed()), _page);
            var (x, area) = (layout.Panels[0].X!, layout.Panels[0].PlotArea);

            Assert.Contains("x: linear from 9007199254740992 to 9007199254740994, reversed\n", TableEmitter.Write(figure), StringComparison.Ordinal);
            Assert.Contains(
                "x (Int64): 9007199254740992, missing, 9007199254740993, missing, 9007199254740994\n",
                TableEmitter.Write(figure),
                StringComparison.Ordinal);
            Assert.Equal((Limit + 2, Limit), (x.ToValue<long>(area.X), x.ToValue<long>(area.Right)));

            // Each row is alone between two gaps, so each is a dot with its own place.
            Assert.Equal(
                [area.Right, area.X + (area.Width / 2), area.X],
                SvgFile.Read(layout.Picture).Lines.Select(dot => dot[0].X),
                (a, b) => Math.Abs(a - b) < 0.001);
            Assert.Empty(layout.Diagnostics);
        });
    }

    [Fact]
    public void ALossIsOnlyReportedBetweenValuesThatArePresent()
    {
        var y = Column.Copy([0, 1, 2, 3]);

        // Row 1 is hidden, so row 2 is the first that shares the position of row 0.
        var x = Column.Copy([0.0, 1e-30, 2e-30, 1], [true, false, true, true]);
        var loss = Assert.Single(Layout(Panel.Create(Mark.Points(x, y)), _page).Diagnostics);
        Assert.Equal(2, loss.Row);
        Assert.StartsWith("Rows 0 and 2 of layer 'layer-1' have the values 0 and 2E-30", loss.Message, StringComparison.Ordinal);

        Assert.Empty(Layout(Panel.Create(Mark.Points(Column.FromNullable<double>([0, null, null, 1]), y)), _page).Diagnostics);
    }

    [Fact]
    public void ValuesAreComparedExactlyInEveryForm()
    {
        // Between 0 and 10^20, each of these pairs shares a position. The pairs have a count of 10^-12, too many decimals for one,
        // and a double beside a number that no double is equal to.
        AssertLoss(1.000000000001m, 1.000000000002m, 100_000_000_000_000_000_000m);
        AssertLoss(1.0000000000001m, 1.0000000000002m, 100_000_000_000_000_000_000m);
        AssertLoss((Int128)Limit, Limit + 1, Int128.CreateChecked(1e36));
        AssertLoss((BigInteger)Limit, Limit + 1, BigInteger.Pow(10, 36));

        // Equal values are not a loss, whatever their decimals.
        Assert.Empty(Layout(Plot.Points([1.50m, 1.5m, 1.5000000000000m, 2], [0, 1, 2, 3]), _page).Diagnostics);

        static void AssertLoss<T>(T first, T second, T largest)
            where T : struct, INumber<T>
        {
            var loss = Assert.Single(Layout(Plot.Points([T.Zero, first, first, second, largest], [0, 1, 2, 3, 4]), _page).Diagnostics);
            Assert.Contains(
                string.Create(CultureInfo.InvariantCulture, $"have the values 0 and {first} in"), loss.Message, StringComparison.Ordinal);

            // Without the zero, only the pair is left.
            loss = Assert.Single(Layout(
                Plot.Points([first, first, second], [1, 2, 3]).WithX(MakeAxis(largest)), _page).Diagnostics);
            Assert.Equal(2, loss.Row);
        }

        static Axis MakeAxis<T>(T largest)
            where T : struct, INumber<T>
        {
            return largest switch
            {
                decimal number => Axis.Linear(new Range<decimal>(0, number)),
                Int128 number => Axis.Linear(new Range<Int128>(0, number)),
                _ => Axis.Linear(new Range<double>(0, double.CreateChecked(largest))),
            };
        }
    }

    [Fact]
    public void ManyEqualValuesNeedNoExactArithmetic()
    {
        // Every row of y has one position, so each value is compared with the first.
        const int count = 10_000;
        var x = Enumerable.Range(0, count).ToArray();
        AssertSmall(Plot.Points(x, Enumerable.Repeat(0.1, count).ToArray()).WithY(Axis.Linear(_ten)));
        AssertSmall(Plot.Points(x, Enumerable.Repeat(0.1m, count).ToArray()).WithY(Axis.Linear(_ten)));
        AssertSmall(Plot.Line(x, Enumerable.Repeat(Limit + 1, count).ToArray()));

        static void AssertSmall(Panel panel)
        {
            var prepared = Figure.Single(panel).Prepare();
            var allocated = AllocationCounter.Allocated(() => FigureLayout.Create(prepared, _page, new FixedTextMeasurer(), out _)!);

            Assert.InRange(allocated, 0, 100 * count);
        }
    }

    [Fact]
    public void ARowThatIsNotDrawnLosesNothing()
    {
        // The two values outside the limits would share a position. So would the first and the last, but one has no y.
        double[] x = [0, 5, 10, 1e30, 1e30 + 1e15, 1e-30];
        double[] y = [0, 1, 2, 3, 4, double.NaN];

        Assert.Empty(Layout(Plot.Points(x, y).WithX(Axis.Linear(_ten)), _page).Diagnostics);
        Assert.Empty(Layout(Plot.Line(x, y).WithX(Axis.Linear(_ten)), _page).Diagnostics);

        // These two have too many decimals for a short form, so nothing works out where they would be.
        decimal[] outside = [5, 20.0000000000001m, 21.0000000000001m];
        Assert.Empty(Layout(Plot.Line(outside, [0, 1, 2]).WithX(Axis.Linear(_ten)), _page).Diagnostics);
    }

    [Fact]
    public void EachChannelFindsItsOwnRows()
    {
        // The order of x is not the order of the rows, and x has a loss of its own.
        double[] x = [1e20, 3, 5e19, 2];
        double[] y = [1e20, 0, 5e19, 1];

        var losses = Layout(Plot.Points(x, y), _page).Diagnostics;

        Assert.Equal([("x", 3), ("y", 3)], losses.Select(loss => (loss.Channel, loss.Row)));
        Assert.Contains("the values 3 and 2 in the x channel", losses[0].Message, StringComparison.Ordinal);
        Assert.Contains("the values 0 and 1 in the y channel", losses[1].Message, StringComparison.Ordinal);
    }

    private static PlotLayout Layout(Panel panel, SizeD size)
    {
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), size, new FixedTextMeasurer(), out var diagnostics);
        Assert.NotNull(layout);
        Assert.Equal(diagnostics, layout.Diagnostics);
        return layout;
    }

    private static ImmutableArray<string> Labels(PlotLayout layout, LabelRole role)
    {
        return [.. layout.Labels.Where(label => label.Role == role).Select(label => label.Text)];
    }

    private static void AssertEqual(RectD expected, RectD actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Width, actual.Width, Tolerance);
        Assert.Equal(expected.Height, actual.Height, Tolerance);
    }
}
