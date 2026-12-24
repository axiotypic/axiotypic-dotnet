// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Plot.Svg;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class PlotSvgTests
{
    private static readonly SizeD _page = new(500.7, 333.3);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 11.3);

    [Fact]
    public void TheFitWithNoStyleMatchesItsFile()
    {
        // CI runs this on each platform, with and without SIMD, so it also checks that they all write the same bytes.
        AssertFile("fitted-line", stream => PlotSvg.Write(Fit(), stream));
    }

    [Fact]
    public void ADecimalCommaAndAccentsMatchTheirFile()
    {
        // The sizes are not round, so each position is rounded.
        AssertFile("decimal-comma", stream => PlotSvg.Write(Temperature(), stream, _page, _style));
    }

    [Fact]
    public void ThreadsAndTheCurrentCultureDoNotChangeTheFile()
    {
        var expected = Write(stream => PlotSvg.Write(Temperature(), stream, _page, _style));
        var culture = Comma();
        culture.NumberFormat.NumberDecimalSeparator = ";";

        Parallel.For(0, 32, _ =>
        {
            var before = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = culture;
            try
            {
                Assert.Equal(expected, Write(stream => PlotSvg.Write(Temperature(), stream, _page, _style)));
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        });
    }

    [Fact]
    public void EveryCallGivesTheSameFile()
    {
        var panel = Fit().Panels[0];
        var figure = Figure.Single(panel);
        var expected = Write(stream => PlotSvg.Write(figure, stream));

        // The page and the style that the documentation gives.
        var size = new SizeD(640, 480);
        var style = new TextStyle(DejaVuSans.Regular, 12);
        Assert.Equal(expected, Write(stream => PlotSvg.Write(panel, stream)));
        Assert.Equal(expected, Write(stream => PlotSvg.Write(panel, stream, size, style)));
        Assert.Equal(expected, Write(stream => PlotSvg.Write(figure, stream, size, style)));
        Assert.Equal(expected, SvgFile.Write(figure.Prepare().Layout(size, style).Picture));
    }

    [Fact]
    public void TheStreamStaysOpenAndKeepsWhatItHad()
    {
        using var stream = new MemoryStream();
        stream.WriteByte(1);

        PlotSvg.Write(Fit(), stream);

        Assert.True(stream.CanWrite);
        Assert.Equal([1, (byte)'<'], stream.ToArray()[..2]);
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    public void AFigureThatCannotBeDrawnWritesNothing()
    {
        // Typography declines this separator, which some Arabic cultures use.
        var declined = Comma();
        declined.NumberFormat.NumberDecimalSeparator = "\u066B";
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var size = new SizeD(640, 480);

        AssertCode(PlotDiagnosticCode.UnsupportedLabel, stream => PlotSvg.Write(Fit().WithTitle("\u05D0"), stream));
        AssertCode(PlotDiagnosticCode.UnsupportedLabel, stream => PlotSvg.Write(Temperature().WithCulture(declined), stream, size, style));
        AssertCode(PlotDiagnosticCode.UnsupportedLabel, stream => PlotSvg.Write(Panel.Create().WithX(Axis.Linear().WithTitle("\u0661")), stream));
        AssertCode(PlotDiagnosticCode.NotEnoughSpace, stream => PlotSvg.Write(Fit(), stream, new(30, 30), style));
        AssertCode(PlotDiagnosticCode.InvalidData, stream => PlotSvg.Write(Plot.Points([1], [double.PositiveInfinity]), stream));
        AssertNothing<ArgumentException>(stream => PlotSvg.Write(Fit(), stream, size, new(DejaVuSans.Regular, 1e160)));
        AssertNothing<OverflowException>(stream => PlotSvg.Write(Fit(), stream, new(double.MaxValue, double.MaxValue), style));

        static void AssertCode(PlotDiagnosticCode code, Action<Stream> write)
        {
            Assert.All(AssertNothing<PlotException>(write).Diagnostics, item => Assert.Equal(code, item.Code));
        }

        static T AssertNothing<T>(Action<Stream> write)
            where T : Exception
        {
            using var stream = new MemoryStream();
            var exception = Assert.Throws<T>(() => write(stream));
            Assert.Equal(0, stream.Length);
            Assert.True(stream.CanWrite);
            return exception;
        }
    }

    [Fact]
    public void AMissingArgumentIsRejected()
    {
        var size = new SizeD(640, 480);

        Assert.Throws<ArgumentNullException>("panel", () => PlotSvg.Write((Panel)null!, Stream.Null));
        Assert.Throws<ArgumentNullException>("panel", () => PlotSvg.Write((Panel)null!, Stream.Null, size, _style));
        Assert.Throws<ArgumentNullException>("figure", () => PlotSvg.Write((Figure)null!, Stream.Null));
        Assert.Throws<ArgumentNullException>("figure", () => PlotSvg.Write((Figure)null!, Stream.Null, size, _style));
        Assert.Throws<ArgumentNullException>("stream", () => PlotSvg.Write(Fit(), null!));
        Assert.Throws<ArgumentNullException>("stream", () => PlotSvg.Write(Fit().Panels[0], null!));
        Assert.Throws<ArgumentNullException>("style", () => PlotSvg.Write(Fit(), Stream.Null, size, null!));
    }

    private static Figure Fit()
    {
        int[] x = [0, 1, 10];
        double[] y = [10, -7, 22];
        var domain = new Range<int>(0, 10);
        var panel = Plot.Points(x, y)
            .Add(Mark.FittedLine(LinearRegression.Fit(x, y), domain).WithTitle("Least squares"))
            .WithX(Axis.Linear(domain).WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));
        return Figure.Single(panel).WithTitle("Response by dose");
    }

    private static Figure Temperature()
    {
        var panel = Plot.Line([0, 6, 12, 18, 24], [-0.23, -0.7, 0.03, 0.5, -0.23])
            .WithX(Axis.Linear().WithTitle("Heure de la journ\u00E9e"))
            .WithY(Axis.Linear().WithTitle("Temp\u00E9rature (\u00B0C)"));
        return Figure.Single(panel).WithTitle("Relev\u00E9 d\u2019ao\u00FBt \u00E0 la for\u00EAt").WithCulture(Comma());
    }

    private static CultureInfo Comma()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "\u2212";
        return culture;
    }

    private static void AssertFile(string name, Action<Stream> write)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ExpectedSvg", $"{name}.svg");

        // A checkout on Windows can end each line with a carriage return. The library never writes one.
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), Write(write));
    }

    private static string Write(Action<Stream> write)
    {
        using var stream = new MemoryStream();
        write(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
