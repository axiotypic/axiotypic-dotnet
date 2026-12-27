// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.StudyExample;

namespace Axiotypic.Modeling;

public sealed class StudyValidationTests
{
    private static RunIssueCode[] Codes(IEnumerable<Cell> cells, RunRequest? request = null) =>
        [.. Issues(Plan(), Study(cells), request ?? OriginalRequest).Select(issue => issue.Code)];

    private static Cell[] Edit(int row, Func<Cell, Cell> edit) =>
        [.. Original.Select((cell, i) => i == row ? edit(cell) : cell)];

    [Fact]
    public void ACompleteStudyHasNoIssuesInAnyRowOrder()
    {
        Assert.Empty(Codes(Original));
        Assert.Empty(Codes(Replication, ReplicationRequest));
        Assert.Empty(Codes(Original.Reverse()));

        // The design keeps the order of the study.
        var bound = Plan().Bind(Study(Original.Reverse()), OriginalRequest);
        Assert.Equal([2, 0, -2, 2, 0, -2, 2, 0, -2], Enumerable.Range(0, 9).Select(row => bound.Specification.Design[row, 1]));
        Assert.Equal([0, 0, 1, 0, 2, 0], bound.Resolve(Effect).Contrast.RowSpan(0));
    }

    [Fact]
    public void AGridMustComeWithTheRequest()
    {
        var issue = Assert.Single(Issues(Plan(), Study(Original), RunRequest.Original(1)));
        Assert.Equal((RunIssueCode.ExpectedGridRequired, "request.grid"), (issue.Code, issue.Path));

        // The original grid does not fit the new study. Three pairs at age 14 are extra and three at age 8 are missing.
        var codes = Codes(Replication);
        Assert.Equal(3, codes.Count(code => code == RunIssueCode.UnexpectedCell));
        Assert.Equal(3, codes.Count(code => code == RunIssueCode.MissingCell));
        Assert.Equal(6, codes.Count(code => code == RunIssueCode.TrialCountMismatch));
        Assert.Equal(12, codes.Length);
    }

    [Fact]
    public void AMissingRowIsAnIssueAlthoughTheDesignKeepsItsRank()
    {
        var cells = Original.Where(cell => cell.Id != "o8").ToArray();
        var issue = Assert.Single(Issues(Plan(), Study(cells), OriginalRequest));
        Assert.Equal((RunIssueCode.MissingCell, "group = C, age = 10"), (issue.Code, issue.Expected));
        Assert.Equal(6, DesignRank.Find(Formula().Bind(Frame(cells)).Design).Rank);
    }

