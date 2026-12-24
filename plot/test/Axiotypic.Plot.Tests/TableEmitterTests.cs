// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Reflection;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class TableEmitterTests
{
    private static readonly int[] _x = [0, 1, 10];
    private static readonly double[] _y = [10, -7, 22];
    private static readonly Range<int> _domain = new(0, 10);

    [Fact]
    public void TheFitMatchesItsExpectedText()
    {
        var panel = Plot.Points(_x, _y)
            .Add(Mark.FittedLine(LinearRegression.Fit(_x, _y), _domain).WithTitle("Least squares"))
            .WithX(Axis.Linear(_domain).WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));

        AssertText("fitted-line", Figure.Single(panel).WithTitle("Response by dose"));
    }

    [Fact]
    public void TheSameFitFromFSharpHasTheSameText()
    {
        var line = FSharp.Mark.withTitle(
            "Least squares", FSharp.Mark.fittedLine(LinearRegression.Fit(_x, _y), _domain));
        var panel = FSharp.Panel.add(line, FSharp.Plot.points(_x, _y));
        panel = FSharp.Panel.withX(FSharp.Axis.withTitle("Dose", FSharp.Axis.linearBetween(_domain)), panel);
        panel = FSharp.Panel.withY(FSharp.Axis.withTitle("Response", FSharp.Axis.linear), panel);

        AssertText("fitted-line", FSharp.Figure.withTitle("Response by dose", FSharp.Figure.single(panel)));
    }

    [Fact]
    public void GapsAndMixedTypesMatchTheirExpectedText()
    {
        var gaps = Mark.Line(
            Column.Copy([1, 2, 3, 1L << 53, (1L << 53) + 1]), Column.Copy([0.5, double.NaN, double.NaN, 2, 3]));
        var large = Mark.Points(
            Column.Copy([(NaInt<int>)7, NaInt<int>.Na]),
            Column.FromSeries(new Series<decimal>([decimal.MaxValue, 1.50m]).WithName("price")));
        var empty = Mark.Points(Column.Copy(Array.Empty<double>()), Column.Copy(Array.Empty<double>()));

        AssertText(
            "gaps-and-mixed-types",
            Figure.Single(Panel.Create(gaps.WithKey("gaps"), large.WithKey("large"), empty.WithKey("empty"))));
    }

    [Fact]
    public void TheStageChartMatchesItsExpectedText()
    {
        var stages = Series.Create([70, 40, 70], "stage", CategorySet.CreateOrdered(40, 10, 70))
            .WithValueLabels([new(40, "Started"), new(10, "Practicing"), new(70, "Complete")]);
        var bars = Plot.Counts(stages).WithY(Axis.Linear().WithTitle("Responses"));

        AssertText("stages", Figure.Single(bars).WithTitle("Responses by stage"));
    }

    [Fact]
    public void TheHistogramMatchesItsExpectedText()
    {
        var bars = Mark.Histogram([-1, 0, 1, 1, 2, 4, 5, 6, double.NaN], Bins.Edges([0.0, 1, 4]), HistogramScale.Density, MissingValues.Omit);

        AssertText("histogram", Figure.Single(Panel.Create(bars.WithKey("heights"), Mark.RuleX(2.5m).WithKey("middle"))));
    }

    [Fact]
    public void EveryNumberTypeCanBeWritten()
    {
        var write = new Func<string>(Write<int>).Method.GetGenericMethodDefinition();

        Assert.NotEmpty(NumberReader.Types);
        Assert.All(NumberReader.Types, type =>
        {
            var name = type.IsGenericType
                ? $"{type.Name.Split('`')[0]}<{type.GenericTypeArguments[0].Name}>"
                : type.Name;
            var text = (string)write.MakeGenericMethod(type).Invoke(null, null)!;
            Assert.Contains($"x ({name}): 0, 1\n", text, StringComparison.Ordinal);
        });

        static string Write<T>()
            where T : INumber<T>
        {
            return TableEmitter.Write(Figure.Single(Plot.Points([T.Zero, T.One], [1, 2])).Prepare());
        }
    }

    [Fact]
    public void TheEndsOfAFittedLineAreWrittenInFull()
    {
        var domain = new Range<double>(1, Math.BitIncrement(1.0));

        var text = TableEmitter.Write(
            Figure.Single(Panel.Create(Mark.FittedLine(LinearRegression.Fit(_x, _y), domain))).Prepare());

        Assert.Contains("x (Double): 1, 1.0000000000000002\n", text, StringComparison.Ordinal);
        Assert.Contains("y (Double): 3, 3\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextDoesNotDependOnTheCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // This culture writes a decimal comma and another minus sign.
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            TheFitMatchesItsExpectedText();
            GapsAndMixedTypesMatchTheirExpectedText();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void ThePreparedPanelUsesNothingFromDrawingOrTypography()
    {
        // The emitter can then print all of it without those libraries. This finds each type that a reader can reach.
        var seen = new HashSet<Type>();
        var waiting = new Queue<Type>([typeof(PreparedFigure), typeof(RowSource), typeof(FitSource), typeof(PreparedColumn<int>), typeof(RowSetSource), typeof(PreparedCategoryColumn<int>), typeof(PreparedCategories<int>)]);
        while (waiting.TryDequeue(out var type))
        {
            if (!seen.Add(type))
            {
                continue;
            }

            Assert.DoesNotContain("Axiotypic.Drawing", type.FullName, StringComparison.Ordinal);
            Assert.DoesNotContain("Axiotypic.Typography", type.FullName, StringComparison.Ordinal);
            foreach (var argument in type.GetGenericArguments())
            {
                waiting.Enqueue(argument);
            }

            if (type.Assembly == typeof(PreparedFigure).Assembly)
            {
                foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    waiting.Enqueue(property.PropertyType);
                }
            }
        }

        Assert.Contains(typeof(PreparedLayer), seen);
        Assert.Contains(typeof(PreparedDomain), seen);
        Assert.DoesNotContain(typeof(Figure), seen);
        Assert.DoesNotContain(typeof(Layer), seen);
    }

    private static void AssertText(string name, Figure figure)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ExpectedText", $"{name}.txt");

        // A checkout on Windows can end each line with a carriage return.
        var expected = File.ReadAllText(path).ReplaceLineEndings("\n");
        Assert.Equal(expected, TableEmitter.Write(figure.Prepare()));
    }
}
