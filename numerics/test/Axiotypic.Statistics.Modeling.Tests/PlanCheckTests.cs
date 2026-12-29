// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Modeling.Plans.RunIssueCode;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Each test breaks one thing in a study that is otherwise valid, and expects both Check and Bind to refuse it.</summary>
public sealed class PlanCheckTests
{
    [Fact]
    public void AValidStudyHasNoIssues()
    {
        Assert.Empty(Accept(Plan(), Data(Original), OriginalRequest).Issues);
        Assert.Empty(Accept(Plan(), Data(Replication), ReplicationRequest).Issues);
    }

    [Fact]
    public void ADeletedRowIsAMissingCell()
    {
        // The other eight rows are complete and still give a design of full rank.
        var issue = Assert.Single(Refuse(Plan(), Data([.. Original.Where(cell => cell.Id != "o8")]), OriginalRequest));
        Assert.Equal((MissingCell, null, null), (issue.Code, issue.Row, issue.Column));
        Assert.Equal("No row has 'group' = 'C' and 'age' = 10.", issue.Message);
    }

    [Fact]
    public void AGridIsNeededEvenIfEveryRowIsComplete() =>
        Assert.Equal([ExpectedGridRequired], Codes(Refuse(Plan(), Data(Original), RunRequest.Original(4101))));

    [Fact]
    public void AGridThatNoRuleUsesIsRefused()
    {
        var plan = WithoutGrid(Plan().Estimands[0]);
        Assert.Equal([ExpectedGridUnused], Codes(Refuse(plan, Data(Original), OriginalRequest)));
        Assert.Empty(Accept(plan, Data(Original), RunRequest.Original(1)).Issues);
    }

    [Fact]
    public void TheGridOfAnotherStudyIsRefused()
    {
        // Age 8 is unexpected in three rows, age 14 is missing for three groups, and the other six rows have 10 trials.
        var issues = Refuse(Plan(), Data(Original), ReplicationRequest);
        Assert.Equal(3, issues.Count(issue => issue.Code == UnexpectedCell));
        Assert.Equal(6, issues.Count(issue => issue.Code == TrialCountMismatch));
        Assert.Equal(3, issues.Count(issue => issue.Code == MissingCell));
        Assert.Equal(12, issues.Length);
    }

    [Fact]
    public void AGridMatchesTheNearestNumberThatAColumnCanHold()
    {
        // No binary number is exactly 0.1, so a 32-bit column holds another value than the grid does.
        Check([0.1f, 0.7f]);
        Check([(Half)0.1, (Half)0.7]);
        Check([0.1, 0.7]);
        Check([0.1m, 0.70m]);
        Check<NaFloat<float>>([0.1f, 0.7f]);
        Check<NaFloat<Half>>([(Half)0.1, (Half)0.7]);

        static void Check<T>(T[] doses) where T : struct, INumberBase<T>
        {
            Assert.Empty(DoseIssues(doses, 0.1, 0.7));
            Assert.Equal([UnexpectedCell, UnexpectedCell, MissingCell, MissingCell], DoseIssues(doses, 0.1, 0.71));
        }
    }

    [Fact]
    public void AGridDoesNotRoundToAWholeNumberOrToInfinity()
    {
        RunIssueCode[] other = [UnexpectedCell, UnexpectedCell, MissingCell, MissingCell];
        Assert.Empty(DoseIssues([1, 10], 1, 10));
        Assert.Equal(other, DoseIssues([1, 10], 1, 10.5));
        Assert.Equal(other, DoseIssues<NaInt<long>>([1, 10], 1, 10.5));
        Assert.Equal(other, DoseIssues([1f, 10f], 1, 1e300));
        Assert.Equal(other, DoseIssues([1m, 10m], 1, 1e300));

        // The largest long rounds to 2^63 in the design, but no long can hold the planned dose.
        Assert.Equal(other, DoseIssues([1L, long.MaxValue], 1, Math.ScaleB(1, 63)));
    }

    [Fact]
    public void TwoGridValuesThatAColumnCannotTellApartAreRefused()
    {
        // A 32-bit float holds the same number for both, so the rows cannot show which dose they had.
        Assert.Equal([DuplicateCell, DuplicateCell, MissingCell, MissingCell], DoseIssues([0.1f, 0.1f], 0.1, 0.1 + 1e-12));
        Assert.Empty(DoseIssues([0.1, 0.1 + 1e-12], 0.1, 0.1 + 1e-12));
    }

    [Fact]
    public void ARepeatedPairIsRefusedEvenIfItsKeyIsNew()
    {
        // o8 becomes a second row for C at 12.
        var issues = Refuse(Plan(), Data(Change(7, cell => cell with { Age = 12 })), OriginalRequest);
        Assert.Equal([(DuplicateCell, 8), (MissingCell, null)], issues.Select(issue => (issue.Code, issue.Row)));
        Assert.Equal("Row 8 has 'group' = 'C' and 'age' = 12, and so does row 7.", issues[0].Message);
    }

