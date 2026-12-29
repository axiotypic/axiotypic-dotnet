// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Modeling;

public sealed class PlanDifferenceTests
{
    /// <summary>The text of the streams of the NUTS method in the plan of the example.</summary>
    internal const string NutsStreams = "{\n        \"scheme\": \"philox4x64-10-v1\",\n        \"operation\": \"bayesianFit\",\n        \"count\": 4\n      }";

    // One change to the text of the plan, and the difference that it makes.
    public static TheoryData<string, string, PlanPart, string?, string?, string?, string?> OneChange => new()
    {
        { "\"task-success-v1\"", "\"v2\"", PlanPart.Id, null, null, "\"task-success-v1\"", "\"v2\"" },
        { "\"name\": \"successes\"", "\"name\": \"passes\"", PlanPart.Response, null, "successes.name", "\"successes\"", "\"passes\"" },
        { "\"intercept\": true", "\"intercept\": false", PlanPart.Intercept, null, null, "true", "false" },
        { "\"center\": 10", "\"center\": \"mean\"", PlanPart.Input, "age", "center", "10", "\"mean\"" },
        { "\"divisor\": 1", "\"divisor\": 0.5", PlanPart.Input, "age", "divisor", "1", "0.5" },
        { "\"reference\": 0", "\"reference\": 2", PlanPart.Input, "group", "reference", "0", "2" },
        { "\"C\"\n", "\"C\",\n\"D\"\n", PlanPart.Input, "group", "keys", """["A","B","C"]""", """["A","B","C","D"]""" },
        { "],\n    [\n      \"age\",\n      \"group\"\n    ]", "]", PlanPart.Term, "age:group", null, """["age","group"]""", null },
        { "\"unit\": \"year\"", "\"unit\": \"month\"", PlanPart.Unit, "age", "unit", "\"year\"", "\"month\"" },
        { "\"key\": \"cell\"", "\"key\": \"row\"", PlanPart.Sample, null, "key", "\"cell\"", "\"row\"" },
        { "\"allowExtrapolation\": false", "\"allowExtrapolation\": true", PlanPart.Estimand, "B-A-at-12", "allowExtrapolation", "false", "true" },
        { "\"group\": \"B\"", "\"group\": \"C\"", PlanPart.Estimand, "B-A-at-12", "first.group", "\"B\"", "\"C\"" },
        { "\"wald-logit\"", "\"score-logit\"", PlanPart.Method, "wald", "kind", "\"wald-logit\"", "\"score-logit\"" },
        { "\"priorStandardDeviation\": 1", "\"priorStandardDeviation\": 2", PlanPart.Method, "nuts", "settings.priorStandardDeviation", "1", "2" },
        { "\"priorMean\": 0", "\"priorMean\": \"0\"", PlanPart.Method, "nuts", "settings.priorMean", "0", "\"0\"" },
        { "\"draws\": 2000,", "\"draws\": 2000, \"thin\": 3,", PlanPart.Method, "nuts", "settings.thin", null, "3" },
        { "\"maxIterations\": 50,", "", PlanPart.Method, "wald", "settings.maxIterations", "50", null },
        { "\"count\": 4", "\"count\": 2", PlanPart.Method, "nuts", "streams.count", "4", "2" },
        {
            NutsStreams, "\"unknown\"", PlanPart.Method, "nuts", "streams",
            """{"scheme":"philox4x64-10-v1","operation":"bayesianFit","count":4}""", "\"unknown\""
        },
    };

    [Theory]
    [MemberData(nameof(OneChange))]
    public void OneChangeGivesOneDifference(string old, string replacement, PlanPart part, string? name, string? field, string? earlier, string? later)
    {
        var (first, second) = (Plan(), Change((old, replacement)));
        var found = Assert.Single(PlanDifference.Find(first, second));
        Assert.Equal((part, name, field, earlier, later), (found.Part, found.Name, found.Field, found.Earlier, found.Later));

        var back = Assert.Single(PlanDifference.Find(second, first));
        Assert.Equal((part, name, field, later, earlier), (back.Part, back.Name, back.Field, back.Earlier, back.Later));
    }

