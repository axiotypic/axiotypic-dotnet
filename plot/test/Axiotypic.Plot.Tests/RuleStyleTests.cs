// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

public class RuleStyleTests
{
    private static readonly Axis _axis = Axis.Linear(new Range<int>(0, 10));

    [Theory]
    [InlineData(PlotTheme.Light, "#0072b2")]
    [InlineData(PlotTheme.Dark, "#64a9d0")]
    public void PointsAfterAnUntitledRuleKeepTheFirstStyle(PlotTheme theme, string firstColor)
    {
        var points = Mark.Points(Column.Copy([2, 5]), Column.Copy([3, 4]));
        var alone = Read(Panel.Create(points), theme);
        var page = Read(Panel.Create(Mark.RuleY(5), Mark.RuleX(5), points), theme);
        var drawn = Assert.Single(page.Descendants(), e => e.Name.LocalName == "g" && e.Attribute("fill") is not null);
        Assert.Equal(firstColor, drawn.Attribute("fill")!.Value);

        // Without the two rules, the page is the same as one that never had them.
        var rules = TakeRules(page);
        Assert.Equal(2, rules.Length);
        Assert.Equal(alone.ToString(), page.ToString());
        var axes = page.Descendants().First(e => e.Attribute("stroke") is not null);
        Assert.All(rules, rule =>
        {
            Assert.Equal(axes.Attribute("stroke")!.Value, rule.Attribute("stroke")!.Value);
            Assert.Null(rule.Attribute("stroke-dasharray"));
            Assert.Null(rule.Attribute("stroke-opacity"));
            Assert.Equal("2", rule.Attribute("stroke-width")!.Value);
        });
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void ASettingOfAnUntitledRuleChangesNothingElse(PlotTheme theme)
    {
        var rule = Mark.RuleY(5);
        var plain = Draw(rule);
        var ink = plain.Attribute("stroke")!.Value;
        Assert.Equal((ink, null, "2"), Look(plain));

        Assert.Equal(("#ff0000", null, "2"), Look(Draw(rule.WithColor(Colors.Red))));
        Assert.Equal((ink, "0.502", "2"), Look(Draw(rule.WithOpacity(0.5))));
        Assert.Equal((ink, null, "5"), Look(Draw(rule.WithLineWidth(5))));

        // Setting a default changes nothing, and neither does a title without text.
        Assert.Equal(plain.ToString(), Draw(rule.WithOpacity(1).WithLineWidth(2)).ToString());
        Assert.Equal(plain.ToString(), Draw(rule.WithTitle(" ")).ToString());

        static (string? Color, string? Opacity, string? Width) Look(XElement rule) =>
            (rule.Attribute("stroke")?.Value, rule.Attribute("stroke-opacity")?.Value, rule.Attribute("stroke-width")?.Value);

        // The rule comes second, where a titled layer would be dashed. The line after it is the second series.
        XElement Draw(Layer styled)
        {
            var line = Mark.Line(Column.Copy([0, 10]), Column.Copy([1, 2]));
            var (first, second) = (line.WithTitle("First"), line.WithTitle("Second"));
            var page = Read(Panel.Create(first, styled, second), theme);
            var drawn = Assert.Single(TakeRules(page));
            Assert.Null(drawn.Attribute("stroke-dasharray"));
            Assert.Equal(Read(Panel.Create(first, second), theme).ToString(), page.ToString());
            return drawn;
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light, "#0072b2", "#d55e00")]
    [InlineData(PlotTheme.Dark, "#64a9d0", "#e59d64")]
    public void ATitledRuleIsStillASeries(PlotTheme theme, string firstColor, string secondColor)
    {
        var page = Read(Panel.Create(Mark.RuleY(5).WithTitle("Target"), Mark.RuleY(6).WithTitle("Limit")), theme);
        var strokes = page.Root!.Elements().Where(e => e.Attribute("stroke") is not null).Skip(1)
            .Select(e => (e.Attribute("stroke")!.Value, e.Attribute("stroke-dasharray")?.Value));

        // The first pair is the rules, and the second is their legend.
        Assert.Equal([(firstColor, null), (secondColor, "6 4"), (firstColor, null), (secondColor, "6 4")], strokes);
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void ASharedLegendMatchesItsMarksWithUntitledRulesInEachPanel(PlotTheme theme)
    {
        // The second series has a noncolor cue of each kind: dashes, squares and a pattern.
        var first = Mark.Line(Column.Copy([0, 10]), Column.Copy([1, 2])).WithTitle("First");
        Layer[] second =
        [
            Mark.Rectangles([1], [4], [1], [8]).WithTitle("Second"),
            Mark.Line(Column.Copy([0, 10]), Column.Copy([3, 5])).WithTitle("Second"),
            Mark.Points(Column.Copy([5]), Column.Copy([4])).WithTitle("Second"),
        ];
        var plain = Write(Panel.Create([first, .. second]), Panel.Create(second));
        var page = Write(
            Panel.Create([Mark.RuleY(5), first, .. second]), Panel.Create([Mark.RuleX(5), Mark.RuleY(5), .. second]));

        // Rules without a series leave the style of every mark and sample alone.
        Assert.Equal(3, TakeRules(page).Length);
        Assert.Equal(plain.ToString(), page.ToString());

        // Two panels and one legend draw the second series with the same marker, dashes and pattern.
        var symbols = page.Descendants().Where(e => e.Name.LocalName == "use" && e.Attribute("x") is not null).ToArray();
        Assert.Equal(3, symbols.Length);
        Assert.Single(symbols.Select(e => e.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!.Value).Distinct());
        Assert.Single(symbols.Select(e => e.Parent!.Attribute("fill")!.Value).Distinct());
        // The marker divides the line of the sample in two.
        Assert.Equal(4, page.Descendants().Count(e => e.Attribute("stroke-dasharray")?.Value == "6 4"));

        // A light page has patterns in the color of its two sets of axes.
        var pattern = theme == PlotTheme.Light ? "#000000" : "#1a1f28";
        Assert.Equal(
            theme == PlotTheme.Light ? 6 : 4,
            page.Descendants().Count(e => e.Name.LocalName == "path" && e.Attribute("stroke")?.Value == pattern));

        XDocument Write(Panel left, Panel right)
        {
            var figure = Figure.Grid(1, 2, With(left), With(right)).WithSharedLegend().WithTheme(theme);
            return XDocument.Parse(SvgFile.Write(FixedTextLayout.Create(figure.Prepare()).Picture));
        }
    }

    [Fact]
    public void AnUntitledRuleTakesNoneOfTheSixStyles()
    {
        var lines = Enumerable.Range(0, 7)
            .Select(i => Mark.Line(Column.Copy([0, 10]), Column.Copy([i, i])).WithTitle($"Series {i}")).ToArray();
        Assert.Empty(Report([Mark.RuleY(5), .. lines[..6]]));

        var problem = Assert.Single(Report([Mark.RuleY(5), .. lines]));
        Assert.Equal(PlotDiagnosticCode.IndistinctSeries, problem.Code);
        Assert.Contains("'Series 6' looks like 'Series 1'", problem.Message, StringComparison.Ordinal);

        // A titled rule is a series, and uses up the first style.
        Assert.Equal(
            PlotDiagnosticCode.IndistinctSeries, Assert.Single(Report([Mark.RuleY(5).WithTitle("Target"), .. lines[..6]])).Code);

        static IEnumerable<PlotDiagnostic> Report(Layer[] layers)
        {
            var prepared = Figure.Single(With(Panel.Create(layers))).Prepare();
            Assert.NotNull(FigureLayout.Create(
                prepared, new(1200, 800), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken));
            return diagnostics;
        }
    }

    private static Panel With(Panel panel) => panel.WithX(_axis).WithY(_axis);

    private static XDocument Read(Panel panel, PlotTheme theme)
    {
        return XDocument.Parse(SvgFile.Write(FixedTextLayout.Create(Figure.Single(With(panel)).WithTheme(theme).Prepare()).Picture));
    }

    /// <summary>Removes the rules from a page, and returns them.</summary>
    private static XElement[] TakeRules(XDocument page)
    {
        // No series is black, white or red. The axes and the patterns are one unit wide, and a rule here is wider.
        var rules = page.Descendants().Where(e => e.Name.LocalName == "path"
            && e.Attribute("stroke")?.Value is "#000000" or "#ffffff" or "#ff0000"
            && e.Attribute("stroke-width")?.Value is not (null or "1")).ToArray();
        foreach (var rule in rules)
        {
            rule.Remove();
        }

        return rules;
    }
}