    [Fact]
    public void ARepeatedPairIsAnIssueUnderANewId()
    {
        Cell[] cells = [.. Original, Original[7] with { Id = "o10" }];
        var issue = Assert.Single(Issues(Plan(), Study(cells), OriginalRequest));
        Assert.Equal((RunIssueCode.DuplicateCell, "data[9]", "group = C, age = 10"), (issue.Code, issue.Path, issue.Observed));
        Assert.Contains("Rows 7 and 9", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepeatedIdIsAnIssueWhenEveryPairIsDifferent()
    {
        var issue = Assert.Single(Issues(Plan(), Study(Edit(7, cell => cell with { Id = "o7" })), OriginalRequest));
        Assert.Equal((RunIssueCode.DuplicateRowId, "data.cell[7]"), (issue.Code, issue.Path));
        Assert.Contains("Rows 6 and 7", issue.Message, StringComparison.Ordinal);

        // An ID can be private, so no text repeats it.
        Assert.DoesNotContain("o7", issue.ToString(), StringComparison.Ordinal);
        Assert.Null(issue.Observed);
        Assert.Equal([RunIssueCode.DuplicateRowId, RunIssueCode.DuplicateCell], Codes([.. Original, Original[7]]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void EachRowNeedsAnId(string? id) =>
        Assert.Equal([RunIssueCode.MissingRowId], Codes(Edit(3, cell => cell with { Id = id })));

    [Fact]
    public void AnAgeThatIsNotInTheGridIsAnIssue() =>
        Assert.Equal([RunIssueCode.UnexpectedCell, RunIssueCode.MissingCell], Codes(Edit(4, cell => cell with { Age = 11 })));

    // The total number of trials does not change, and neither does the rank.
    [Fact]
    public void OffsettingChangesToTheTrialsAreBothIssues()
    {
        var cells = Edit(4, cell => cell with { Trials = 11 });
        Assert.Equal([RunIssueCode.TrialCountMismatch], Codes(cells));
        cells[5] = cells[5] with { Trials = 9 };
        Assert.Equal(Original.Sum(cell => cell.Trials), cells.Sum(cell => cell.Trials));
        var issues = Issues(Plan(), Study(cells), OriginalRequest);
        Assert.Equal([(RunIssueCode.TrialCountMismatch, "data.trials[4]", "10", "11"), (RunIssueCode.TrialCountMismatch, "data.trials[5]", "10", "9")],
            issues.Select(issue => (issue.Code, issue.Path, issue.Expected!, issue.Observed!)));
    }

    [Fact]
    public void UnitsMustMatchTheirDeclarationExactly()
    {
        var months = Original.Select(cell => cell with { Age = cell.Age * 12 }).ToArray();
        var issue = Assert.Single(Issues(Plan(), StudyData.FromFrame("s", "v1", Frame(months)).WithUnit("age", "month"), OriginalRequest));
        Assert.Equal((RunIssueCode.UnitMismatch, "year", "month"), (issue.Code, issue.Expected, issue.Observed));

        issue = Assert.Single(Issues(Plan(), StudyData.FromFrame("s", "v1", Frame(Original)), OriginalRequest));
        Assert.Equal((RunIssueCode.UnitMismatch, null), (issue.Code, issue.Observed));

        // A false declaration of years does not hide the months. Every pair is then outside the grid and the range.
        var codes = Codes(months);
        Assert.Equal(9, codes.Count(code => code == RunIssueCode.UnexpectedCell));
        Assert.Equal(9, codes.Count(code => code == RunIssueCode.MissingCell));
        Assert.Equal(2, codes.Count(code => code == RunIssueCode.OutsideObservedRange));
    }

    [Fact]
    public void ALevelThatThePlanDoesNotListIsAnIssueInAStudyAndInAGrid()
    {
        var issues = Issues(Plan(), Study(Edit(8, cell => cell with { Group = "secret" })), OriginalRequest);
        Assert.Equal([RunIssueCode.UnexpectedLevel, RunIssueCode.MissingCell], issues.Select(issue => issue.Code));
        Assert.DoesNotContain(issues, issue => issue.ToString().Contains("secret", StringComparison.Ordinal));
        Assert.Equal([RunIssueCode.UnexpectedLevel, RunIssueCode.MissingCell, RunIssueCode.MissingCell, RunIssueCode.MissingCell],
            Codes(Original, Request([8, 10, 12], 10, "A", "B", "C", "D")));
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(11, 10)]
    public void SuccessesMustFitTheTrials(int successes, int trials) =>
        Assert.Equal([RunIssueCode.InvalidCount], Codes(Edit(0, cell => cell with { Successes = successes, Trials = trials })));

    [Fact]
    public void AColumnMustHaveTheNameTypeAndValuesInThePlan()
    {
        Assert.Equal([RunIssueCode.MissingColumn], Replace("trials"));
        Assert.Equal([RunIssueCode.MissingColumn], Replace("cell"));
        Assert.Equal([RunIssueCode.DuplicateColumn], Add(Series.Create(new int[9], name: "trials")));
        Assert.Equal([RunIssueCode.DuplicateColumn], Add(Series.Create(new int[9], name: "cell")));
        Assert.Equal([RunIssueCode.ColumnTypeMismatch], Replace("age", Series.Create([8, 10, 12, 8, 10, 12, 8, 10, 12], name: "age")));
        Assert.Equal([RunIssueCode.ColumnTypeMismatch], Replace("cell", Series.Create(Enumerable.Range(0, 9).ToArray(), name: "cell")));
        Assert.Equal([RunIssueCode.ColumnTypeMismatch], Replace("age", Series.Create(new DateTime[9], name: "age")));
        Assert.Equal([RunIssueCode.ColumnTypeMismatch],
            Replace("age", Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age", categories: new CategorySet<double>([8d, 10, 12]))));

        // The pair at age 10 in group B has no age, so it is also missing from the grid.
        Assert.Equal([RunIssueCode.MissingValue, RunIssueCode.MissingCell], Codes(Edit(4, cell => cell with { Age = double.NaN })));
        Assert.Equal([RunIssueCode.NonfiniteValue, RunIssueCode.MissingCell], Codes(Edit(4, cell => cell with { Age = double.NegativeInfinity })));
        Assert.Equal([RunIssueCode.MissingValue, RunIssueCode.MissingCell], Codes(Edit(4, cell => cell with { Group = null! })));

        // A column that the plan does not read can have any name and type.
        Assert.Empty(Add(Series.Create(new DateTime[9], name: "day"), Series.Create(new int[9], name: "day")));

        static RunIssueCode[] Add(params Series[] added) => Read([.. Frame(Original), .. added]);

        static RunIssueCode[] Replace(string name, params Series[] added) =>
            Read([.. Frame(Original).Where(series => series.Name != name), .. added]);

        static RunIssueCode[] Read(DataFrame frame)
        {
            var study = StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year");
            return [.. Issues(Plan(), study, OriginalRequest).Select(issue => issue.Code)];
        }
    }

    [Theory]
    [InlineData(2.5, 10)]
    [InlineData(double.PositiveInfinity, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 3e9)]
    public void AFloatingPointCountMustBeAWholeNumberInRange(double successes, double trials)
    {
        var age = Modeling.Formula.Continuous<double>("age");
        var formula = Modeling.Formula.Binomial<double, double>("successes", "trials").On(Modeling.Formula.Intercept + age);
        var plan = AnalysisPlan.Create("plan", formula).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("slope", Profile.Empty.With("age", 10d), Profile.Empty.With("age", 9d)));
        Assert.Empty(Read(2, 10));
        Assert.Equal([RunIssueCode.InvalidCount], Read(successes, trials));
        Assert.Equal([RunIssueCode.MissingValue], Read(double.NaN, 10));
        Assert.Equal([RunIssueCode.MissingValue], Read(2, double.NaN));

        RunIssueCode[] Read(double count, double total)
        {
            DataFrame frame =
            [
                Series.Create(["a", "b", "c"], name: "cell"), Series.Create([8d, 10, 12], name: "age"),
                Series.Create([1, count, 3], name: "successes"), Series.Create([10, total, 10], name: "trials"),
            ];
            var study = StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year");
            return [.. Issues(plan, study, RunRequest.Original(1)).Select(issue => issue.Code)];
        }
    }

    [Fact]
    public void AnUnfinishedPlanCannotBeBound()
    {
        var plan = AnalysisPlan.Create("plan", Formula());
        Assert.Equal([RunIssueCode.SampleRuleRequired, RunIssueCode.EstimandRequired, RunIssueCode.UnitRequired],
            Issues(plan, Study(Original), OriginalRequest).Select(issue => issue.Code));

        // A grid that the plan does not use could give false confidence, so it is not ignored.
        plan = plan.WithUnit("age", "year").WithEstimand(Difference).WithSample(SampleRule.RequireComplete("cell"));
        Assert.Equal([RunIssueCode.UnexpectedGrid], Issues(plan, Study(Original), OriginalRequest).Select(issue => issue.Code));
        Assert.Empty(Issues(plan, Study(Original.Skip(1)), RunRequest.Original(1)));
    }

    // Every group has the same ages, so the range is the same in each.
    [Theory]
    [InlineData(new double[] { 10 }, 3, RunIssueCode.EstimandUnsupported, false)]
    [InlineData(new double[] { 8, 10 }, 6, RunIssueCode.OutsideObservedRange, true)]
    [InlineData(new double[] { 8, 10, 12 }, 6, null, true)]
    public void ExtrapolationNeedsPermissionAndAnEstimableQuantity(double[] ages, int rank, RunIssueCode? code, bool canPermit)
    {
        var cells = Original.Where(cell => ages.Contains(cell.Age)).ToArray();
        var request = Request(ages, 10);
        var strict = Issues(Plan(), Study(cells), request);
        var permitted = Issues(Plan(Difference.AllowExtrapolation()), Study(cells), request);

        // The rank check in Regression uses another method and gives the same answer.
        var spec = Formula().Bind(Frame(cells));
        var oracle = DesignRank.Find(spec.Design);
        Assert.Equal(rank, oracle.Rank);
        Assert.Equal(code != RunIssueCode.EstimandUnsupported, oracle.IsEstimable(Contrast.Linear(spec.Design.Schema, [0, 0, 1, 0, 2, 0])));

        // Two profiles are outside the range of their group. One quantity cannot be estimated.
        var count = code switch { null => 0, RunIssueCode.OutsideObservedRange => 2, _ => 1 };
        Assert.Equal(Enumerable.Repeat(code, count), strict.Select(issue => (RunIssueCode?)issue.Code));
        Assert.Equal(strict.Select(issue => (issue.Code, issue.Path)), permitted.Select(issue => (issue.Code, issue.Path)));
        Assert.All(strict, issue => Assert.True(issue.IsBlocking));
        Assert.All(permitted, issue => Assert.Equal(!canPermit, issue.IsBlocking));
    }

    [Fact]
    public void APermittedExtrapolationReportsBothProfilesAndTheirRanges()
    {
        var bound = Plan(Difference.AllowExtrapolation()).Bind(Study(Original.Where(cell => cell.Age < 12)), Request([8, 10], 10));
        Assert.Equal(6, bound.Rank);
        Assert.Equal([("plan.estimands.B-A-at-12.first.age", "8 to 10", "12"), ("plan.estimands.B-A-at-12.second.age", "8 to 10", "12")],
            bound.Issues.Select(issue => (issue.Path, issue.Expected!, issue.Observed!)));
        var quantity = bound.Resolve(Effect);
        Assert.Equal([quantity.Definition.First, quantity.Definition.Second], quantity.Support.Select(item => item.Profile));
        Assert.All(quantity.Support, item => Assert.Equal(("age", 12, 8, 10, true),
            (item.Column, item.Value, item.Minimum, item.Maximum, item.IsExtrapolated)));

        var inside = Plan().Bind(Study(Original), OriginalRequest).Resolve(Effect);
        Assert.All(inside.Support, item => Assert.Equal((12, 8, 12, false), (item.Value, item.Minimum, item.Maximum, item.IsExtrapolated)));
    }

    // The range is that of the group, not that of the whole study. Group A stops at age 10 and group B does not.
    [Fact]
    public void TheRangeComesFromTheRowsOfTheGroup()
    {
        var plan = AnalysisPlan.Create("plan", Formula()).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell")).WithEstimand(Difference);
        var issue = Assert.Single(Issues(plan, Study(Original.Where(cell => cell.Id != "o3")), RunRequest.Original(1)));
        Assert.Equal((RunIssueCode.OutsideObservedRange, "plan.estimands.B-A-at-12.second.age", "8 to 10"),
            (issue.Code, issue.Path, issue.Expected));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGroupInAProfileMustHaveRows(bool permit)
    {
        var plan = Plan(permit ? Difference.AllowExtrapolation() : Difference);
        var issue = Assert.Single(Issues(plan, Study(Original.Where(cell => cell.Group != "B")), Request([8, 10, 12], 10, "A", "C")));
        Assert.Equal((RunIssueCode.MissingGroup, "plan.estimands.B-A-at-12.first", true), (issue.Code, issue.Path, issue.IsBlocking));
    }

    // Group C has no rows, so two columns are zero. The quantity compares A and B, and the data can still estimate it.
    [Fact]
    public void AGroupOutsideTheQuantityCanBeAbsent()
    {
        var bound = Plan().Bind(Study(Original.Where(cell => cell.Group != "C")), Request([8, 10, 12], 10, "A", "B"));
        Assert.Equal((4, 6), (bound.Rank, bound.Specification.Design.ColumnCount));
        var oracle = DesignRank.Find(bound.Specification.Design);
        Assert.Equal(4, oracle.Rank);
        Assert.True(oracle.IsEstimable(bound.Resolve(Effect).Contrast));
    }

    [Fact]
    public void AFormulaThatOverflowsIsAnIssue()
    {
        var codes = Issues(AnalysisPlan.Create("plan", Formula(Center.At(-1e308))).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell")).WithEstimand(Difference),
            Study(Edit(0, cell => cell with { Age = 1.7e308 })), RunRequest.Original(1)).Select(issue => issue.Code);
        Assert.Equal([RunIssueCode.DesignUndefined], codes);
    }

    [Fact]
    public void TheIssuesDoNotDependOnTheCultureAndTheErrorListsTheFirstTen()
    {
        var cells = Original.Select(cell => cell with { Age = cell.Age + 0.5 }).ToArray();
        var expected = Issues(Plan(), Study(cells), OriginalRequest).Select(issue => $"{issue} {issue.Observed}").ToArray();
        Assert.Equal(18, expected.Length);
        Assert.EndsWith("age = 8.5", expected[0], StringComparison.Ordinal);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(expected, Issues(Plan(), Study(cells), OriginalRequest).Select(issue => $"{issue} {issue.Observed}"));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        var lines = Assert.Throws<InvalidOperationException>(Plan().Check(Study(cells), OriginalRequest).ThrowIfInvalid).Message.Split('\n');
        Assert.Equal(12, lines.Length);
        Assert.Equal("There are 8 more issues.", lines[^1]);
    }

    [Fact]
    public void AStudyNeedsNamedColumnsOfOneLength()
    {
        Assert.Throws<ArgumentException>(() => StudyData.FromFrame("s", "v1", new DataFrame()));
        Assert.Throws<ArgumentException>(() => StudyData.FromFrame("s", "v1", Frame([])));
        Assert.Throws<ArgumentException>(() => StudyData.FromFrame("", "v1", Frame(Original)));
        Assert.Throws<ArgumentException>(() => StudyData.FromFrame("s", " ", Frame(Original)));
        Assert.Throws<ArgumentException>(() => Study(Original).WithUnit("age", "year"));
        Assert.Throws<ArgumentException>(() => Study(Original).WithUnit("height", "cm"));
    }
}
