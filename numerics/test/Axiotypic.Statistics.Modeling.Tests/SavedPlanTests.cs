// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Modeling;

public sealed class SavedPlanTests
{
    // Handwritten plans from versions 1 and 2. Every later version of the library must still read both.
    private static readonly string s_versionOne = ReadFile("study.plan.v1.json");
    private static readonly string s_current = ReadFile("study.plan.json");

    [Fact]
    public void AFileHasTheDocumentedText() => Assert.Equal(s_current, Text(ReplicationStudy.Plan()));

    [Fact]
    public void AFileOfVersionOneHasNoMethods()
    {
        var plan = Load(s_versionOne);
        Assert.Empty(plan.Methods);

        // A plan without a population is saved in version two.
        var expected = s_current[..s_current.IndexOf("  \"methods\": [", StringComparison.Ordinal)] + "  \"methods\": []\n}\n";
        Assert.Equal(expected, Text(plan));
        AssertInvalid("UnknownField", s_current.Replace("\"version\": 2", "\"version\": 1", StringComparison.Ordinal));
        AssertInvalid("MissingField", s_versionOne.Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal));
    }

    [Fact]
    public void AFileSaysThatItHoldsAPlan()
    {
        // A plan has no field for training data.
        Check(1, s_versionOne);
        Check(2, s_current);
        Check(3, Text(ReplicationStudy.Plan().WithPopulation(PopulationTarget.Create("rate", "Census 2025", "visit",
            PopulationPrediction.ProbabilityPerTrial, new PopulationCell(Profile.Empty.With("age", 12d).With("group", "A"), 1)))));

        static void Check(int version, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            using var stream = new MemoryStream(bytes);
            var info = SavedFileInfo.Read(stream);
            Assert.Equal(("axiotypic.analysis-plan", version, null, bytes.Length),
                (info.Format, info.Version, info.TrainingData, info.Length));
        }
    }

    [Theory]
    [InlineData("study.plan.v1.json")]
    [InlineData("study.plan.json")]
    public void ALoadedPlanBindsBothStudiesInTheSameWay(string name)
    {
        var saved = ReplicationStudy.Plan();
        var loaded = Load(ReadFile(name));
        Assert.Equal(("task-success-v1", "year"), (loaded.Id, loaded.Units["age"]));
        Assert.Equal(("cell", "group", "age", "trials"),
            (loaded.Sample!.KeyColumn, loaded.Sample.GroupColumn, loaded.Sample.ValueColumn, loaded.Sample.TrialsColumn));
        var effect = Assert.Single(loaded.Estimands);
        Assert.Equal(("B-A-at-12", "age = 12 and group = 'B'", "age = 12 and group = 'A'", false),
            (effect.Id, effect.First.ToString(), effect.Second.ToString(), effect.AllowsExtrapolation));

        foreach (var (cells, request) in new[]
        {
            (ReplicationStudy.Original, ReplicationStudy.OriginalRequest),
            (ReplicationStudy.Replication, ReplicationStudy.ReplicationRequest),
        })
        {
            var expected = saved.Bind(ReplicationStudy.Data(cells), request);
            var actual = loaded.Bind(ReplicationStudy.Data(cells), request);
            Assert.Equal(cells.Length, actual.Specification.Design.RowCount);
            for (var row = 0; row < cells.Length; row++)
            {
                Assert.Equal(expected.Specification.Design.RowSpan(row).ToArray(), actual.Specification.Design.RowSpan(row).ToArray());
            }

            Assert.Equal(expected.Specification.Design.Schema.Columns.Select(column => column.DisplayName),
                actual.Specification.Design.Schema.Columns.Select(column => column.DisplayName));
            Assert.Equal(expected.Resolve("B-A-at-12").Contrast.RowSpan(0).ToArray(), actual.Resolve("B-A-at-12").Contrast.RowSpan(0).ToArray());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoadedPlanAppliesItsPermissionToExtrapolate(bool isAllowed)
    {
        // The estimand is at age 12. Ages 8 and 10 determine it, and it lies outside them. Age 10 alone does not determine it.
        var effect = ReplicationStudy.Plan().Estimands[0];
        var plan = Load(Text(ReplicationStudy.Plan(effect: isAllowed ? effect.AllowExtrapolation() : effect)));
        Assert.Equal(isAllowed, plan.Estimands[0].AllowsExtrapolation);

        var issues = Check(8, 10);
        Assert.NotEmpty(issues);
        Assert.All(issues, issue => Assert.Equal((RunIssueCode.OutsideObservedRange, !isAllowed), (issue.Code, issue.IsBlocking)));
        Assert.Contains(Check(10), issue => issue is { Code: RunIssueCode.EstimandUnsupported, IsBlocking: true });
        Assert.Empty(Check(8, 10, 12));

        IReadOnlyList<RunIssue> Check(params double[] ages) => plan.Check(
            ReplicationStudy.Data([.. ReplicationStudy.Original.Where(cell => ages.Contains(cell.Age))]), ReplicationStudy.Request(1, ages, 10)).Issues;
    }

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    private static readonly Dictionary<string, Func<AnalysisPlan>> s_examples = new(StringComparer.Ordinal)
    {
        ["no other parts"] = () => AnalysisPlan.Create("p", ReplicationStudy.Formula(Center.At(-0.0))),
        ["a rule without a grid"] = () => AnalysisPlan.Create("p", ReplicationStudy.Formula(Center.At(0.1))).WithSample(SampleRule.RequireComplete("k")),
        ["learned values"] = () => AnalysisPlan.Create("p", Formula.Binomial<long, NaFloat<double>>("y", "n")
            .On(Formula.Continuous<float>("b", Center.Mean, Scale.SampleStandardDeviation) + Formula.Continuous<NaInt<int>>("a", default, Scale.By(1e-300))))
            .WithUnit("b", "1").WithUnit("a", "m/s\u00b2"),
        ["every coding"] = () => AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(
            Formula.Categorical("t", Coding.Treatment(2), [1, 2, 3]) + Formula.Categorical("s", Coding.Sum(), [false, true]) +
            Formula.Categorical("d", Coding.Indicators(), ["x", "y"]))),
        ["a product before its inputs"] = () => AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept +
            Formula.Interaction(Formula.Continuous<double>("x"), Formula.Categorical("g", levels: ["a", "b"])) +
            Formula.Categorical("g", levels: ["a", "b"]) + Formula.Continuous<double>("x"), Link.Logit)),
        ["escapes"] = () => AnalysisPlan.Create("\u03b1 \"<\\\n\u001b", Formula.Binomial("y'", "n&").On(
            Formula.Categorical("g\u00e9", Coding.Treatment("\ud83d\ude00"), ["", " ", "e\u0301", "\u00e9", "\ud83d\ude00"])))
            .WithEstimand(Estimand.LogOddsRatio("e\u0301", Profile.Empty.With("g\u00e9", ""), Profile.Empty.With("g\u00e9", "\ud83d\ude00"))),
        ["the limits of numbers"] = () => AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept +
            Formula.Continuous<double>("x", Center.At(double.MaxValue), Scale.By(double.Epsilon))))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With("x", 0.1 + 0.2), Profile.Empty.With("x", -0.0)).AllowExtrapolation()),
        ["settings of every type"] = () => AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Continuous<double>("x")))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With("x", 1d), Profile.Empty.With("x", 0d)))
            .WithMethod(MethodSpec.Create("m\u00e9 \"", "k", int.MaxValue, "e").WithSettings(MethodValues.Empty.With("array", "\u03b1\n").With("b", true)
                .With("c", false).With("d", double.MaxValue).With("e", double.Epsilon).With("f", -0.0).With("g", 9007199254740992)))
            .WithMethod(MethodSpec.Create("n", "k", 1, "e").WithStreams(RandomStreamOperation.RegressionPairsBootstrap, 1L << 32))
            .WithMethod(MethodSpec.Create("u", "k", 1, "e").WithUnknownStreams()),
        ["large keys"] = () => AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept +
            Formula.Categorical("k", levels: [ulong.MaxValue, 0UL]) + Formula.Categorical("m", levels: [long.MinValue, long.MaxValue])))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With("k", ulong.MaxValue).With("m", long.MinValue),
                Profile.Empty.With("m", long.MaxValue).With("k", 0UL))),
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public void AFileThatIsSavedAgainHasTheSameBytes(string example)
    {
        var plan = s_examples[example]();
        var text = Text(plan);
        var loaded = Load(text);
        Assert.Equal(text, Text(loaded));
        Assert.Equal(plan.Id, loaded.Id);
        Assert.Equal(plan.Units, loaded.Units);
        Assert.Equal(plan.Methods.Select(method => (method.IsRandomized, method.FindStreams(7))),
            loaded.Methods.Select(method => (method.IsRandomized, method.FindStreams(7))));
        Assert.Equal(plan.Estimands.Select(estimand => estimand.First.ToString()), loaded.Estimands.Select(estimand => estimand.First.ToString()));
    }

    [Fact]
    public void ADecimalInAProfileKeepsItsValue()
    {
        var plan = AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Continuous<decimal>("dose")))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With("dose", 0.1m), Profile.Empty.With("dose", -2.70m)));
        var text = Text(plan);
        Assert.Contains("\"dose\": 0.1\n", text, StringComparison.Ordinal);
        var effect = Load(text).Estimands[0];
        Assert.True(effect.First.TryGetValue<decimal>("dose", out var first) && effect.Second.TryGetValue<decimal>("dose", out var second) &&
            (first, second) == (0.1m, -2.7m));
        AssertInvalid("InvalidValue", text.Replace("0.1\n", "1e300\n", StringComparison.Ordinal));
        AssertInvalid("InvalidValue", text.Replace("0.1\n", "1e-300\n", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("9007199254740992", true)]
    [InlineData("9007199254740993", false)]
    [InlineData("12.0", true)]
    [InlineData("1.2e1", true)]
    [InlineData("12.5", false)]
    [InlineData("12.00000000000000000001", false)]
    [InlineData("12.000000000000000000000000000000001", false)]
    [InlineData("12000000000000000000000000000000000e-33", true)]
    [InlineData("1e-500", false)]
    [InlineData("1152921504606846976", true)]
    [InlineData("1.152921504606847E+18", true)]
    [InlineData("1152921504606846977", false)]
    [InlineData("0e99999999999", true)]
    public void AWholeNumberInAProfileMustBeExact(string number, bool isExact) => AssertExact<long>(number, isExact);

    [Theory]
    [InlineData("0.12345678901234568", true)]
    [InlineData("0.12345678901234567890123", false)]
    [InlineData("0.10", true)]
    [InlineData("0.1000000000000000000001", false)]
    [InlineData("0.100000000000000000000000000000001", false)]
    [InlineData("0.100000000000000000000000000000000", true)]
    [InlineData("-1e-500", false)]
    [InlineData("1e-1", true)]
    public void ADecimalInAProfileMustBeExact(string number, bool isExact) => AssertExact<decimal>(number, isExact);

    [Fact]
    public void EveryWholeNumberThatADoubleHoldsCanBeSaved()
    {
        // The file has the shortest text of the double, which is often another whole number. For the smallest Int64 it is one
        // that an Int64 cannot hold.
        Check(long.MinValue, 1L << 60, (1L << 53) + 2, -(1L << 53));
        Check<ulong>(1UL << 63, ulong.MaxValue - 2047, 3);
        Check<NaInt<long>>(long.MinValue, 1L << 60, 7);
        Check<decimal>(1152921504606847000m, 79228162514264300000000000000m, 0.1m, -2.5m);

        static void Check<T>(params T[] values) where T : struct, INumberBase<T>
        {
            foreach (var value in values)
            {
                var plan = PlanAt(value);
                Assert.True(Load(Text(plan)).Estimands[0].First.TryGetValue<T>("dose", out var loaded));
                Assert.Equal(value, loaded);
            }
        }
    }

    [Fact]
    public void AZeroHasOneForm()
    {
        // The two zeros mean the same model and the same profile, so one plan has one file.
        Assert.Contains("\"center\": 0,", Text(s_examples["no other parts"]()), StringComparison.Ordinal);
        Assert.Contains("\"x\": 0\n", Text(s_examples["the limits of numbers"]()), StringComparison.Ordinal);
    }

    [Fact]
    public void ALoadedPlanKeepsTheOrderOfTheColumns()
    {
        // Coefficients and priors go by position, so a product that was declared first must stay first.
        var plan = Load(Text(s_examples["a product before its inputs"]()));
        DataFrame frame =
        [
            Series.Create([1d, 2, 3], name: "x"), Series.Create(["a", "b", "b"], name: "g"),
            Series.Create([1, 2, 1], name: "y"), Series.Create([3, 3, 3], name: "n"),
        ];
        Assert.Equal(["Intercept", "x:g[b]", "g[b]", "x"], plan.Formula.Bind(frame).Design.Schema.Columns.Select(column => column.DisplayName));
    }

    [Fact]
    public void TheOrderOfTheCallsDoesNotChangeTheFile()
    {
        var x = Formula.Continuous<double>("x");
        var y = Formula.Continuous<double>("y");
        var plan = AnalysisPlan.Create("p", Formula.Binomial("s", "n").On(Formula.Intercept + x + y));
        var effect = Estimand.LogOddsRatio("e", Profile.Empty.With("x", 1d).With("y", 2d), Profile.Empty.With("y", 0d).With("x", 0d));
        var rule = SampleRule.RequireComplete("k");
        Assert.Equal(Text(plan.WithUnit("x", "m").WithUnit("y", "s").WithSample(rule).WithEstimand(effect)),
            Text(plan.WithEstimand(effect).WithSample(rule).WithUnit("y", "s").WithUnit("x", "m")));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheCultureDoesNotChangeTheFile(string culture)
    {
        var expected = s_examples.Values.Select(example => Text(example())).ToArray();
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(expected, s_examples.Values.Select(example => Text(example())));
            Assert.Equal(expected, expected.Select(text => Text(Load(text))));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AFileCanHaveOtherWhitespaceAndOrderOfFields()
    {
        // People edit this file, and Git can change its line ends. A later digest must therefore use what Save writes.
        Assert.Equal(s_current, Text(Load(s_current.ReplaceLineEndings("\r\n"))));
        Assert.Equal(s_current, Text(Load(string.Concat(s_current.Where(character => !char.IsWhiteSpace(character))))));
        Assert.Equal(s_current, Text(Load(Change("\"family\": \"binomial\",\n    \"link\": \"logit\",", "\"link\": \"logit\", \"family\": \"binomial\","))));
    }

    [Fact]
    public void EveryPrefixOfAFileIsRefused()
    {
        var bytes = Encoding.UTF8.GetBytes(s_current.TrimEnd());
        for (var length = 0; length < bytes.Length; length++)
        {
            using var stream = new MemoryStream(bytes, 0, length);
            Assert.Throws<FormatException>(() => AnalysisPlan.Load(stream));
        }

        AssertInvalid("InvalidJson", s_current + "x");
        AssertInvalid("InvalidJson", s_current + s_current);
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.analysis-plan", "axiotypic.design-schema")]
    [InlineData("MissingField", "\"version\": 2", "\"version\": 3")]
    [InlineData("UnknownVersion", "\"version\": 2", "\"version\": 4")]
    [InlineData("UnknownVersion", "\"version\": 2", "\"version\": 0")]
    [InlineData("UnknownField", "\"id\": \"task-success-v1\"", "\"id\": \"p\", \"seed\": 1")]
    [InlineData("RepeatedField", "\"id\": \"task-success-v1\"", "\"id\": \"p\", \"id\": \"p\"")]
    [InlineData("MissingField", "\"id\": \"task-success-v1\",", "")]
    [InlineData("InvalidValue", "\"id\": \"task-success-v1\"", "\"id\": \"\"")]
    [InlineData("InvalidValue", "\"id\": \"task-success-v1\"", "\"id\": null")]
    [InlineData("InvalidValue", "\"id\": \"task-success-v1\"", "\"id\": 1")]
    [InlineData("UnknownType", "\"family\": \"binomial\"", "\"family\": \"Binomial\"")]
    [InlineData("UnknownType", "\"family\": \"binomial\"", "\"family\": \"multinomial\"")]
    [InlineData("UnknownType", "\"link\": \"logit\"", "\"link\": \"probit\"")]
    [InlineData("UnknownType", "\"name\": \"trials\",\n      \"type\": \"int32\"", "\"name\": \"trials\", \"type\": \"int128\"")]
    [InlineData("InvalidValue", "\"name\": \"trials\"", "\"name\": \"successes\"")]
    [InlineData("InvalidValue", "\"intercept\": true", "\"intercept\": \"true\"")]
    [InlineData("UnknownType", "\"kind\": \"continuous\"", "\"kind\": \"spline\"")]
    [InlineData("InvalidValue", "\"divisor\": 1", "\"divisor\": 0")]
    [InlineData("InvalidValue", "\"divisor\": 1", "\"divisor\": \"mean\"")]
    [InlineData("InvalidValue", "\"center\": 10", "\"center\": \"median\"")]
    [InlineData("InvalidValue", "\"center\": 10", "\"center\": 1e999")]
    [InlineData("UnknownType", "\"coding\": \"treatment\"", "\"coding\": \"helmert\"")]
    [InlineData("DimensionMismatch", "\"reference\": 0", "\"reference\": 3")]
    [InlineData("RepeatedKey", "\"C\"\n", "\"B\"\n")]
    [InlineData("InvalidValue", "\"name\": \"group\",\n      \"kind\"", "\"name\": \"age\", \"kind\"")]
    [InlineData("InvalidReference", "[\n      \"age\",\n      \"group\"\n    ]", "[\"age\", \"site\"]")]
    [InlineData("InvalidValue", "[\n      \"age\",\n      \"group\"\n    ]", "[]")]
    [InlineData("InvalidValue", "[\n      \"age\",\n      \"group\"\n    ]", "[\"age\", \"group\", \"age\"]")]
    [InlineData("InvalidValue", "[\n      \"age\",\n      \"group\"\n    ]", "[\"age\", \"age\"]")]
    [InlineData("InvalidValue", "[\n      \"age\",\n      \"group\"\n    ]", "[\"age\"]")]
    [InlineData("InvalidValue", "[\n      \"age\",\n      \"group\"\n    ]", "[\"age\", \"group\"], [\"group\", \"age\"]")]
    [InlineData("InvalidValue", "    [\n      \"age\"\n    ],\n", "")]
    [InlineData("InvalidValue", "    [\n      \"age\"\n    ],\n    [\n      \"group\"\n    ],", "[\"group\"], [\"age\"],")]
    [InlineData("InvalidValue", "\"column\": \"age\"", "\"column\": \"group\"")]
    [InlineData("InvalidValue", "\"unit\": \"year\"\n    }", "\"unit\": \"year\"}, {\"column\": \"age\", \"unit\": \"month\"}")]
    [InlineData("InvalidValue", "\"unit\": \"year\"", "\"unit\": \" \"")]
    [InlineData("MissingField", "\"key\": \"cell\",", "")]
    [InlineData("InvalidValue", "\"key\": \"cell\"", "\"key\": \"age\"")]
    [InlineData("InvalidValue", "\"trials\": \"trials\"", "\"trials\": \"successes\"")]
    [InlineData("UnknownField", "\"value\": \"age\"", "\"age\": \"age\"")]
    [InlineData("InvalidValue", "\"grid\": {\n      \"group\": \"group\",\n      \"value\": \"age\",\n      \"trials\": \"trials\"\n    }", "\"grid\": null")]
    [InlineData("UnknownType", "\"kind\": \"logOddsRatio\"", "\"kind\": \"riskDifference\"")]
    [InlineData("InvalidValue", "\"group\": \"B\"", "\"group\": \"D\"")]
    [InlineData("InvalidValue", "\"group\": \"B\"", "\"group\": \"A\"")]
    [InlineData("InvalidValue", "\"group\": \"B\"", "\"group\": 1")]
    [InlineData("InvalidValue", "\"age\": 12,\n        \"group\": \"B\"", "\"group\": \"B\"")]
    [InlineData("UnknownField", "\"age\": 12,\n        \"group\": \"B\"", "\"age\": 12, \"group\": \"B\", \"site\": \"x\"")]
    [InlineData("RepeatedField", "\"age\": 12,\n        \"group\": \"B\"", "\"age\": 12, \"group\": \"B\", \"age\": 13")]
    [InlineData("InvalidValue", "\"allowExtrapolation\": false", "\"allowExtrapolation\": 0")]
    [InlineData("MissingField", "\n        \"group\": \"A\"\n      },\n      \"allowExtrapolation\": false", "\n        \"group\": \"A\"\n      }")]
    [InlineData("MissingField", "\"kind\": \"wald-logit\",", "")]
    [InlineData("InvalidValue", "\"id\": \"wald\"", "\"id\": \"nuts\"")]
    [InlineData("InvalidValue", "\"kind\": \"wald-logit\"", "\"kind\": \" \"")]
    [InlineData("InvalidValue", "\"kind\": \"wald-logit\",\n      \"version\": 1", "\"kind\": \"k\", \"version\": 0")]
    [InlineData("InvalidValue", "\"kind\": \"wald-logit\",\n      \"version\": 1", "\"kind\": \"k\", \"version\": 1.5")]
    [InlineData("InvalidValue", "[\n        \"B-A-at-12\"\n      ]", "[]")]
    [InlineData("InvalidValue", "[\n        \"B-A-at-12\"\n      ]", "[\"B-A-at-12\", \"B-A-at-12\"]")]
    [InlineData("InvalidValue", "[\n        \"B-A-at-12\"\n      ]", "[\"C-A-at-12\"]")]
    [InlineData("InvalidValue", "\"maxIterations\": 50", "\"maxIterations\": null")]
    [InlineData("InvalidValue", "\"maxIterations\": 50", "\"maxIterations\": [50]")]
    [InlineData("InvalidValue", "\"maxIterations\": 50", "\"maxIterations\": 1e999")]
    [InlineData("InvalidValue", "\"maxIterations\": 50", "\"maxIterations\": \"\"")]
    [InlineData("InvalidValue", "\"maxIterations\": 50", "\"\": 50")]
    [InlineData("RepeatedField", "\"maxIterations\": 50", "\"level\": 0.9")]
    [InlineData("UnknownType", "\"scheme\": \"philox4x64-10-v1\"", "\"scheme\": \"philox4x64-10-v2\"")]
    [InlineData("UnknownType", "\"operation\": \"bayesianFit\"", "\"operation\": \"BayesianFit\"")]
    [InlineData("InvalidValue", "\"operation\": \"bayesianFit\"", "\"operation\": 1")]
    [InlineData("InvalidValue", "\"operation\": \"bayesianFit\"", "\"operation\": \"none\"")]
    [InlineData("InvalidValue", "\"count\": 4", "\"count\": 0")]
    [InlineData("InvalidValue", "\"count\": 4", "\"count\": 4294967297")]
    [InlineData("MissingField", ",\n        \"count\": 4", "")]
    [InlineData("UnknownType", PlanDifferenceTests.NutsStreams, "\"Unknown\"")]
    [InlineData("InvalidValue", PlanDifferenceTests.NutsStreams, "true")]
    [InlineData("InvalidValue", PlanDifferenceTests.NutsStreams, "null")]
    public void ADamagedFileIsRefused(string word, string old, string replacement)
    {
        ArgumentNullException.ThrowIfNull(old);
        AssertInvalid(word, Change(old, replacement));
    }

    [Fact]
    public void AMessageDoesNotQuoteTheFile()
    {
        // A log or a server can show this message. The file can come from someone else.
        foreach (var text in new[]
        {
            Change("\"group\": \"B\"", "\"group\": \"SECRET\""), Change("\"column\": \"age\"", "\"column\": \"SECRET\""),
            Change("\"key\": \"cell\"", "\"key\": [\"SECRET\"]"), Change("\"group\": \"B\"", "\"group\": \"B\", \"SECRET\": 1"),
            Change("\"link\": \"logit\"", "\"link\": \"SECRET\""), Change("\"group\": \"group\"", "\"group\": \"SECRET\""),
            Change("\"operation\": \"bayesianFit\"", "\"operation\": \"SECRET\""), Change("\"maxIterations\": 50", "\"SECRET key\": []"),
        })
        {
            Assert.DoesNotContain("SECRET", Assert.Throws<FormatException>(() => Load(text)).ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LimitsApplyToBothDirections()
    {
        var length = Encoding.UTF8.GetByteCount(s_current);
        Check(new SavedFileLimits { MaxManifestBytes = length }, new SavedFileLimits { MaxManifestBytes = length - 1 });
        Check(new SavedFileLimits { MaxFileBytes = length }, new SavedFileLimits { MaxFileBytes = length - 1 });
        Check(new SavedFileLimits { MaxColumns = 6 }, new SavedFileLimits { MaxColumns = 5 });

        static void Check(SavedFileLimits enough, SavedFileLimits tooLow)
        {
            var plan = Load(s_current, enough);
            Assert.Equal(s_current, Text(plan, enough));
            Assert.StartsWith("LimitExceeded.", Assert.Throws<FormatException>(() => Load(s_current, tooLow)).Message, StringComparison.Ordinal);
            using var stream = new MemoryStream();
            Assert.Throws<NotSupportedException>(() => plan.Save(stream, tooLow));
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void AWideInteractionIsRefusedBeforeItIsBuilt()
    {
        // 3,000 keys in each of two inputs are a short file, and their interaction has about nine million columns.
        var keys = Enumerable.Range(0, 3000).ToArray();
        var plan = AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept +
            Formula.Categorical("a", levels: keys) * Formula.Categorical("b", levels: keys)));
        Assert.Throws<NotSupportedException>(() => Text(plan));
    }

    [Fact]
    public void AWidthThatALongCannotHoldIsOverEveryLimit()
    {
        // The width is known before a repeated term is refused. Three of these terms pass 2^63 columns.
        var columns = new BinomialColumns(new CountColumn<int>("y", "successes"), new CountColumn<int>("n", "trials"));
        var formula = new PlanFormula(columns, true, [new WidestInput("a"), new WidestInput("b")],
            [new PlanTerm("a", "b"), new PlanTerm("a", "b"), new PlanTerm("a", "b")]);
        Assert.True(formula.IsWiderThan(int.MaxValue));
    }

    [Fact]
    public void TheMemoryToLoadAnEstimandDoesNotDependOnTheirNumber()
    {
        // A copy of the list for each item makes the time and the memory grow with the square of their number, so that a
        // file within the limits takes minutes. Measure the memory, because the time depends on what else is running. Eight
        // times as many items then need about 26 times as much, and not 8.
        var few = Allocated(500);
        Assert.InRange(Allocated(4000), few, 12 * few);

        static long Allocated(int count)
        {
            var text = WithEstimands([.. Enumerable.Range(0, count).Select(i => string.Create(CultureInfo.InvariantCulture, $"e{i}"))]);
            Assert.Equal(count, Load(text).Estimands.Count);
            return AllocationCounter.Allocated(() => Load(text));
        }
    }

    [Fact]
    public void ARepeatedEstimandIsRefusedAtItsPlace()
    {
        Assert.Equal(["a", "A", "b"], Load(WithEstimands("a", "A", "b")).Estimands.Select(estimand => estimand.Id));
        var error = Assert.Throws<FormatException>(() => Load(WithEstimands("a", "b", "a", "c")));
        Assert.Equal("InvalidValue. Expected a valid part of a plan at $.estimands[2].", error.Message);
    }

    [Fact]
    public void AStreamStaysOpenAndDoesNotNeedToSeek()
    {
        using var stream = new NonSeekingStream(Encoding.UTF8.GetBytes(s_current), 1);
        Assert.Equal("task-success-v1", AnalysisPlan.Load(stream).Id);
        Assert.Equal(-1, stream.ReadByte());
        Assert.Throws<ArgumentNullException>("source", () => AnalysisPlan.Load(null!));
        Assert.Throws<ArgumentNullException>("destination", () => ReplicationStudy.Plan().Save(null!));
    }

    [Theory]
    [InlineData(32)]
    [InlineData(4096)]
    [InlineData(4100)]
    public void OnlyOneByteBeyondTheLimitIsNeededToRefuseAStream(int limit)
    {
        var bytes = new byte[limit + 10];
        foreach (var limits in new[] { new SavedFileLimits { MaxFileBytes = limit }, new SavedFileLimits { MaxManifestBytes = limit } })
        {
            using var stream = new NonSeekingStream(bytes, bytes.Length);
            var error = Assert.Throws<FormatException>(() => AnalysisPlan.Load(stream, limits));
            Assert.StartsWith("LimitExceeded.", error.Message, StringComparison.Ordinal);
            Assert.Equal(limit + 1, stream.Position);
        }
    }

    // A checkout on Windows can change the line ends.
    private static string ReadFile(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)).ReplaceLineEndings("\n");

    private static string Change(string old, string replacement)
    {
        var start = s_current.IndexOf(old, StringComparison.Ordinal);
        Assert.True(start >= 0, $"The file has no {old}.");
        return string.Concat(s_current.AsSpan(0, start), replacement, s_current.AsSpan(start + old.Length));
    }

    private static string WithEstimands(params string[] ids)
    {
        const string start = "\"estimands\": [";
        var head = s_current[..(s_current.IndexOf(start, StringComparison.Ordinal) + start.Length)];
        return head + string.Join(',', ids.Select(id =>
            $$$"""{"id":"{{{id}}}","kind":"logOddsRatio","first":{"age":1,"group":"B"},"second":{"age":1,"group":"A"},"allowExtrapolation":false}""")) + "],\"methods\":[]}";
    }

    private static AnalysisPlan PlanAt<T>(T dose) where T : struct, INumberBase<T> =>
        AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Continuous<T>("dose")))
            .WithEstimand(Estimand.LogOddsRatio("e", Profile.Empty.With("dose", dose), Profile.Empty.With("dose", T.One)));

    private static void AssertExact<T>(string number, bool isExact) where T : struct, INumberBase<T>
    {
        var text = Text(PlanAt(T.CreateChecked(77))).Replace("\"dose\": 77\n", $"\"dose\": {number}\n", StringComparison.Ordinal);
        Assert.Contains(number, text, StringComparison.Ordinal);
        if (isExact)
        {
            Assert.Equal(double.Parse(number, CultureInfo.InvariantCulture),
                Load(text).Estimands[0].First.TryGetValue<T>("dose", out var value) ? double.CreateChecked(value) : double.NaN);
        }
        else
        {
            AssertInvalid("InvalidValue", text);
        }
    }

    private static void AssertInvalid(string word, string text) =>
        Assert.StartsWith(word + ".", Assert.Throws<FormatException>(() => Load(text)).Message, StringComparison.Ordinal);

    private static string Text(AnalysisPlan plan, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream();
        plan.Save(stream, limits);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static AnalysisPlan Load(string text, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return AnalysisPlan.Load(stream, limits);
    }

    private sealed class WidestInput(string name) : PlanInput(name)
    {
        public override int ColumnCount => int.MaxValue;

        public override string TypeName => throw new NotSupportedException();

        public override string Describe() => throw new NotSupportedException();

        public override MainEffect Declare() => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer) => throw new NotSupportedException();

        public override string? FindProblem(ProfileValue value) => throw new NotSupportedException();

        public override void WriteValue(Utf8JsonWriter writer, ProfileValue value) => throw new NotSupportedException();

        public override ProfileValue ReadValue(SavedField field) => throw new NotSupportedException();

        public override ReadOnlySeries CreateColumn(params ProfileValue[] values) => throw new NotSupportedException();
    }

    private sealed class NonSeekingStream(byte[] bytes, int chunkSize) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, chunkSize));

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, chunkSize)]);
    }
}
