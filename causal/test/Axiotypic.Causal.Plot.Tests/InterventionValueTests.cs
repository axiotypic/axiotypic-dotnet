// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class InterventionValueTests
{
    private static readonly TextStyle Style = new(DejaVuSans.Regular, 14);
    private static readonly SizeD Page = new(640, 400);
    private readonly DagVariable _cause;
    private readonly DagVariable _treatment;
    private readonly DagVariable _strata;
    private readonly DagVariable _outcome;
    private readonly Dag _graph;
    private readonly DagDiagram _diagram;

    public InterventionValueTests()
    {
        var builder = new DagBuilder();
        _cause = builder.AddLatentVariable("u");
        _treatment = builder.AddObservedVariable("t");
        _strata = builder.AddObservedVariable("s");
        _outcome = builder.AddObservedVariable("y");
        builder.AddArrow(_cause, _treatment);
        builder.AddArrow(_strata, _treatment);
        builder.AddArrow(_strata, _outcome);
        builder.AddArrow(_treatment, _outcome);
        _graph = builder.Build();
        _diagram = CausalPlot.Diagram(_graph);
    }

    [Fact]
    public void ACategoryHasTheSameLabelAsInTheComparison()
    {
        var comparison = Compare("yes", "no");
        AssertLabels(comparison, "yes", "no");
        Assert.Equal(Caption("yes"), Draw("yes").Caption);
    }

    [Fact]
    public void AnAliasHasTheSpellingOfTheComparison()
    {
        var levels = CategorySet.Create(new HashSet<string>(["no", "yes"], StringComparer.OrdinalIgnoreCase));
        var comparison = Bind(Series.Create(["yes", "NO", "YES", "no"], name: "t", categories: levels), "no", "yes")
            .Compare("YES", "no");
        AssertLabels(comparison, "yes", "NO");
        // The diagram has no data, so it keeps the spelling that it is given.
        Assert.Equal(Caption("YES"), Draw("YES").Caption);
    }

    [Fact]
    public void AnIntegerBeyondTheExactRangeOfADoubleKeepsItsDigits()
    {
        // 2^53 and 2^53 + 1 are the same double.
        AssertLabels(Compare(9_007_199_254_740_993, 9_007_199_254_740_992), "9007199254740993", "9007199254740992");
        Assert.Equal(Caption("9007199254740993"), Draw(9_007_199_254_740_993).Caption);
        Assert.Equal(Caption("-170141183460469231731687303715884105728"), Draw(Int128.MinValue).Caption);
        Assert.Equal(Caption("18446744073709551615"), Draw(ulong.MaxValue).Caption);
        Assert.Equal(Caption("0.1000000000000000000000000001"), Draw(0.1000000000000000000000000001m).Caption);
    }

    [Fact]
    public void TimesThatDifferByAFractionOfASecondHaveDifferentLabels()
    {
        var time = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        AssertLabels(Compare(time.AddTicks(1), time), "2026-01-02T03:04:05.0000001Z", "2026-01-02T03:04:05.0000000Z");

        var offset = new DateTimeOffset(time);
        AssertLabels(Compare(offset.AddTicks(1), offset),
            "2026-01-02T03:04:05.0000001+00:00", "2026-01-02T03:04:05.0000000+00:00");

        // The types that allow NA follow the same rule.
        Assert.Equal(Caption("2026-01-02T03:04:05.0000001Z"), Draw(SeriesValue.FromNaDateTime(time.AddTicks(1))).Caption);
        Assert.Equal(Caption("2026-01-02T03:04:05.0000001+00:00"),
            Draw(SeriesValue.FromNaDateTimeOffset(offset.AddTicks(1))).Caption);

        var unix = new DateTime64(time);
        Assert.NotEqual(Draw(unix).Caption, Draw(new DateTime64(time.AddMilliseconds(1))).Caption);
        Assert.Equal(Caption("2026-01-02"), Draw(new DateOnly(2026, 1, 2)).Caption);
    }

    [Fact]
    public void TheLabelDoesNotDependOnTheCulture()
    {
        var before = CultureInfo.CurrentCulture;
        // Every sign and separator differs from the invariant culture, whatever data the machine has.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.DateTimeFormat.DateSeparator = "_";
        culture.DateTimeFormat.TimeSeparator = "_";
        try
        {
            CultureInfo.CurrentCulture = culture;
            Assert.Equal("~1,5", (-1.5).ToString(CultureInfo.CurrentCulture));
            AssertLabels(Compare(-1.5, 2.25), "-1.5", "2.25");
            Assert.Equal(Caption("-1.5"), _diagram.Intervene(_treatment, -1.5).Layout(Page, Style).Caption);
            Assert.Equal(Caption("-1.5"), Draw(-1.5m).Caption);
            Assert.Equal(Caption("-7"), Draw(new NaInt<int>(-7)).Caption);
            Assert.Equal(Caption("2026-01-02T03:04:05.0000000Z"),
                Draw(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)).Caption);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void ACategoryIsEscapedOnceInEveryOutput()
    {
        const string Category = "a\n<b>&\u202E\\u000A";
        const string Escaped = @"a\u000A<b>&\u202E\\u000A";
        var comparison = Compare(Category, "no");
        Assert.Equal("t = " + Category, comparison.TreatedLabel);
        var view = Draw(comparison.Treated);
        Assert.Equal(Caption(Escaped), view.Caption);
        Assert.Contains($"\n{Caption(Escaped)}\nHidden arrows\n", view.Summary, StringComparison.Ordinal);
        Assert.Equal(Caption(Escaped), DrawnText.Read(view)[^1].Text);

        // An XML reader undoes the quoting of the markup and leaves the escapes.
        var image = Assert.IsType<ImageBlock>(Assert.Single(view.ToContent(ContentOptions.Default).Blocks));
        using var stream = new MemoryStream();
        image.Source.WriteTo(stream);
        stream.Position = 0;
        var svg = XElement.Load(stream);
        Assert.Equal(Caption(Escaped), svg.Element(svg.Name.Namespace + "title")!.Value);
        // The writer adds the words of the picture after the summary.
        Assert.StartsWith(view.Summary, svg.Element(svg.Name.Namespace + "desc")!.Value, StringComparison.Ordinal);

        // The effect plot escapes the label of the comparison in the same way.
        var coefficients = comparison.Plan.Specification.Design.Schema.BindCoefficients([0, 1, 0]);
        var effects = CausalPlot.Effects(comparison.Predict(coefficients));
        Assert.Contains("t = " + Escaped, effects.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryArrowIntoTheTreatmentIsHiddenAndTheHighlightStays()
    {
        var view = Draw("yes");
        Assert.Equal([(_cause, _treatment), (_strata, _treatment)], view.HiddenArrows.Select(a => (a.From, a.To)));
        Assert.Equal([(_treatment, _outcome), (_strata, _outcome)], view.Arrows.Select(a => (a.From, a.To)));
        Assert.Same(_treatment, Assert.Single(view.Nodes, n => n.IsTreatment).Variable);
        Assert.Contains("Intervention at yes hides arrows into the treatment.\nHidden arrows\nu -> t\ns -> t\n",
            view.Summary, StringComparison.Ordinal);
        Assert.Contains(view.Caption!, Encoding.UTF8.GetString(DiagramTests.Svg(view)), StringComparison.Ordinal);

        var question = _graph.TotalEffect(_treatment, _outcome);
        var check = question.CheckAdjustment(_strata);
        var first = _diagram.InterveneAt(_treatment, "yes").Highlight(check).Layout(Page, Style);
        var last = _diagram.Highlight(check).AdjustmentView().InterveneAt(_treatment, "yes").Layout(Page, Style);
        Assert.Equal(DiagramTests.Svg(first), DiagramTests.Svg(last));
        Assert.Equal(view.Caption, first.Caption);
        Assert.Contains("Adjustment criterion passed", first.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void NumbersGiveTheSameDiagramThroughEitherMethod()
    {
        AssertSame(_diagram.Intervene(_treatment, 1), _diagram.InterveneAt(_treatment, 1));
        AssertSame(_diagram.Intervene(_treatment, 0.1), _diagram.InterveneAt(_treatment, 0.1));
        AssertSame(_diagram.Intervene(_treatment, 1), _diagram.InterveneAt(_treatment, 1L));
        // The comparison writes both signs of zero alike.
        AssertLabels(Compare(-0d, 1d), "0", "1");
        AssertSame(_diagram.Intervene(_treatment, 0), _diagram.InterveneAt(_treatment, -0d));
        AssertSame(_diagram.Intervene(_treatment, 0), _diagram.Intervene(_treatment, -0d));

        static void AssertSame(DagDiagram first, DagDiagram second) =>
            Assert.Equal(DiagramTests.Svg(first.Layout(Page, Style)), DiagramTests.Svg(second.Layout(Page, Style)));
    }

    [Fact]
    public void AForeignOrNullTreatmentIsRejectedBeforeTheValue()
    {
        var foreign = new DagBuilder().AddObservedVariable("t");
        Assert.Throws<ArgumentException>("treatment", () => _diagram.InterveneAt(foreign, "yes"));
        Assert.Throws<ArgumentException>("treatment", () => _diagram.InterveneAt(foreign, double.NaN));
        Assert.Throws<ArgumentNullException>("treatment", () => _diagram.InterveneAt(null!, "yes"));
    }

    [Fact]
    public void EveryMissingValueIsRejected()
    {
        SeriesValue[] missing =
        [
            SeriesValue.FromString(null!), SeriesValue.FromNaString(NaValue<string>.Na), NaValue<char>.Na, NaValue<bool>.Na,
            NaValue<decimal>.Na, NaValue<DateOnly>.Na, NaValue<DateTime>.Na, NaValue<DateTimeOffset>.Na, NaInt<DateTime64>.Na,
            NaFloat<Half>.Na, NaFloat<float>.Na, NaFloat<double>.Na,
            NaInt<sbyte>.Na, NaInt<short>.Na, NaInt<int>.Na, NaInt<long>.Na, NaInt<Int128>.Na,
            NaInt<byte>.Na, NaInt<ushort>.Na, NaInt<uint>.Na, NaInt<ulong>.Na, NaInt<UInt128>.Na,
        ];
        // A new type that allows NA must join the list.
        Assert.Equal(Enum.GetValues<SeriesDataType>().Where(type => type.ToString().StartsWith("Na", StringComparison.Ordinal)).Order(),
            missing.Skip(1).Select(value => value.DataType).Order());
        foreach (var value in missing)
        {
            var exception = Assert.Throws<ArgumentException>("value", () => _diagram.InterveneAt(_treatment, value));
            Assert.Contains("missing", exception.Message, StringComparison.Ordinal);
        }

        // These are text, not missing values.
        Assert.Equal(Caption("NA"), Draw("NA").Caption);
        Assert.Equal(Caption("NULL"), Draw("NULL").Caption);
        Assert.Equal(Caption("NA"), Draw(SeriesValue.FromNaString("NA")).Caption);
    }

    [Fact]
    public void ANumberThatIsNotFiniteIsRejected()
    {
        SeriesValue[] values =
        [
            double.NaN, double.PositiveInfinity, double.NegativeInfinity, float.NaN, float.PositiveInfinity,
            float.NegativeInfinity, Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity,
            new NaFloat<double>(double.PositiveInfinity), new NaFloat<float>(float.NegativeInfinity),
            new NaFloat<Half>(Half.PositiveInfinity),
        ];
        foreach (var value in values)
        {
            Assert.Throws<ArgumentOutOfRangeException>("value", () => _diagram.InterveneAt(_treatment, value));
        }

        Assert.Equal(Caption("2.5"), Draw(new NaFloat<double>(2.5)).Caption);
        Assert.Equal(Caption("2.5"), Draw(new NaFloat<float>(2.5f)).Caption);
        Assert.Equal(Caption("2.5"), Draw(new NaFloat<Half>((Half)2.5)).Caption);
        Assert.Equal(Caption("2.5"), Draw((Half)2.5).Caption);
        Assert.Equal(Caption("2.5"), Draw(2.5f).Caption);
    }

    private static string Caption(string value) => $"Intervention at {value} hides arrows into the treatment.";

    private DiagramLayout Draw(SeriesValue value) => _diagram.InterveneAt(_treatment, value).Layout(Page, Style);

    private void AssertLabels(OutcomeComparison comparison, string treated, string control)
    {
        Assert.Equal("t = " + treated, comparison.TreatedLabel);
        Assert.Equal("t = " + control, comparison.ControlLabel);
        Assert.Equal(Caption(treated), Draw(comparison.Treated).Caption);
        Assert.Equal(Caption(control), Draw(comparison.Control).Caption);
    }

    private OutcomeComparison Compare<T>(T treated, T control) where T : IEquatable<T> =>
        Bind(Series.Create([treated, control, treated, control], name: "t"), control, treated)
            .Compare(SeriesValue.FromValue(treated), SeriesValue.FromValue(control));

    private OutcomePlan Bind<T>(Series series, T control, T treated) where T : IEquatable<T>
    {
        DataFrame frame = [
            series,
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([1, 0, 0, 1], name: "y")
        ];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept
            + Formula.Categorical("t", Coding.Treatment(control), [control, treated]) + Formula.Continuous<int>("s"));
        return _graph.TotalEffect(_treatment, _outcome).BindOutcome(recipe, frame).RequirePlan();
    }
}