    [Fact]
    public void EveryPartOfAPlanIsCompared()
    {
        var plan = Plan();
        var extended = plan.WithPopulation(PopulationTarget.Create("rate", "Census 2025", "visit",
            PopulationPrediction.ProbabilityPerTrial, new PopulationCell(At(12, "A"), 1)));
        var added = Assert.Single(PlanDifference.Find(plan, extended));
        Assert.Equal(Enum.GetValues<PlanPart>(), OneChange.Select(row => row.Data.Item3).Append(added.Part).Distinct());

        // A new field of the file needs a place in the comparison, or a change to it would go unseen.
        using var file = PlanFormat.Parse(extended);
        Assert.Equal(["format", "version", "id", "response", "intercept", "inputs", "terms", "units", "sample", "estimands", "methods", "population"],
            file.RootElement.EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public void OnlyPlansWithTheSameFileHaveNoDifference()
    {
        AnalysisPlan[] plans = [Plan(), .. OneChange.Select(row => Change((row.Data.Item1, row.Data.Item2)))];
        foreach (var first in plans)
        {
            Assert.Empty(PlanDifference.Find(first, first));
            Assert.Empty(PlanDifference.Find(first, Load(Text(first))));
            Assert.All(plans.Where(second => second != first), second => Assert.NotEmpty(PlanDifference.Find(first, second)));
        }
    }

    [Fact]
    public void AReversedEstimandHasBothProfiles()
    {
        var reversed = Plan(effect: Estimand.LogOddsRatio(Effect, At(12, "A"), At(12, "B")));
        Assert.Equal(["estimand 'B-A-at-12', first.group: changed from \"B\" to \"A\"", "estimand 'B-A-at-12', second.group: changed from \"A\" to \"B\""],
            Show(Plan(), reversed));
    }

    [Fact]
    public void AWholePartCanBeAddedOrRemoved()
    {
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10)));
        var sample = plan.WithSample(SampleRule.RequireComplete("cell"));
        Assert.Equal(["""sample: added {"key":"cell"}"""], Show(plan, sample));
        Assert.Equal(["""sample: removed {"key":"cell"}"""], Show(sample, plan));
        Assert.Equal(["""sample, grid: added {"group":"group","value":"age","trials":"trials"}"""],
            Show(sample, plan.WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))));
        Assert.Equal(["""unit 'age': added {"column":"age","unit":"year"}"""], Show(plan, plan.WithUnit("age", "year")));

        var more = Plan().WithMethod(MethodSpec.Create("m", "k", 1, Effect));
        Assert.Equal("""{"id":"m","kind":"k","version":1,"estimands":["B-A-at-12"],"settings":{}}""", Assert.Single(PlanDifference.Find(Plan(), more)).Later);
    }

    [Fact]
    public void OnlyTheOrderOfWhatBothPlansHaveIsCompared()
    {
        var first = Methods("a", "b", "c");
        var found = Assert.Single(PlanDifference.Find(first, Methods("c", "a", "b")));
        Assert.Equal((PlanPart.Method, null, "order", """["a","b","c"]""", """["c","a","b"]"""), (found.Part, found.Name, found.Field, found.Earlier, found.Later));

        // A new method in the middle does not change the order of the others.
        Assert.Equal(["x"], PlanDifference.Find(first, Methods("a", "x", "b", "c")).Select(difference => difference.Name));
        Assert.Equal([("a", null), ("x", null), (null, "order")],
            PlanDifference.Find(first, Methods("c", "x", "b")).Select(difference => (difference.Name, difference.Field)));

        static AnalysisPlan Methods(params string[] names) => names.Aggregate(
            AnalysisPlan.Create("p", Formula(Center.At(10))).WithEstimand(Plan().Estimands[0]),
            (plan, name) => plan.WithMethod(MethodSpec.Create(name, "k", 1, Effect)));
    }

    [Fact]
    public void TwoTermsCanLookTheSame()
    {
        // Both interactions have the name "a:b:c".
        var (a, bc) = (Modeling.Formula.Continuous<double>("a"), Modeling.Formula.Continuous<double>("b:c"));
        var (ab, c) = (Modeling.Formula.Continuous<double>("a:b"), Modeling.Formula.Continuous<double>("c"));
        var mains = Modeling.Formula.Intercept + a + bc + ab + c;
        var terms = mains + (a * bc);
        var first = AnalysisPlan.Create("p", Modeling.Formula.Binomial("s", "n").On(terms));
        var second = AnalysisPlan.Create("p", Modeling.Formula.Binomial("s", "n").On(terms + (ab * c)));
        var found = Assert.Single(PlanDifference.Find(first, second));
        Assert.Equal((PlanPart.Term, "a:b:c", null, """["a:b","c"]"""), (found.Part, found.Name, found.Earlier, found.Later));

        var reversed = AnalysisPlan.Create("p", Modeling.Formula.Binomial("s", "n").On(mains + (ab * c) + (a * bc)));
        var order = Assert.Single(PlanDifference.Find(second, reversed));
        Assert.Equal((PlanPart.Term, "order"), (order.Part, order.Field));
        Assert.Equal("""[["a"],["b:c"],["a:b"],["c"],["a","b:c"],["a:b","c"]]""", order.Earlier);
        Assert.Equal("""[["a"],["b:c"],["a:b"],["c"],["a:b","c"],["a","b:c"]]""", order.Later);
    }

    [Fact]
    public void DirectionControlsCannotChangeTheOrderOfADescription()
    {
        const string Name = "x\u202Ey";
        Assert.Equal(@"x\u202Ey = 'a\u2069b'", Profile.Empty.With(Name, "a\u2069b").ToString());
        Assert.Equal("x = '😀\uFFFD'", Profile.Empty.With("x", "😀\uD800").ToString());
        Assert.Equal(@"MissingValue: x\u202Ey", new RunIssue(RunIssueCode.MissingValue, Name).ToString());
        var added = Assert.Single(PlanDifference.Find(Plan(), Plan().WithMethod(MethodSpec.Create(Name, "k", 1, Effect))));
        Assert.StartsWith(@"method 'x\u202Ey': added ", added.ToString(), StringComparison.Ordinal);
        Assert.Equal(Name, added.Name);
    }

    [Fact]
    public void ADescriptionIsShortAndHasNoControlCharacters()
    {
        var plan = Plan().WithMethod(MethodSpec.Create("\u001b[31m", "k", 1, Effect));
        var changed = Plan().WithMethod(MethodSpec.Create("\u001b[31m", new string('x', 100), 1, Effect));
        var found = Assert.Single(PlanDifference.Find(plan, changed));
        Assert.Equal("\u001b[31m", found.Name);
        Assert.Equal($"method '\\u001B[31m', kind: changed from \"k\" to \"{new string('x', 59)}...", found.ToString());

        // The cut must not leave half of a surrogate pair, because a file cannot hold that.
        var name = new string('x', 59) + "\ud83d\ude00";
        var added = Assert.Single(PlanDifference.Find(Plan(), Plan().WithMethod(MethodSpec.Create(name, "k", 1, Effect))));
        Assert.StartsWith($"method '{new string('x', 59)}...': added ", added.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ADescriptionShowsWhereLongListsDiffer()
    {
        // Both lists have the same first 60 characters.
        string[] levels = [.. Enumerable.Range(1, 12).Select(i => $"school-{i:00}")];
        Assert.Equal(["""input 'school', keys: changed from ...hool-11","school-12"] to ...hool-11","school-12","school-13"]"""],
            Show(Schools(levels), Schools([.. levels, "school-13"])));

        static AnalysisPlan Schools(string[] levels) => AnalysisPlan.Create("p", Modeling.Formula.Binomial("s", "n")
            .On(Modeling.Formula.Intercept + Modeling.Formula.Categorical("school", Coding.Treatment(levels[0]), levels)));
    }

    [Theory]
    [InlineData(57, "\"", 57)]
    [InlineData(58, "...", 20)]
    [InlineData(500, "...", 20)]
    public void ADescriptionKeepsTheStartIfItShowsTheDifference(int same, string start, int shown)
    {
        var (first, second) = (Named(new string('x', same)), Named(new string('x', same) + new string('y', 100)));
        var (context, rest) = (start + new string('x', shown), 60 - shown - (start == "\"" ? 1 : 0));
        Assert.Equal([$"id: changed from {context}\" to {context}{new string('y', rest)}..."], Show(first, second));

        static AnalysisPlan Named(string name) => AnalysisPlan.Create(name, Formula(Center.At(10)));
    }

    [Fact]
    public void BothPlansAreNeeded()
    {
        Assert.Throws<ArgumentNullException>("earlier", () => PlanDifference.Find(null!, Plan()));
        Assert.Throws<ArgumentNullException>("later", () => PlanDifference.Find(Plan(), null!));
    }

    /// <summary>Makes the plan of the example with some of its text changed. Each piece of text changes in its first place.</summary>
    internal static AnalysisPlan Change(params (string Old, string Replacement)[] changes)
    {
        var text = Text(Plan());
        foreach (var (old, replacement) in changes)
        {
            var start = text.IndexOf(old, StringComparison.Ordinal);
            Assert.True(start >= 0, old);
            text = string.Concat(text.AsSpan(0, start), replacement, text.AsSpan(start + old.Length));
        }

        return Load(text);
    }

    private static IEnumerable<string> Show(AnalysisPlan earlier, AnalysisPlan later) =>
        PlanDifference.Find(earlier, later).Select(difference => difference.ToString());

    private static string Text(AnalysisPlan plan)
    {
        using var stream = new MemoryStream();
        plan.Save(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static AnalysisPlan Load(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return AnalysisPlan.Load(stream);
    }
}
