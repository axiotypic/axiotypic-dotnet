// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class TitleTests
{
    private const string LongTitle =
        "Median time to complete each stage of the tutoring program, by region and by year of entry for all pupils seen";

    private const double Tolerance = 1e-9;

    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    // Each character is 6 units wide, and a line is 10 units high.
    private static readonly FixedTextMeasurer _text = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("aaaa bbb cc", 66, "aaaa bbb cc")]
    [InlineData("aaaa bbb cc", 65, "aaaa|bbb cc")]
    [InlineData("aaaa bbb cc", 36, "aaaa|bbb cc")]
    [InlineData("aaaa bbb cc", 35, "aaaa|bbb|cc")]
    [InlineData("aaaa bbb cc", 24, "aaaa|bbb|cc")]
    [InlineData("  aaaa   bbb  ", 30, "aaaa|bbb")]
    [InlineData("a b   cccccc d e", 60, "a b|cccccc d e")]
    [InlineData("aaaa   ", 24, "aaaa")]
    [InlineData("a  b  c", 6, "a|b|c")]
    [InlineData("  a                  b                  c  ", 6, "a|b|c")]
    [InlineData("a                  b c", 18, "a|b c")]
    [InlineData("aaaa\u00A0bbb cc", 48, "aaaa\u00A0bbb|cc")]
    [InlineData("aaaa \u0301bbb cc", 54, "aaaa \u0301bbb|cc")]
    public void ATitleBreaksOnlyAtSpacesAndOnlyWhenItMust(string title, double room, string expected)
    {
        var lines = TitleLines.Break(title, room, _text);

        Assert.Equal(expected?.Split('|'), lines.Lines);
        Assert.True(lines.Fits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLinesAreAsFewAndAsShortAsAnyBreaksAllow(bool someLinesFail)
    {
        // A line of digits alone cannot be drawn if someLinesFail is set, as with a font feature that needs a letter beside it.
        var text = new CountingMeasurer(line => someLinesFail && !line.Contains('x', StringComparison.Ordinal));
        var random = new Philox(11);
        var (broken, spaced, refused) = (0, 0, 0);
        for (var i = 0; i < 4000; i++)
        {
            var title = "x";
            for (var word = random.NextInt32(8); word > 0; word--)
            {
                // Some gaps are wide enough to put a title that fits far above any limit on its whole length.
                title += new string(' ', random.NextInt32(5) == 0 ? 1 + random.NextInt32(60) : 1);
                title += new string(random.NextInt32(3) == 0 ? '1' : 'x', 1 + random.NextInt32(9));
            }

            title += new string(' ', random.NextInt32(4) == 0 ? random.NextInt32(80) : 0);
            var room = 6.0 * (1 + random.NextInt32(40));
            var lines = TitleLines.Break(title, room, text);

            // Try every place for zero, one and two breaks. The title itself can keep the spaces after it.
            var shortest = Enumerable.Range(1, 3).Select(count => Shortest(title.TrimEnd(), count)).ToArray();
            var expected = Array.FindIndex(shortest, length => length <= room) + 1;
            Assert.Equal(expected > 0, lines.Fits);
            if (expected > 0)
            {
                Assert.Equal(expected, lines.Lines.Length);
                Assert.Equal(title.Replace(" ", "", StringComparison.Ordinal), string.Concat(lines.Lines).Replace(" ", "", StringComparison.Ordinal));
                Assert.Equal(shortest[expected - 1], lines.Lines.Max(line => line.TrimEnd().Length * 6.0));
                Assert.All(lines.Lines, line => Assert.True(double.IsFinite(text.MeasureDrawable(line))));
                broken += expected > 1 ? 1 : 0;
                spaced += title.Length * 6 > 6 * room ? 1 : 0;
            }
            else
            {
                Assert.Equal([title], lines.Lines);
                Assert.True(lines.Need > room);
                refused++;
            }
        }

        Assert.All([broken, spaced, refused], count => Assert.True(count > 100, $"Only {count} titles."));

        double Shortest(string rest, int count)
        {
            if (count == 1)
            {
                return text.MeasureDrawable(rest);
            }

            var best = double.PositiveInfinity;
            for (var i = 1; i < rest.Length; i++)
            {
                if (rest[i] == ' ' && rest[i - 1] != ' ')
                {
                    best = Math.Min(best, Math.Max(text.MeasureDrawable(rest[..i]), Shortest(rest[i..].TrimStart(), count - 1)));
                }
            }

            return best;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachLineCanBeDrawnOnItsOwn(bool grid)
    {
        // The font has the Serbian forms only for Cyrillic, so it cannot set the year on a line of its own with this feature.
        var style = new TextStyle(DejaVuSans.Regular, 12) { Language = "sr", Features = [new("locl")] };
        var figure = (grid ? Figure.Grid(2, 1, Panel.Create(), Panel.Create()) : Figure.Single(Panel.Create())).WithTitle("Од маја 2026");
        var prepared = figure.Prepare(Token);
        var layout = prepared.Layout(new(80, 200), style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(["Од", "маја 2026"], Texts(layout, LabelRole.FigureTitle));

        // With 60 units of room, only the three words on their own are short enough.
        Assert.False(prepared.TryLayout(new(76, 200), style, CultureInfo.InvariantCulture, out _, out var faults));
        var fault = Assert.Single(faults);
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code);
        Assert.Contains("'Од маја 2026', needs 62 units of width on 2 lines", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SpacesAfterATitleTakeNoRoom()
    {
        var figure = Figure.Single(Panel.Create().WithX(Axis.Linear().WithTitle("Year".PadRight(80))));
        var layout = figure.Prepare(Token).Layout(new(65, 200), _style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(["Year"], Texts(layout, LabelRole.XTitle));
    }

    [Fact]
    public void ATitleThatIsFarTooLongIsNotMeasuredInParts()
    {
        var text = new CountingMeasurer();
        var lines = TitleLines.Break(string.Concat(Enumerable.Repeat("word ", 100_000)), 600, text);

        // Once as it is, and once without the spaces that breaks can remove.
        Assert.False(lines.Fits);
        Assert.Equal(2, text.Calls);
    }

    [Fact]
    public void EachLineOfEachTitleHasItsOwnPlace()
    {
        // The rows leave 184 − 24 = 160 units, or 26 characters, for the x title, and 104 − 24 = 80, or 13 characters, for the y title.
        var figure = Figure.Single(
                Plots.Line([0, 10], [0, 5])
                    .WithX(Axis.Linear(new Range<int>(0, 10)).WithTitle("Weeks since the first session"))
                    .WithY(Axis.Linear(new Range<int>(0, 5)).WithTitle("Points scored")))
            .WithTitle("Points by week for each of the pupils");
        var layout = Layout(figure, new(200, 120));

        // Three titles take 24, 14 or 24 units. One digit and its tick take 6 + 9 on the left, and half of "10" takes 6 on the right.
        var area = layout.Panels[0].PlotArea;
        Assert.Equal(8 + 24, area.Y, Tolerance);
        Assert.Equal(120 - 8 - 24 - 10 - 9, area.Bottom, Tolerance);
        Assert.Equal(["Points by week for", "each of the pupils"], Texts(layout, LabelRole.FigureTitle));
        Assert.Equal(["Weeks since the", "first session"], Texts(layout, LabelRole.XTitle));

        // The y title is 78 units long, so it fits on one line.
        Assert.Equal(["Points scored"], Texts(layout, LabelRole.YTitle));
        var center = area.X + (area.Width / 2);
        AssertPlace(layout, "Points by week for", new(center - 54, 8, 108, 10), new(center - 54, 16));
        AssertPlace(layout, "each of the pupils", new(center - 54, 18, 108, 10), new(center - 54, 26));
        AssertPlace(layout, "Weeks since the", new(center - 45, 92, 90, 10), new(center - 45, 100));
        AssertPlace(layout, "first session", new(center - 39, 102, 78, 10), new(center - 39, 110));

        // On a page that is ten units lower, the y title needs a second line. That line is to the right of the first.
        var lower = Layout(figure, new(200, 110));
        Assert.Equal(["Points", "scored"], Texts(lower, LabelRole.YTitle));
        Assert.Equal(area.X + 10, lower.Panels[0].PlotArea.X, Tolerance);

        // The plot area is only 27 units high, so the lines start where the title of the figure ends instead of 4.5 units above.
        AssertPlace(lower, "Points", new(8, 32, 10, 36), new(16, 68));
        AssertPlace(lower, "scored", new(18, 32, 10, 36), new(26, 68));
        CheckLabels(lower, new(200, 110));
    }

    [Fact]
    public void ATitleOf110CharactersFitsTheDefaultPageAndKeepsItsTextInTheFile()
    {
        Assert.Equal(110, LongTitle.Length);
        var panel = Plots.Line([0, 1, 2], [3, 5, 4]);
        var figure = Figure.Single(panel.WithX(Axis.Linear().WithTitle(LongTitle)).WithY(Axis.Linear().WithTitle(LongTitle))).WithTitle(LongTitle);
        var prepared = figure.Prepare(Token);
        var layout = prepared.Layout(new(640, 480), _style, CultureInfo.InvariantCulture, Token);

        Assert.All([LabelRole.FigureTitle, LabelRole.XTitle, LabelRole.YTitle], role =>
        {
            Assert.Equal(2, Texts(layout, role).Count());
            Assert.Equal(LongTitle, string.Join(' ', Texts(layout, role)));
        });
        CheckLabels(layout, new(640, 480));
        Assert.Contains($"{LongTitle} from ", prepared.Summary, StringComparison.Ordinal);
        using var stream = new MemoryStream(Write(layout));
        Assert.Equal(LongTitle, Assert.Single(XDocument.Load(stream).Root!.Elements(), node => node.Name.LocalName == "title").Value);
    }

    [Fact]
    public void ATitleThatStillDoesNotFitIsNamedWithItsNeed()
    {
        // The words are 60, 30 and 24 units long. The page leaves 59 for the title of the figure.
        var figure = Figure.Single(Plots.Line([0, 10], [0, 5])).WithTitle("Attendance daily rate");
        Assert.NotNull(FigureLayout.Create(figure.Prepare(Token), new(76, 200), _text, out _, Token));
        const string message =
            "The title of the figure, 'Attendance daily rate', needs 60 units of width on 3 lines, but the page of 75 by 200 leaves 59. " +
            "Use a larger page or smaller text.";
        Assert.Equal(message, Assert.Single(Fail(figure, new(75, 200))).Message);

        // A grid gives the same message.
        var blank = Panel.Create();
        var grid = Figure.Grid(2, 1, blank, blank).WithTitle("Attendance daily rate");
        Assert.NotNull(FigureLayout.Create(grid.Prepare(Token), new(76, 200), _text, out _, Token));
        Assert.Equal(message, Assert.Single(Fail(grid, new(75, 200))).Message);

        // A name for a column still says how to replace it.
        var values = Column.FromSeries(new DataFrames.Series<int>([0, 10]).WithName("Attendance daily rate"));
        var fault = Assert.Single(Fail(Figure.Single(Plots.Line(values, values).WithY(Axis.Linear().WithTitle(""))), new(75, 200)));
        Assert.Equal("x", fault.Channel);
        Assert.Contains("needs 60 units of width on 3 lines", fault.Message, StringComparison.Ordinal);
        Assert.EndsWith("or hide it with an empty title.", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALargerPageIsNeverRefusedAndNoLabelsOverlap()
    {
        var panel = Panel.Create(Mark.Line(Column.Copy([0, 10]), Column.Copy([0, 5])).WithTitle("Pupils"));
        var prepared = Figure.Single(
                panel.WithX(Axis.Linear().WithTitle("Weeks since the first session of all")).WithY(Axis.Linear().WithTitle("Points scored in the test")))
            .WithTitle("Points by week for each of the pupils in the program").Prepare(Token);
        var before = new bool[80];
        var lines = new HashSet<(int Figure, int X, int Y)>();
        for (var width = 40; width <= 400; width += 5)
        {
            var fits = false;
            for (var i = 0; i < before.Length; i++)
            {
                var page = new SizeD(width, 40 + (5 * i));
                var layout = FigureLayout.Create(prepared, page, _text, out _, Token);
                Assert.False(layout is null && (fits || before[i]), $"A page of {page} is refused, but a smaller one is not.");
                before[i] = fits = layout is not null;
                if (layout is not null)
                {
                    CheckLabels(layout, page);
                    lines.Add((Count(layout, LabelRole.FigureTitle), Count(layout, LabelRole.XTitle), Count(layout, LabelRole.YTitle)));
                }
            }
        }

        // The pages cover one to three lines of every title.
        Assert.All([lines.Select(item => item.Figure), lines.Select(item => item.X), lines.Select(item => item.Y)],
            counts => Assert.Equal([1, 2, 3], counts.Distinct().Order()));

        static int Count(PlotLayout layout, LabelRole role) => layout.Labels.Count(label => label.Role == role);
    }

    [Fact]
    public void SharedAxesStayAlignedWhenOnlySomeTitlesBreak()
    {
        var line = Plots.Line([0, 1, 2], [3, 5, 4]);
        var brief = line.WithX(Axis.Linear().WithTitle("Week")).WithY(Axis.Linear().WithTitle("Score"));
        var full = line.WithX(Axis.Linear().WithTitle("Time since the first session of the program, in weeks"))
            .WithY(Axis.Linear().WithTitle("Score on the reading test, on the national scale, points"));
        var figure = Figure.Grid(2, 2, brief, full, full, brief).WithTitle(LongTitle);
        var page = new SizeD(640, 480);

        var separate = figure.Prepare(Token).Layout(page, _style, CultureInfo.InvariantCulture, Token);
        Assert.NotEqual(separate.Panels[0].PlotArea.Width, separate.Panels[1].PlotArea.Width);
        CheckLabels(separate, page);

        var layout = figure.WithSharedX().WithSharedY().Prepare(Token).Layout(page, _style, CultureInfo.InvariantCulture, Token);
        CheckLabels(layout, page);
        Assert.Equal(2, Texts(layout, LabelRole.FigureTitle).Count());
        Assert.Equal(6, Texts(layout, LabelRole.XTitle).Count());
        Assert.Equal(6, Texts(layout, LabelRole.YTitle).Count());
        var first = Local(layout.Panels[0]);
        Assert.All(layout.Panels, panel =>
        {
            var area = Local(panel);
            Assert.Equal(first.X, area.X, Tolerance);
            Assert.Equal(first.Y, area.Y, Tolerance);
            Assert.Equal(first.Width, area.Width, Tolerance);
            Assert.Equal(first.Height, area.Height, Tolerance);
        });

        static RectD Local(PanelLayout panel) =>
            new(panel.PlotArea.X - panel.Bounds.X, panel.PlotArea.Y - panel.Bounds.Y, panel.PlotArea.Width, panel.PlotArea.Height);
    }

    [Fact]
    public void TitlesThatFitKeepTheBytesFromBeforeTheyCouldBreak()
    {
        // The version that kept every title on one line wrote these files.
        var line = Panel.Create(Mark.Line(Column.Copy([0, 1, 2]), Column.Copy([3, 5, 4])).WithTitle("Pupils"))
            .WithX(Axis.Linear().WithTitle("Time since the first session"))
            .WithY(Axis.Linear().WithTitle("Score on the reading test"));
        const string title = "Median time to complete each stage of the tutoring program, by region and by year of entry";
        Assert.Equal("22E94237A56B4C5CF2FADB8BD3CE7E615335CA6CDF3E99A37D26C6E60B334B62", Digest(Figure.Single(line).WithTitle(title)));
        Assert.Equal("B2414F8DF65D54638608DC638AD16AEC0D9E1748FF165F3E0FF55521EDB6F0FC",
            Digest(Figure.Grid(1, 2, line, line).WithSharedY().WithSharedLegend().WithTitle(title)));

        static string Digest(Figure figure) =>
            Convert.ToHexString(SHA256.HashData(Write(figure.Prepare().Layout(new(640, 480), _style, CultureInfo.InvariantCulture, Token))));
    }

    [Fact]
    public void BothLanguagesBreakTheSameTitles()
    {
        var csharp = Figure.Single(
                Plots.Line([1, 2, 3], [2, 5, 3]).WithX(Axis.Linear().WithTitle(LongTitle)).WithY(Axis.Linear().WithTitle(LongTitle)))
            .WithTitle(LongTitle);
        var axis = FSharp.Axis.withTitle(LongTitle, FSharp.Axis.linear);
        var panel = FSharp.Panel.withY(axis, FSharp.Panel.withX(axis, FSharp.Plots.line([1, 2, 3], [2, 5, 3])));
        var fsharp = FSharp.Figure.withTitle(LongTitle, FSharp.Figure.single(panel));

        Assert.Equal(csharp, fsharp);
        var (first, second) = (csharp.Prepare(Token), fsharp.Prepare(Token));
        Assert.Equal(first.Summary, second.Summary);
        Assert.Equal(
            Write(first.Layout(new(640, 480), _style, CultureInfo.InvariantCulture, Token)),
            Write(second.Layout(new(640, 480), _style, CultureInfo.InvariantCulture, Token)));
    }

    private static PlotLayout Layout(Figure figure, SizeD size)
    {
        var layout = FigureLayout.Create(figure.Prepare(), size, _text, out var faults, Token);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static ImmutableArray<PlotDiagnostic> Fail(Figure figure, SizeD size)
    {
        Assert.Null(FigureLayout.Create(figure.Prepare(), size, _text, out var faults, Token));
        Assert.All(faults, fault => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code));
        return faults;
    }

    private static IEnumerable<string> Texts(PlotLayout layout, LabelRole role) =>
        layout.Labels.Where(label => label.Role == role).Select(label => label.Text);

    private static byte[] Write(PlotLayout layout)
    {
        using var stream = new MemoryStream();
        layout.WriteSvg(stream);
        return stream.ToArray();
    }

    private static void AssertPlace(PlotLayout layout, string text, RectD box, PointD baseline)
    {
        var label = Assert.Single(layout.Labels, label => label.Text == text);
        Assert.Equal(box.X, label.Box.X, Tolerance);
        Assert.Equal(box.Y, label.Box.Y, Tolerance);
        Assert.Equal(box.Width, label.Box.Width, Tolerance);
        Assert.Equal(box.Height, label.Box.Height, Tolerance);
        Assert.Equal(baseline.X, label.Baseline.X, Tolerance);
        Assert.Equal(baseline.Y, label.Baseline.Y, Tolerance);
    }

    /// <summary>Checks that every label is on the page and that no two of them overlap each other or a plot area.</summary>
    private static void CheckLabels(PlotLayout layout, SizeD page)
    {
        var boxes = layout.Labels.Select(label => label.Box).Concat(layout.Panels.Select(panel => panel.PlotArea)).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(box.X >= 0 && box.Y >= 0 && box.Right <= page.Width && box.Bottom <= page.Height);
            foreach (var other in boxes.AsSpan(0, i))
            {
                var width = Math.Min(box.Right, other.Right) - Math.Max(box.X, other.X);
                var height = Math.Min(box.Bottom, other.Bottom) - Math.Max(box.Y, other.Y);
                Assert.False(width > 0.001 && height > 0.001, $"{box} and {other} overlap on a page of {page}.");
            }
        }
    }

    private sealed class CountingMeasurer(Predicate<string>? fails = null) : TextMeasurer
    {
        public int Calls { get; private set; }

        public override double Ascent => 8;

        public override double Descent => 2;

        public override double Measure(string text)
        {
            Calls++;
            return fails?.Invoke(text) == true ? 0 : text.Length * 6;
        }

        public override double MeasureDrawable(string text)
        {
            var length = Measure(text);
            return length == 0 ? double.PositiveInfinity : length;
        }
    }
}