    [Fact]
    public void ARepeatedKeyIsRefusedEvenIfEveryPairIsNew()
    {
        var issue = Assert.Single(Refuse(Plan(), Data(Change(7, cell => cell with { Id = "o1" })), OriginalRequest));
        Assert.Equal((DuplicateRowKey, 7, "cell"), (issue.Code, issue.Row, issue.Column));

        // The key can identify a participant.
        Assert.Equal("Row 7 has the same key in 'cell' as row 0.", issue.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t")]
    public void ABlankKeyIsRefused(string id)
    {
        var cells = Change(7, cell => cell with { Id = id });
        cells[8] = cells[8] with { Id = id };
        Assert.Equal([(InvalidValue, 7, "cell"), (InvalidValue, 8, "cell")],
            Refuse(Plan(), Data(cells), OriginalRequest).Select(issue => (issue.Code, issue.Row, issue.Column)));
    }

    [Fact]
    public void AnExtraRowIsAnUnexpectedCell()
    {
        var issue = Assert.Single(Refuse(Plan(), Data([.. Original, new("o10", "A", 14, 5, 10)]), OriginalRequest));
        Assert.Equal((UnexpectedCell, 9), (issue.Code, issue.Row));
    }

    [Fact]
    public void AWrongDenominatorIsRefusedEvenIfTheTotalIsRight()
    {
        // The study still has 90 trials, and every count is legal.
        var cells = Change(0, cell => cell with { Trials = 11 });
        cells[8] = cells[8] with { Trials = 9 };
        Assert.Equal(90, cells.Sum(cell => cell.Trials));
        var issues = Refuse(Plan(), Data(cells), OriginalRequest);
        Assert.Equal([(TrialCountMismatch, 0, "trials"), (TrialCountMismatch, 8, "trials")],
            issues.Select(issue => (issue.Code, issue.Row, issue.Column)));
        Assert.Equal("Row 0 has 11 trials, and the expected grid has 10 in each cell.", issues[0].Message);
    }

    [Fact]
    public void RowsInAnotherOrderAreBoundInThatOrder()
    {
        var bound = Plan().Bind(Data([.. Original.Reverse()]), OriginalRequest);
        Assert.Equal(["o9", "o8", "o7", "o6", "o5", "o4", "o3", "o2", "o1"], bound.RowKeys);
        Assert.Equal([8, 6, 4, 7, 5, 3, 4, 3, 2], ((BinomialResponse)bound.Specification.Response).Successes.ToArray());
        Assert.Equal([0, 0, 1, 0, 2, 0], bound.Resolve(Effect).Contrast.RowSpan(0).ToArray());
    }

    [Theory]
    [InlineData(null, "gives no unit")]
    [InlineData("month", "'month'")]
    [InlineData("Year", "'Year'")]
    [InlineData("years", "'years'")]
    public void AUnitMustBeTheOneInThePlan(string? unit, string expected)
    {
        var issue = Assert.Single(Refuse(Plan(), Data(Original, unit: unit), OriginalRequest));
        Assert.Equal((UnitMismatch, "age"), (issue.Code, issue.Column));
        Assert.Contains("'year'", issue.Message, StringComparison.Ordinal);
        Assert.Contains(expected, issue.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("D")]
    [InlineData("c")]
    [InlineData("C ")]
    [InlineData("C\u001b[2J")]
    public void ACategoryMustBeALevelOfThePlan(string group)
    {
        var issues = Refuse(Plan(), Data(Change(7, cell => cell with { Group = group })), OriginalRequest);
        Assert.Equal([(UnexpectedLevel, 7), (MissingCell, null)], issues.Select(issue => (issue.Code, issue.Row)));
        Assert.Equal("Row 7 has a value in 'group' that is not a level in the plan.", issues[0].Message);
    }

    [Fact]
    public void AGroupOfTheGridMustBeALevelOfThePlan()
    {
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C", "D"], [8, 10, 12], 10));
        var issues = Refuse(Plan(), Data(Original), request);
        Assert.Equal([UnexpectedLevel, MissingCell, MissingCell, MissingCell], Codes(issues));
        Assert.Equal("group", issues[0].Column);
    }

    [Fact]
    public void AListOfMissingCellsStopsAndCountsTheRest()
    {
        // The grid has three groups at 5,000 ages, and nine of its cells have a row.
        var grid = BinomialGrid.Create(["A", "B", "C"], [8, 10, 12, .. Enumerable.Range(100, 4_997)], 10);
        var issues = Refuse(Plan(), Data(Original), RunRequest.Original(1).WithExpectedGrid(grid));
        Assert.All(issues, issue => Assert.Equal(MissingCell, issue.Code));
        Assert.InRange(issues.Length, 2_000, 3_000);
        Assert.Equal("No row has 'group' = 'A' and 'age' = 100.", issues[0].Message);
        Assert.Equal(FormattableString.Invariant(
            $"More cells of the expected grid have no row. This list leaves out {14_991 - (issues.Length - 1)} of them."), issues[^1].Message);
    }

    [Fact]
    public void AListOfUnknownGroupsStopsAndCountsTheRest()
    {
        var grid = BinomialGrid.Create(["A", "B", "C", .. Enumerable.Range(0, 5_000).Select(i => $"g{i}")], [8, 10, 12], 10);
        var issues = Refuse(Plan(), Data(Original), RunRequest.Original(1).WithExpectedGrid(grid));
        var groups = issues.Where(issue => issue.Code == UnexpectedLevel).ToArray();
        Assert.All(groups, issue => Assert.Equal("group", issue.Column));
        Assert.InRange(groups.Length, 1_000, 2_000);
        Assert.Equal(FormattableString.Invariant(
            $"More groups of the expected grid are not levels of 'group' in the plan. This list leaves out {5_000 - (groups.Length - 1)} of them."),
            groups[^1].Message);

        // The cells of those groups have a list of their own.
        Assert.Contains("'group' = 'g0' and 'age' = 8", issues[groups.Length].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongNameIsNotRepeatedForEachCell()
    {
        // Each message repeats the name, so a list with all of them would have 500 million characters.
        var grid = BinomialGrid.Create(["A", "B", "C", new string('g', 1_000_000)], [8, 10, 12, .. Enumerable.Range(100, 497)], 10);
        var issues = Refuse(Plan(), Data(Original), RunRequest.Original(1).WithExpectedGrid(grid));
        Assert.InRange(issues.Sum(issue => (long)issue.Message.Length), 1_000_000, 3_000_000);
        Assert.StartsWith("More cells", issues[^1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowMessagesShortenTheNameAndKeepTheColumn()
    {
        var column = "age-" + new string('x', 10_000);
        var frame = Frame(Original);
        frame[1] = Series.Create(Original.Select(_ => double.NaN).ToArray(), name: column);
        var formula = Formula.Binomial("successes", "trials").On(Formula.Intercept + Formula.Continuous<double>(column));
        var plan = AnalysisPlan.Create("p", formula).WithUnit(column, "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With(column, 12d), Profile.Empty.With(column, 10d)));
        var data = StudyData.FromFrame("s", "v1", frame).WithUnit(column, "year");
        var issues = plan.Check(data, RunRequest.Original(1)).Issues;

        Assert.Equal(Original.Length, issues.Count);
        Assert.All(issues, issue =>
        {
            Assert.Equal((MissingValue, column), (issue.Code, issue.Column));
            Assert.Contains("age-", issue.Message, StringComparison.Ordinal);
        });
        Assert.InRange(issues.Sum(issue => issue.Message.Length), 1, 500 * issues.Count);
    }

    [Fact]
    public void GridMessagesShortenARepeatedGroupLabel()
    {
        var label = "arm-" + new string('g', 10_000);
        var rows = Original.Select(cell => cell with { Group = label }).ToArray();
        var group = Formula.Categorical("group", levels: [label, "B"]);
        var formula = Formula.Binomial("successes", "trials").On(Formula.Intercept + Formula.Continuous<double>("age") + group);
        var plan = AnalysisPlan.Create("p", formula).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(Estimand.LogOddsRatio("e", At(12, label), At(10, label)));
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create([label], [8], 10));
        var issues = plan.Check(Data(rows), request).Issues;

        Assert.Equal(2, issues.Count(issue => issue.Code == DuplicateCell));
        Assert.Equal(6, issues.Count(issue => issue.Code == UnexpectedCell));
        Assert.All(issues, issue => Assert.Contains("'arm-", issue.Message, StringComparison.Ordinal));
        Assert.InRange(issues.Sum(issue => issue.Message.Length), 1, 500 * issues.Count);
    }

    [Fact]
    public void AGridOfNumbersThatShareAHashTakesLinearTime()
    {
        // The default hash of a double is its high half XOR its low half.
        var shared = new double[50_000];
        var separate = new double[shared.Length];
        for (var i = 0; i < shared.Length; i++)
        {
            var high = 0x40000000u + (uint)i;
            shared[i] = BitConverter.UInt64BitsToDouble(((ulong)high << 32) | (high ^ 12345));
            separate[i] = BitConverter.UInt64BitsToDouble((ulong)high << 32);
        }

        Assert.Single(shared.Select(value => value.GetHashCode()).Distinct());
        Assert.Equal(separate.Length, separate.Select(value => value.GetHashCode()).Distinct().Count());

        // With the default hash, each number is compared with all those before it, which takes hundreds of times as long.
        TimeRatio.AssertAtMost(4, () => Grid(shared), () => Grid(separate), referenceRuns: 10);

        var data = Data(Original);
        var (sharedGrid, separateGrid) = (Grid(shared), Grid(separate));
        TimeRatio.AssertAtMost(4, () => AssertRefused(sharedGrid), () => AssertRefused(separateGrid), referenceRuns: 10);

        static BinomialGrid Grid(double[] values) => BinomialGrid.Create(["A"], values, 10);

        void AssertRefused(BinomialGrid grid) =>
            Assert.False(Plan().Check(data, RunRequest.Original(1).WithExpectedGrid(grid)).IsValid);
    }

    [Fact]
    public void ACategorySetInTheFrameHasNoEffect()
    {
        // The formula alone would refuse this order of the levels, and this set would accept "a" for "A".
        var frame = Frame(Original);
        frame[2] = Series.Create(Original.Select(cell => cell.Group).ToArray(), name: "group",
            categories: CategorySet.Create(new HashSet<string>(["C", "B", "A"], StringComparer.OrdinalIgnoreCase)));
        Assert.Empty(Accept(Plan(), StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year"), OriginalRequest).Issues);

        frame[2] = Series.Create(["a", .. Original.Skip(1).Select(cell => cell.Group)], name: "group",
            categories: CategorySet.Create(new HashSet<string>(["C", "B", "A"], StringComparer.OrdinalIgnoreCase)));
        Assert.Equal([UnexpectedLevel, MissingCell],
            Codes(Refuse(Plan(), StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year"), OriginalRequest)));
    }

    [Fact]
    public void ACountMustBeLegal()
    {
        Assert.Equal([(InvalidValue, 0, "successes")], Where(Change(0, cell => cell with { Successes = 11 })));
        Assert.Equal([(InvalidValue, 0, "successes")], Where(Change(0, cell => cell with { Successes = -1 })));
        Assert.Equal([(InvalidValue, 0, "trials")], Where(Change(0, cell => cell with { Trials = -10 })));

        static IEnumerable<(RunIssueCode, int?, string?)> Where(Cell[] cells) =>
            Refuse(Plan(), Data(cells), OriginalRequest).Select(issue => (issue.Code, issue.Row, issue.Column));
    }

    [Fact]
    public void EveryBadRowIsReportedInOrder()
    {
        // The formula itself stops at the first bad value.
        var frame = Frame(Original);
        frame[0] = Series.Create(["o1", null!, "o3", "o4", "o5", "o6", "o7", "o1", "o9"], name: "cell");
        frame[1] = Series.Create([double.NaN, 10, 12, double.PositiveInfinity, 10, 12, 8, 10, 12], name: "age");
        frame[2] = Series.Create(["A", "A", null!, "B", "B", "B", "C", "C", "C"], name: "group");
        frame[3] = Series.Create([2, 3, 4, 3, NaInt<int>.Na, 7, 4, 6, 8], name: "successes");
        frame[4] = Series.Create([10, 10, 10, 10, 10, 10.5, 10, 10, double.NaN], name: "trials");
        var age = Formula.Continuous<double>("age", Center.At(10));
        var group = Formula.Categorical("group", levels: ["A", "B", "C"]);
        var plan = AnalysisPlan.Create("p", Formula.Binomial<NaInt<int>, double>("successes", "trials").On(Formula.Intercept + age * group))
            .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell")).WithEstimand(Plan().Estimands[0]);
        var issues = Refuse(plan, StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year"), RunRequest.Original(1));
        Assert.Equal(
        [
            (MissingValue, 1, "cell"), (DuplicateRowKey, 7, "cell"), (MissingValue, 4, "successes"), (InvalidValue, 5, "trials"),
            (MissingValue, 8, "trials"), (MissingValue, 0, "age"), (InvalidValue, 3, "age"), (MissingValue, 2, "group"),
        ], issues.Select(issue => (issue.Code, issue.Row, issue.Column)));
        var error = Assert.Throws<InvalidOperationException>(() =>
            plan.Check(StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year"), RunRequest.Original(1)).ThrowIfInvalid());
        Assert.Contains("MissingValue: Row 1 has no value in 'cell'.", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("There are 3 more in Issues.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AColumnMustExistOnceWithTheRightType()
    {
        for (var i = 0; i < 5; i++)
        {
            var absent = Frame(Original);
            var name = absent[i].Name!;
            absent[i].Name = "other";
            Expect(absent, name, "has no column");

            var repeated = Frame(Original);
            repeated.Add(Series.Create(new int[9]));
            repeated[5].Name = name;
            Expect(repeated, name, "more than one column");

            var dates = Frame(Original);
            dates[i] = Series.Create(new DateTime[9], name: name);
            Expect(dates, name, "no plan can use");
        }

        var wrong = Frame(Original);
        wrong[1] = Series.Create([8, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
        Expect(wrong, "age", "needs values of type Double in the column 'age', and the study has Int32");
        wrong = Frame(Original);
        wrong[2] = Series.Create(new int[9], name: "group");
        Expect(wrong, "group", "needs values of type String");
        wrong = Frame(Original);
        wrong[4] = Series.Create(Original.Select(cell => (long)cell.Trials).ToArray(), name: "trials");
        Expect(wrong, "trials", "needs values of type Int32");
        wrong = Frame(Original);
        wrong[0] = Series.Create(new double[9], name: "cell");
        Expect(wrong, "cell", "text, whole numbers or Boolean values");

        // Numbers with a category set are codes, so an average of them has no meaning.
        wrong = Frame(Original);
        wrong[1] = Series.Create(Original.Select(cell => cell.Age).ToArray(), name: "age", categories: new CategorySet<double>([8, 10, 12]));
        Expect(wrong, "age", "has categories in the column");

        static void Expect(DataFrame frame, string column, string message)
        {
            var data = StudyData.FromFrame("s", "v1", frame);
            data = frame["age"] is null ? data : data.WithUnit("age", "year");
            var issue = Assert.Single(Refuse(Plan(), data, OriginalRequest), issue => issue.Code == ColumnUnavailable);
            Assert.Equal(column, issue.Column);
            Assert.Contains(message, issue.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OtherColumnsAreIgnored()
    {
        var frame = Frame(Original);
        frame.Add(Series.Create(new DateTime[9], name: "visit"));
        frame.Add(Series.Create(new string[9], name: "comment"));
        Assert.Empty(Accept(Plan(), StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year"), OriginalRequest).Issues);
    }

    [Fact]
    public void AKeyCanBeANumber()
    {
        var frame = Frame(Original);
        frame[0] = Series.Create([9L, 8, 7, 6, 5, 4, 3, 2, -1], name: "cell");
        var bound = Plan().Bind(StudyData.FromFrame("s", "v1", frame).WithUnit("age", "year"), OriginalRequest);
        Assert.Equal(["9", "8", "7", "6", "5", "4", "3", "2", "-1"], bound.RowKeys);
    }

    [Fact]
    public void AnIncompletePlanBindsNoStudy()
    {
        var plan = AnalysisPlan.Create("p", ReplicationStudy.Formula(Center.At(10)));
        var issues = Refuse(plan, Data(Original), RunRequest.Original(1));
        Assert.Equal([(PlanIncomplete, "age"), (PlanIncomplete, null), (PlanIncomplete, null)], issues.Select(issue => (issue.Code, issue.Column)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneAgeDoesNotDetermineTheEffectAtAnother(bool allow)
    {
        // Age 10 is the center, so all three age columns are zero.
        var issue = Assert.Single(Refuse(PlanWith(allow), Data([.. Original.Where(cell => cell.Age == 10)]), Request(1, [10], 10)));
        Assert.Equal((EstimandUnsupported, Effect), (issue.Code, issue.EstimandId));
    }

    [Fact]
    public void ExtrapolationNeedsPermissionAndIsReportedWithIt()
    {
        Cell[] cells = [.. Original.Where(cell => cell.Age != 12)];
        var refused = Refuse(PlanWith(allow: false), Data(cells), Request(1, [8, 10], 10));
        Assert.Equal([(OutsideObservedRange, true), (OutsideObservedRange, true)], refused.Select(issue => (issue.Code, issue.IsBlocking)));

        var allowed = Accept(PlanWith(allow: true), Data(cells), Request(1, [8, 10], 10));
        Assert.Equal([(OutsideObservedRange, false), (OutsideObservedRange, false)], allowed.Issues.Select(issue => (issue.Code, issue.IsBlocking)));
        Assert.Equal("The first profile of 'B-A-at-12' has 'age' = 12. The rows with its categories go from 8 to 10. The plan allows this.",
            allowed.Issues[0].Message);
        Assert.StartsWith("The second profile", allowed.Issues[1].Message, StringComparison.Ordinal);

        var bound = PlanWith(allow: true).Bind(Data(cells), Request(1, [8, 10], 10));
        Assert.Equal(2, bound.Notes.Count);
        var effect = bound.Resolve(Effect);
        Assert.True(effect.IsExtrapolation);
        foreach (var support in new[] { effect.First, effect.Second })
        {
            var range = Assert.Single(support.Ranges);
            Assert.Equal((12, 8, 10, false), (range.Value, range.Minimum, range.Maximum, range.IsObserved));
            Assert.False(support.IsObserved);
            Assert.Equal(2, support.RowCount);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMissingGroupIsRefusedUnderEitherPolicy(bool allow)
    {
        // The grid has no group B either, so only the estimand shows that it is needed.
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "C"], [8, 10, 12], 10));
        var issue = Assert.Single(Refuse(PlanWith(allow), Data([.. Original.Where(cell => cell.Group != "B")]), request));
        Assert.Equal((RequiredGroupMissing, "group", Effect), (issue.Code, issue.Column, issue.EstimandId));
        Assert.Contains("'group' = 'B'", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AGroupThatNoEstimandNeedsCanBeAbsent()
    {
        // The coefficients of C cannot be estimated, and the effect of B can. A method can still refuse a design like this.
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "B"], [8, 10, 12], 10));
        Assert.Empty(Accept(Plan(), Data([.. Original.Where(cell => cell.Group != "C")]), request).Issues);
    }

    [Fact]
    public void TheRangeIsThatOfEachGroupAndNotOfTheStudy()
    {
        // A was observed at 12 and B only up to 10.
        Cell[] cells = [.. Original.Where(cell => cell.Id != "o6")];
        var issues = Refuse(WithoutGrid(Plan().Estimands[0]), Data(cells), RunRequest.Original(1));
        var issue = Assert.Single(issues);
        Assert.StartsWith("The first profile", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowsWithoutTrialsShowNothing()
    {
        // Group B has rows at three ages and trials at only two of them, then at none.
        var plan = WithoutGrid(Plan().Estimands[0]);
        Assert.Equal([OutsideObservedRange], Codes(Refuse(plan,
            Data(Change(5, cell => cell with { Successes = 0, Trials = 0 })), RunRequest.Original(1))));
        Assert.Equal([RequiredGroupMissing], Codes(Refuse(plan,
            Data([.. Original.Select(cell => cell.Group == "B" ? cell with { Successes = 0, Trials = 0 } : cell)]), RunRequest.Original(1))));
        Assert.Equal([RequiredGroupMissing, RequiredGroupMissing], Codes(Refuse(plan,
            Data([.. Original.Select(cell => cell with { Successes = 0, Trials = 0 })]), RunRequest.Original(1))));
    }

    [Fact]
    public void APairOfCategoriesThatNoRowHasIsAnExtrapolation()
    {
        // Rows cover every group and site but not B in the south. Without an interaction the effect can still be estimated.
        var frame = new DataFrame
        {
            Series.Create(["1", "2", "3"], name: "cell"),
            Series.Create(["A", "B", "A"], name: "group"),
            Series.Create(["north", "north", "south"], name: "site"),
            Series.Create([1, 2, 3], name: "successes"),
            Series.Create([5, 5, 5], name: "trials"),
        };
        var formula = Formula.Binomial("successes", "trials").On(Formula.Intercept +
            Formula.Categorical("group", levels: ["A", "B"]) + Formula.Categorical("site", levels: ["north", "south"]));
        var effect = Estimand.LogOddsRatio("e", Profile.Empty.With("group", "B").With("site", "south"),
            Profile.Empty.With("group", "A").With("site", "south"));
        var plan = AnalysisPlan.Create("p", formula).WithSample(SampleRule.RequireComplete("cell"));
        var data = StudyData.FromFrame("s", "v1", frame);
        var issue = Assert.Single(Refuse(plan.WithEstimand(effect), data, RunRequest.Original(1)));
        Assert.Equal(OutsideObservedRange, issue.Code);
        Assert.Contains("group = 'B' and site = 'south'", issue.Message, StringComparison.Ordinal);

        var bound = plan.WithEstimand(effect.AllowExtrapolation()).Bind(data, RunRequest.Original(1)).Resolve("e");
        Assert.Equal((0, 0), (bound.First.RowCount, bound.First.Ranges.Count));
        Assert.Equal((1, true), (bound.Second.RowCount, bound.Second.IsObserved));
        Assert.True(bound.IsExtrapolation);
    }

    [Fact]
    public void ADivisorCannotBeLearnedFromAColumnThatDoesNotVary()
    {
        var age = Formula.Continuous<double>("age", Center.Mean, Scale.SampleStandardDeviation);
        var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + age))
            .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With("age", 11d), Profile.Empty.With("age", 10d)));
        Assert.Equal([DesignUnavailable], Codes(Refuse(plan, Data([.. Original.Where(cell => cell.Age == 10)]), RunRequest.Original(1))));
    }

    [Fact]
    public void ProfilesThatTheDesignCannotTellApartAreRefused()
    {
        // The center removes the difference between the two ages.
        var plan = ReplicationStudy.Plan(Center.At(1e20), Estimand.LogOddsRatio("e", At(12, "A"), At(8, "A")));
        var issue = Assert.Single(Refuse(plan, Data(Original), OriginalRequest));
        Assert.Equal((EstimandUnsupported, "e"), (issue.Code, issue.EstimandId));
    }

    [Fact]
    public void LargeNumbersDoNotHideThatTheRowsLackAnAnswer()
    {
        // In each row x2 is x1 - x0. The weights are -3, 5 and 1, and the rows allow only 8 for the last. The mismatch is small
        // next to the numbers in the rows, and it is not rounding.
        var frame = new DataFrame
        {
            Series.Create(["1", "2", "3"], name: "cell"),
            Series.Create([1, 2, 3], name: "successes"),
            Series.Create([5, 5, 5], name: "trials"),
            Series.Create([3d, 1, 0], name: "x0"),
            Series.Create([3_000_003d, 1_000_002, 0], name: "x1"),
            Series.Create([3_000_000d, 1_000_001, 0], name: "x2"),
        };
        var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept +
                Formula.Continuous<double>("x0") + Formula.Continuous<double>("x1") + Formula.Continuous<double>("x2")))
            .WithUnit("x0", "1").WithUnit("x1", "1").WithUnit("x2", "1").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("no", At(-1, 2, 1), At(2, -3, 0)).AllowExtrapolation())
            .WithEstimand(Estimand.LogOddsRatio("yes", At(-1, 2, 8), At(2, -3, 0)).AllowExtrapolation());
        var data = StudyData.FromFrame("s", "v1", frame).WithUnit("x0", "1").WithUnit("x1", "1").WithUnit("x2", "1");
        var issue = Assert.Single(Refuse(plan, data, RunRequest.Original(1)));
        Assert.Equal((EstimandUnsupported, "no"), (issue.Code, issue.EstimandId));

        static Profile At(double x0, double x1, double x2) => Profile.Empty.With("x0", x0).With("x1", x1).With("x2", x2);
    }

    [Fact]
    public void ManyRowsDetermineTheEstimand()
    {
        // The ages have no center and lie close together, so the sums over all the rows round. Each group has thousands of rows,
        // and they determine both of its coefficients.
        var random = new Philox(2);
        var ages = Enumerable.Range(0, 50_000).Select(_ => 1000 + random.NextDouble()).ToArray();
        var groups = ages.Select(_ => (int)(8 * random.NextDouble())).ToArray();
        var formula = Formula.Binomial("y", "n").On(Formula.Intercept
            + Formula.Continuous<double>("age") * Formula.Categorical("group", Coding.Treatment(0), [0, 1, 2, 3, 4, 5, 6, 7]));
        var plan = AnalysisPlan.Create("p", formula).WithUnit("age", "day").WithSample(SampleRule.RequireComplete("id"))
            .WithEstimand(Estimand.LogOddsRatio("e", At(1), At(2)));
        Accept(plan, StudyData.FromFrame("s", "v1", People(ages, groups)).WithUnit("age", "day"), RunRequest.Original(1));

        static Profile At(int group) => Profile.Empty.With("age", 1000.5).With("group", group);
    }

    [Fact]
    public void TheMemoryToCheckAnEstimandDoesNotDependOnTheRows()
    {
        // Someone else can write a plan with many estimands. Reading all the rows for each one takes minutes.
        var few = PerEstimand(100);
        Assert.InRange(PerEstimand(5000), 0, 2 * few);

        static long PerEstimand(int rows) => (Allocated(rows, 60) - Allocated(rows, 20)) / 40;

        static long Allocated(int rows, int estimands)
        {
            var plan = AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept
                    + Formula.Continuous<double>("age") * Formula.Categorical("group", Coding.Treatment(0), [0, 1])))
                .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("id"));
            for (var i = 0; i < estimands; i++)
            {
                plan = plan.WithEstimand(Estimand.LogOddsRatio($"e{i}",
                    Profile.Empty.With("age", 0.5).With("group", 1), Profile.Empty.With("age", 0.5).With("group", 0)));
            }

            var ages = Enumerable.Range(0, rows).Select(i => i / 2 % 2 * 1.0).ToArray();
            var data = StudyData.FromFrame("s", "v1", People(ages, [.. Enumerable.Range(0, rows).Select(i => i % 2)])).WithUnit("age", "year");
            Accept(plan, data, RunRequest.Original(1));
            return AllocationCounter.Allocated(() => plan.Check(data, RunRequest.Original(1)));
        }
    }

    [Fact]
    public void LevelsThatNoRowHasTakeLittleMemoryInTheCheck()
    {
        // The categories have 3,600 pairs of levels, and the rows have three of them. The design has a column of zeros
        // for almost all of the others. Factoring those columns takes several times the memory of the design, and
        // seconds.
        var levels = Enumerable.Range(0, 60).Select(i => $"k{i}").ToArray();
        var rows = Enumerable.Range(0, 399).ToArray();
        var frame = new DataFrame
        {
            Series.Create(rows, name: "cell"),
            Series.Create([.. rows.Select(_ => 1)], name: "successes"),
            Series.Create([.. rows.Select(_ => 2)], name: "trials"),
            Series.Create([.. rows.Select(row => row % 3 == 2 ? "k1" : "k0")], name: "g"),
            Series.Create([.. rows.Select(row => row % 3 == 1 ? "k1" : "k0")], name: "h"),
        };
        var g = Formula.Categorical("g", Coding.Treatment("k0"), levels);
        var h = Formula.Categorical("h", Coding.Treatment("k0"), levels);
        var data = StudyData.FromFrame("s", "v1", frame);
        var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + (g * h)))
            .WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("yes", At("k0", "k1"), At("k1", "k0")));
        var bound = plan.Bind(data, RunRequest.Original(1));
        var no = Estimand.LogOddsRatio("no", At("k1", "k1"), At("k0", "k0")).AllowExtrapolation();
        var issue = Assert.Single(Refuse(plan.WithEstimand(no), data, RunRequest.Original(1)));
        Assert.Equal((EstimandUnsupported, "no"), (issue.Code, issue.EstimandId));

        var (design, contrast) = (bound.Specification.Design, bound.Resolve("yes").Contrast);
        var bytes = AllocationCounter.Allocated(() => new RowSpace(design, rows).Contains(contrast));
        Assert.InRange(bytes, 1, (long)design.RowCount * design.ColumnCount * sizeof(double) / 10);

        static Profile At(string g, string h) => Profile.Empty.With("g", g).With("h", h);
    }

    [Fact]
    public void RowsWithOnlyZerosDetermineNothing()
    {
        // With no intercept, the only column of the design is zero in every row.
        var (one, zero) = (Profile.Empty.With("age", 1d), Profile.Empty.With("age", 0d));
        var plan = AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Continuous<double>("age")))
            .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("id"))
            .WithEstimand(Estimand.LogOddsRatio("e", one, zero).AllowExtrapolation());
        var data = StudyData.FromFrame("s", "v1", People([0, 0, 0], [0, 1, 0])).WithUnit("age", "year");
        var issue = Assert.Single(Refuse(plan, data, RunRequest.Original(1)));
        Assert.Equal(EstimandUnsupported, issue.Code);
        Assert.StartsWith("The rows do not determine", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OneMissingRowCanStopOneEstimandAndNotAnother()
    {
        // Two groups at one age and one group at three. The two estimands are checked in the order of the plan.
        Cell[] cells = [Original[1], Original[6], Original[7], Original[8]];
        var plan = WithoutGrid(Plan().Estimands[0])
            .WithEstimand(Estimand.LogOddsRatio("C-by-age", At(12, "C"), At(8, "C")))
            .WithEstimand(Estimand.LogOddsRatio("A-by-age", At(12, "A"), At(8, "A")).AllowExtrapolation());
        var issues = Refuse(plan, Data(cells), RunRequest.Original(1));
        Assert.Equal([(RequiredGroupMissing, Effect), (EstimandUnsupported, "A-by-age")], issues.Select(issue => (issue.Code, issue.EstimandId)));
    }

    [Fact]
    public void AMessageHasNoControlCharacters()
    {
        // Someone else can write the plan, and a terminal can act on a control character.
        var plan = AnalysisPlan.Create("p", Formula.Binomial("y\u001b[2J", "n").On(Formula.Intercept + Formula.Continuous<double>("x\r")))
            .WithSample(SampleRule.RequireComplete("k\u0007"))
            .WithEstimand(Estimand.LogOddsRatio("e\n", Profile.Empty.With("x\r", 1d), Profile.Empty.With("x\r", 0d)));
        var issues = Refuse(plan, Data(Original), RunRequest.Original(1));
        Assert.Equal(5, issues.Length);
        Assert.All(issues, issue => Assert.DoesNotContain(issue.Message, char.IsControl));
        Assert.Contains("'y\\u001B[2J'", issues[2].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    public void TheIssuesDoNotDependOnTheCulture(string culture)
    {
        Cell[] cells = [.. Original.Where(cell => cell.Id != "o8").Append(new("o1", "A", 1234.5, -1, 10))];
        var expected = Messages();
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(expected, Messages());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        Assert.Contains(expected, message => message.Contains("1234.5", StringComparison.Ordinal));

        string[] Messages() => [.. Plan().Check(Data(cells), OriginalRequest).Issues.Select(issue => issue.ToString())];
    }

    // Two groups at two doses, and the grid for them. The plan compares the groups at the first dose.
    private static RunIssueCode[] DoseIssues<T>(T[] doses, params double[] planned) where T : struct, INumberBase<T>
    {
        var frame = new DataFrame
        {
            Series.Create(["1", "2", "3", "4"], name: "cell"),
            Series.Create(["A", "A", "B", "B"], name: "group"),
            Series.Create([doses[0], doses[1], doses[0], doses[1]], name: "dose"),
            Series.Create([1, 2, 2, 3], name: "successes"),
            Series.Create([5, 5, 5, 5], name: "trials"),
        };
        var at = Profile.Empty.With("dose", doses[0]);
        var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept +
                Formula.Continuous<T>("dose") + Formula.Categorical("group", levels: ["A", "B"])))
            .WithUnit("dose", "mg").WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "dose", "trials"))
            .WithEstimand(Estimand.LogOddsRatio("e", at.With("group", "B"), at.With("group", "A")));
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "B"], planned, 5));
        return [.. Codes(plan.Check(StudyData.FromFrame("s", "v1", frame).WithUnit("dose", "mg"), request).Issues)];
    }

    // One trial for each person.
    private static DataFrame People(double[] ages, int[] groups) =>
    [
        Series.Create([.. Enumerable.Range(0, ages.Length)], name: "id"),
        Series.Create(ages, name: "age"),
        Series.Create(groups, name: "group"),
        Series.Create([.. groups.Select((group, i) => (group + i) % 2)], name: "y"),
        Series.Create([.. groups.Select(_ => 1)], name: "n"),
    ];

    private static AnalysisPlan PlanWith(bool allow) =>
        allow ? Plan(effect: Plan().Estimands[0].AllowExtrapolation()) : Plan();

    private static AnalysisPlan WithoutGrid(Estimand effect) =>
        AnalysisPlan.Create("p", ReplicationStudy.Formula(Center.At(10))).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell")).WithEstimand(effect);

    private static Cell[] Change(int row, Func<Cell, Cell> change)
    {
        var cells = Original;
        cells[row] = change(cells[row]);
        return cells;
    }

    private static IEnumerable<RunIssueCode> Codes(IEnumerable<RunIssue> issues) => issues.Select(issue => issue.Code);

    private static PlanCheck Accept(AnalysisPlan plan, StudyData data, RunRequest request)
    {
        var check = plan.Check(data, request);
        Assert.True(check.IsValid, string.Join("\n", check.Issues));
        check.ThrowIfInvalid();
        Assert.Equal(check.Issues.Select(issue => issue.ToString()), plan.Bind(data, request).Notes.Select(issue => issue.ToString()));
        return check;
    }

    // Returns the blocking issues, after a check that Bind refuses them too.
    private static RunIssue[] Refuse(AnalysisPlan plan, StudyData data, RunRequest request)
    {
        var check = plan.Check(data, request);
        Assert.False(check.IsValid);
        var expected = Assert.Throws<InvalidOperationException>(check.ThrowIfInvalid);
        Assert.Equal(expected.Message, Assert.Throws<InvalidOperationException>(() => plan.Bind(data, request)).Message);
        return [.. check.Issues.Where(issue => issue.IsBlocking)];
    }
}
