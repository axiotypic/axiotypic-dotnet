// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.Modeling.StudyExample;

namespace Axiotypic.Modeling;

public sealed class SavedPlanTests
{
    // Version 1 of the format, written out by hand. Python made the checksum from the content with no spaces. After the
    // first stable release, every later version of the library must still read this.
    private const string VersionOne = """
        {
          "content": {
            "format": "axiotypic.analysis-plan",
            "version": 1,
            "id": "task-success-v1",
            "response": {
              "family": "binomial",
              "link": "logit",
              "successes": {
                "name": "successes",
                "type": "int32"
              },
              "trials": {
                "name": "trials",
                "type": "int32"
              }
            },
            "intercept": true,
            "inputs": [
              {
                "name": "age",
                "kind": "continuous",
                "type": "float64",
                "unit": "year",
                "center": 10,
                "divisor": 1
              },
              {
                "name": "group",
                "kind": "categorical",
                "type": "string",
                "keys": [
                  "A",
                  "B",
                  "C"
                ],
                "coding": "treatment",
                "reference": "A"
              }
            ],
            "terms": [
              [
                "age"
              ],
              [
                "group"
              ],
              [
                "age",
                "group"
              ]
            ],
            "sample": {
              "rule": "complete",
              "idColumn": "cell",
              "grid": {
                "group": "group",
                "age": "age"
              }
            },
            "estimands": [
              {
                "id": "B-A-at-12",
                "kind": "logOddsRatio",
                "first": {
                  "age": 12,
                  "group": "B"
                },
                "second": {
                  "age": 12,
                  "group": "A"
                },
                "direction": "firstMinusSecond",
                "population": "fixedProfiles",
                "allowsExtrapolation": false
              }
            ]
          },
          "sha256": "a99b8f0a5aacf474578e2364f2e26694cb41726f97273d827a137e34eaed400f"
        }
        """;

    private static readonly JsonSerializerOptions s_compact = new() { Encoder = SavedJson.Options.Encoder };
    private static readonly double[] s_weights = [0, 0, 1, 0, 2, 0];

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        var bytes = Save(Plan());
        Assert.Equal(VersionOne.ReplaceLineEndings("\n") + "\n", Encoding.UTF8.GetString(bytes));

        var loaded = Load(VersionOne);
        Assert.Equal(("task-success-v1", "year", "cell", true),
            (loaded.Id, loaded.UnitOf("age"), loaded.Sample!.KeyColumn, loaded.Sample.RequiresGrid));
        Assert.Equal(s_weights, loaded.Bind(Study(Original), OriginalRequest).Resolve(Effect).Contrast.RowSpan(0));
        Assert.Equal(s_weights, loaded.Bind(Study(Replication), ReplicationRequest).Resolve(Effect).Contrast.RowSpan(0));
    }

    private static readonly Dictionary<string, Func<AnalysisPlan>> s_examples = new()
    {
        ["complete"] = () => Plan(),
        ["extrapolation"] = () => Plan(Difference.AllowExtrapolation()),
        ["learned"] = () => Example(Coding.Sum(), true, Center.Mean, Scale.SampleStandardDeviation),
        ["fixed"] = () => Example(Coding.Treatment("b"), true, Center.At(-1e-300), Scale.By(1 / 3d)),
        ["the default coding"] = () => Example(null, true, default, default),
        ["no intercept"] = () => Example(Coding.Treatment("unused"), false, Center.At(1e100), Scale.By(1e-100)),
        ["indicators"] = () => AnalysisPlan.Create("indicators", Counts.On(
            Modeling.Formula.Categorical("k", Coding.Indicators(), ["c", "a", "b"]) + Modeling.Formula.Continuous<double>("x"))),
        ["one level"] = () => AnalysisPlan.Create("one level", Counts.On(Modeling.Formula.Categorical("k", Coding.Indicators(), ["a"]))),
        ["no estimands"] = () => AnalysisPlan.Create("draft", Formula()).WithSample(SampleRule.RequireComplete("cell")),
    };

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void ALoadedPlanHasEveryPartOfTheOriginal(string example)
    {
        var plan = s_examples[example]();
        var bytes = Save(plan);
        using var source = new ForwardOnlyStream(bytes);
        var loaded = AnalysisPlan.Load(source);
        Assert.True(source.CanRead);

        Assert.Equal(bytes, Save(loaded));
        Assert.Equal(Describe(plan), Describe(loaded));
        if (plan.Description.Find("k") is not null)
        {
            var (expected, actual) = (plan.Formula.Bind(Rows()), loaded.Formula.Bind(Rows()));
            Assert.Equal(expected.Design.Schema.Columns.Select(column => column.DisplayName),
                actual.Design.Schema.Columns.Select(column => column.DisplayName));
            Assert.Equal(Bits(expected.Design), Bits(actual.Design));
            var (before, after) = (Assert.IsType<BinomialResponse>(expected.Response), Assert.IsType<BinomialResponse>(actual.Response));
            Assert.Equal(before.Successes, after.Successes);
            Assert.Equal(before.Trials, after.Trials);
        }

        static ReadOnlyDataFrame Rows() =>
        [
            ReadOnlySeries.Create([0.1, 0.2, 0.7, 1 / 3d], name: "x"), ReadOnlySeries.Create([1f, 2, 4, 0.1f], name: "z"),
            ReadOnlySeries.Create(["a", "a", "a", "a"], name: "k"),
            ReadOnlySeries.Create([1L, 2, 3, 4], name: "s"), ReadOnlySeries.Create([(byte)9, (byte)8, (byte)7, (byte)6], name: "n"),
        ];

        static long[] Bits(DesignMatrix design) => [.. Enumerable.Range(0, design.RowCount)
            .SelectMany(row => design.RowSpan(row).ToArray()).Select(BitConverter.DoubleToInt64Bits)];
    }

    // The product comes before its main effects, so the terms are not in the order of the inputs.
    private static AnalysisPlan Example(Coding? coding, bool intercept, Center center, Scale scale)
    {
        var x = Modeling.Formula.Continuous<double>("x", center, scale);
        var z = Modeling.Formula.Continuous<float>("z", center);
        var k = Modeling.Formula.Categorical("k", coding, ["c", "unused", "b", "a"]);
        var terms = Modeling.Formula.Interaction(k, x) + z + x + k + Modeling.Formula.Interaction(z, x);
        var profile = Profile.Empty.With("k", "a").With("z", 0.1f);
        return AnalysisPlan.Create("example", Counts.On(intercept ? Modeling.Formula.Intercept + terms : terms))
            .WithUnit("z", "°C").WithSample(SampleRule.RequireComplete("row"))
            .WithEstimand(Estimand.LogOddsRatio("one", profile.With("x", 1 / 3d), profile.With("x", -0.0)))
            .WithEstimand(Estimand.LogOddsRatio("two", profile.With("x", 1e300), profile.With("x", double.Epsilon)).AllowExtrapolation());
    }

    private static BinomialColumn Counts => Modeling.Formula.Binomial<long, byte>("s", "n");

    private static string Describe(AnalysisPlan plan)
    {
        var formula = plan.Description;
        return string.Join("\n",
        [
            $"{plan.Id} {formula.Successes} {formula.SuccessesType} {formula.Trials} {formula.TrialsType}",
            .. formula.Predictors.Select(x => string.Create(CultureInfo.InvariantCulture,
                $"{x.Name} {x.ItemType} {x.Center} {x.Scale} {x.Coding} {x.Reference} {string.Join('|', x.Levels)} {plan.UnitOf(x.Name)}")),
            .. formula.Terms.Select(term => term.ToString()),
            $"{plan.Sample?.KeyColumn} {plan.Sample?.Grid}",
            .. plan.Estimands.Select(quantity => $"{quantity.Id} {quantity.AllowsExtrapolation} " + string.Join(" ",
                new[] { quantity.First, quantity.Second }.SelectMany(profile => formula.Predictors.Select(x =>
                    $"{x.Name} {profile.Find(x.Name)!.ItemType} {Text(profile.Find(x.Name)!)}")))),
        ]);

        // The shortest text of a number gives its bits back, including the sign of zero.
        static string Text(StudyColumn value) => Convert.ToString(value.KeyAt(0), CultureInfo.InvariantCulture)!;
    }

    [Fact]
    public void EveryTypeOfNumberLoads()
    {
        Check<Half>("float16", (Half)0.1, Half.Epsilon);
        Check<float>("float32", 0.1f, float.MaxValue);
        Check<double>("float64", 0.1, double.MinValue);
        Check<decimal>("decimal", 1.10m, 0.1234567890123456789012345678m);
        CheckInteger<sbyte>("int8");
        CheckInteger<short>("int16");
        CheckInteger<int>("int32");
        CheckInteger<long>("int64");
        CheckInteger<byte>("uint8");
        CheckInteger<ushort>("uint16");
        CheckInteger<uint>("uint32");
        CheckInteger<ulong>("uint64");
        Check<NaFloat<Half>>("na_float16", (Half)0.1, Half.Epsilon);
        Check<NaFloat<float>>("na_float32", 0.1f, float.MaxValue);
        Check<NaFloat<double>>("na_float64", 0.1, double.MinValue);

        static void CheckInteger<T>(string name) where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        {
            Check(name, T.MaxValue, T.MinValue);
            Check<NaInt<T>>("na_" + name, new(T.MaxValue - T.One), new(T.MinValue));
        }

        static void Check<T>(string name, T first, T second) where T : unmanaged, INumberBase<T>
        {
            var plan = AnalysisPlan.Create("types", Modeling.Formula.Binomial<T, T>("s", "n")
                    .On(Modeling.Formula.Intercept + Modeling.Formula.Continuous<T>("x")))
                .WithEstimand(Estimand.LogOddsRatio("q", Profile.Empty.With("x", first), Profile.Empty.With("x", second)));
            var bytes = Save(plan);
            Assert.Equal(3, Encoding.UTF8.GetString(bytes).Split($"\"type\": \"{name}\"").Length - 1);
            var loaded = Load(bytes);
            Assert.Equal(bytes, Save(loaded));
            Assert.Equal(first, Assert.IsType<T>(loaded.Estimands[0].First.Find("x")!.KeyAt(0)));
            Assert.Equal(second, Assert.IsType<T>(loaded.Estimands[0].Second.Find("x")!.KeyAt(0)));
            ReadOnlyDataFrame rows =
            [
                ReadOnlySeries.Create([T.One, T.Zero], name: "x"), ReadOnlySeries.Create([T.Zero, T.One], name: "s"),
                ReadOnlySeries.Create([T.One, T.One], name: "n"),
            ];
            var response = Assert.IsType<BinomialResponse>(loaded.Formula.Bind(rows).Response);
            Assert.Equal([0, 1], response.Successes);
            Assert.Equal([1, 1], response.Trials);
        }
    }

    [Fact]
    public void EveryTypeOfKeyLoads()
    {
        Check("string", "", "a", "A", "\u00e9", "e\u0301", "\ud83d\ude00", "\"\\\n<\u2028");
        Check<NaValue<string>>("na_string", "", "a", "A");
        Check("bool", true, false);
        Check<NaValue<bool>>("na_bool", true, false);
        CheckInteger<sbyte>("int8");
        CheckInteger<short>("int16");
        CheckInteger<int>("int32");
        CheckInteger<long>("int64");
        CheckInteger<byte>("uint8");
        CheckInteger<ushort>("uint16");
        CheckInteger<uint>("uint32");
        CheckInteger<ulong>("uint64");

        static void CheckInteger<T>(string name) where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        {
            Check(name, T.MaxValue, T.One, T.MinValue);
            Check<NaInt<T>>("na_" + name, new(T.MaxValue - T.One), new(T.One), new(T.MinValue));
        }

        static void Check<T>(string name, params T[] keys) where T : notnull, IEquatable<T>
        {
            var plan = AnalysisPlan.Create("types", Counts.On(
                    Modeling.Formula.Intercept + Modeling.Formula.Categorical("k", Coding.Treatment(keys[1]), keys)))
                .WithEstimand(Estimand.LogOddsRatio("q", Profile.Empty.With("k", keys[^1]), Profile.Empty.With("k", keys[0])));
            var bytes = Save(plan);
            Assert.Contains($"\"type\": \"{name}\"", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
            var loaded = Load(bytes);
            Assert.Equal(bytes, Save(loaded));
            var predictor = loaded.Description.Predictors[0];
            Assert.Equal(keys, predictor.Levels.Cast<T>());
            Assert.Equal(keys[1], Assert.IsType<T>(predictor.Reference));
            Assert.Equal(keys[^1], Assert.IsType<T>(loaded.Estimands[0].First.Find("k")!.KeyAt(0)));
        }
    }

    [Fact]
    public void NamesCanHaveAnyCharacters()
    {
        string[] names = ["β", "age:group", "array", "$type", "a \"b\"\\\n", "\ud83d\ude00", "content"];
        var terms = names.Select(name => (TermSet)Modeling.Formula.Continuous<int>(name)).Aggregate((left, right) => left + right);
        var profile = names.Aggregate(Profile.Empty, (values, name) => values.With(name, 1));
        var plan = AnalysisPlan.Create("ø", Counts.On(terms)).WithSample(SampleRule.RequireComplete("строка"))
            .WithEstimand(Estimand.LogOddsRatio("é", profile, names.Aggregate(Profile.Empty, (values, name) => values.With(name, 2))));
        plan = names.Aggregate(plan, (current, name) => current.WithUnit(name, name));
        var loaded = Load(Save(plan));
        Assert.Equal(Describe(plan), Describe(loaded));
        Assert.Equal(names, loaded.Description.Predictors.Select(predictor => predictor.Name));
    }

    [Fact]
    public void TheTextDoesNotDependOnTheCultureOrTheOrderOfAProfile()
    {
        var expected = s_examples.Values.Select(example => Save(example())).ToArray();
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var other in new[]
            {
                new CultureInfo("de-DE"), new CultureInfo("ar-SA"), new CultureInfo("tr-TR"),
                new CultureInfo("") { NumberFormat = new NumberFormatInfo { NegativeSign = "minus ", NumberDecimalSeparator = ";" } },
            })
            {
                CultureInfo.CurrentCulture = other;
                Assert.Equal(expected, s_examples.Values.Select(example => Save(example())));
                Assert.Equal(expected, expected.Select(bytes => Save(Load(bytes))));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        var reversed = Estimand.LogOddsRatio(Effect, Profile.Empty.With("group", "B").With("age", 12d), At(12, "A"));
        Assert.Equal(Save(Plan()), Save(Plan(reversed)));
    }

    // Ages 8 and 10 can estimate the quantity at age 12, but only by extrapolation. Age 10 alone cannot.
    [Fact]
    public void ALoadedPlanKeepsItsPolicyOnExtrapolation()
    {
        var study = Study(Original.Where(cell => cell.Age < 12));
        var refused = Load(Save(Plan()));
        var permitted = Load(Save(Plan(Difference.AllowExtrapolation())));
        Assert.All(Issues(refused, study, Request([8, 10], 10)), issue => Assert.True(issue.IsBlocking));
        var issues = Issues(permitted, study, Request([8, 10], 10));
        Assert.Equal([RunIssueCode.OutsideObservedRange, RunIssueCode.OutsideObservedRange], issues.Select(issue => issue.Code));
        Assert.All(issues, issue => Assert.False(issue.IsBlocking));
        Assert.Equal([RunIssueCode.EstimandUnsupported],
            Issues(permitted, Study(Original.Where(cell => cell.Age == 10)), Request([10], 10)).Select(issue => issue.Code));
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.analysis-plan", "axiotypic.design-schema")]
    [InlineData("UnknownVersion", "\"version\":1", "\"version\":2,\"later\":0")]
    [InlineData("UnknownVersion", "\"version\":1", "\"version\":0")]
    [InlineData("InvalidValue", "\"version\":1", "\"version\":\"1\"")]
    [InlineData("UnknownField", "\"intercept\":true", "\"intercept\":true,\"$type\":\"System.Diagnostics.Process\"")]
    [InlineData("UnknownField", "\"divisor\":1", "\"divisor\":1,\"script\":\"x => x\"")]
    [InlineData("UnknownField", "\"reference\":\"A\"", "\"reference\":\"A\",\"unit\":\"year\"")]
    [InlineData("UnknownField", "\"coding\":\"treatment\"", "\"coding\":\"sum\"")]
    [InlineData("UnknownField", "\"link\":\"logit\"", "\"link\":\"logit\",\"offset\":\"x\"")]
    [InlineData("UnknownField", "\"age\":12", "\"age\":12,\"site\":1")]
    [InlineData("UnknownField", "\"grid\":{", "\"grid\":{\"trials\":\"trials\",")]
    [InlineData("UnknownField", "\"kind\":\"logOddsRatio\"", "\"kind\":\"logOddsRatio\",\"role\":\"primary\"")]
    [InlineData("MissingField", "\"id\":\"task-success-v1\",", "")]
    [InlineData("MissingField", "\"intercept\":true,", "")]
    [InlineData("MissingField", ",\"divisor\":1", "")]
    [InlineData("MissingField", ",\"reference\":\"A\"", "")]
    [InlineData("MissingField", "\"age\":12,", "")]
    [InlineData("MissingField", ",\"allowsExtrapolation\":false", "")]
    [InlineData("MissingField", "\"idColumn\":\"cell\",", "")]
    [InlineData("RepeatedField", "\"intercept\":true", "\"intercept\":true,\"intercept\":true")]
    [InlineData("RepeatedField", "\"center\":10", "\"center\":10,\"center\":12")]
    [InlineData("RepeatedField", "\"age\":12", "\"age\":12,\"age\":14")]
    [InlineData("InvalidValue", "\"id\":\"task-success-v1\"", "\"id\":\" \"")]
    [InlineData("InvalidValue", "\"unit\":\"year\"", "\"unit\":null")]
    [InlineData("InvalidValue", "\"unit\":\"year\"", "\"unit\":\"\"")]
    [InlineData("InvalidValue", "\"center\":10", "\"center\":1e999")]
    [InlineData("InvalidValue", "\"center\":10", "\"center\":\"NaN\"")]
    [InlineData("InvalidValue", "\"center\":10", "\"center\":\"median\"")]
    [InlineData("InvalidValue", "\"center\":10", "\"center\":\"sampleStandardDeviation\"")]
    [InlineData("InvalidValue", "\"divisor\":1", "\"divisor\":0")]
    [InlineData("InvalidValue", "\"divisor\":1", "\"divisor\":\"mean\"")]
    [InlineData("InvalidValue", "[\"A\",\"B\",\"C\"]", "[\"A\",\"B\",3]")]
    [InlineData("InvalidValue", "[\"A\",\"B\",\"C\"]", "[]")]
    [InlineData("InvalidValue", "\"reference\":\"A\"", "\"reference\":\"a\"")]
    [InlineData("InvalidValue", "\"reference\":\"A\"", "\"reference\":0")]
    [InlineData("InvalidValue", "\"coding\":\"treatment\",\"reference\":\"A\"", "\"coding\":\"indicators\"")]
    [InlineData("InvalidValue", "\"name\":\"group\"", "\"name\":\"age\"")]
    [InlineData("InvalidValue", "\"name\":\"trials\"", "\"name\":\"age\"")]
    [InlineData("InvalidValue", "\"name\":\"trials\"", "\"name\":\"successes\"")]
    [InlineData("InvalidValue", "[\"age\",\"group\"]", "[\"age\",\"site\"]")]
    [InlineData("InvalidValue", "[\"age\",\"group\"]", "[\"age\",\"age\"]")]
    [InlineData("InvalidValue", "[\"age\",\"group\"]", "[\"age\",\"group\",\"age\"]")]
    [InlineData("InvalidValue", "[\"age\",\"group\"]", "[\"age\",\"group\"],[\"group\",\"age\"]")]
    [InlineData("InvalidValue", "[\"age\",\"group\"]", "[]")]
    [InlineData("InvalidValue", "[\"age\",\"group\"]", "[\"age\"]")]
    [InlineData("InvalidValue", "[\"age\"],[\"group\"]", "[\"group\"],[\"age\"]")]
    [InlineData("InvalidValue", "\"idColumn\":\"cell\"", "\"idColumn\":\"trials\"")]
    [InlineData("InvalidValue", "\"grid\":{\"group\":\"group\",\"age\":\"age\"}", "\"grid\":{\"group\":\"age\",\"age\":\"group\"}")]
    [InlineData("InvalidValue", "\"age\":12,\"group\":\"B\"", "\"age\":\"12\",\"group\":\"B\"")]
    [InlineData("InvalidValue", "\"age\":12,\"group\":\"B\"", "\"age\":1e999,\"group\":\"B\"")]
    [InlineData("InvalidValue", "\"age\":12,\"group\":\"B\"", "\"age\":12,\"group\":\"D\"")]
    [InlineData("InvalidValue", "\"age\":12,\"group\":\"B\"", "\"age\":12,\"group\":\"A\"")]
    [InlineData("InvalidValue", "\"allowsExtrapolation\":false", "\"allowsExtrapolation\":\"false\"")]
    [InlineData("UnknownType", "\"family\":\"binomial\"", "\"family\":\"poisson\"")]
    [InlineData("UnknownType", "\"link\":\"logit\"", "\"link\":\"probit\"")]
    [InlineData("UnknownType", "\"kind\":\"continuous\"", "\"kind\":\"spline\"")]
    [InlineData("UnknownType", "\"type\":\"float64\"", "\"type\":\"System.Double\"")]
    [InlineData("UnknownType", "\"type\":\"float64\"", "\"type\":\"string\"")]
    [InlineData("UnknownType", "\"type\":\"string\"", "\"type\":\"float64\"")]
    [InlineData("UnknownType", "\"name\":\"trials\",\"type\":\"int32\"", "\"name\":\"trials\",\"type\":\"bool\"")]
    [InlineData("UnknownType", "\"coding\":\"treatment\"", "\"coding\":\"helmert\"")]
    [InlineData("UnknownType", "\"rule\":\"complete\"", "\"rule\":\"available\"")]
    [InlineData("UnknownType", "\"kind\":\"logOddsRatio\"", "\"kind\":\"riskDifference\"")]
    [InlineData("UnknownType", "\"firstMinusSecond\"", "\"secondMinusFirst\"")]
    [InlineData("UnknownType", "\"fixedProfiles\"", "\"standardized\"")]
    [InlineData("RepeatedKey", "[\"A\",\"B\",\"C\"]", "[\"A\",\"B\",\"A\"]")]
    [InlineData("DimensionMismatch", "[\"A\",\"B\",\"C\"]", "[\"A\"]")]
    [InlineData("DimensionMismatch", "[\"age\"],[\"group\"],[\"age\",\"group\"]", "[\"age\"]")]
    public void ABadPlanFailsWithANamedError(string word, string old, string replacement)
    {
        ArgumentNullException.ThrowIfNull(old);

        // Replace the first place only, so that one profile can differ from the other.
        var content = Compact(VersionOne);
        var place = content.IndexOf(old, StringComparison.Ordinal);
        Assert.True(place >= 0, old);
        var changed = content[..place] + replacement + content[(place + old.Length)..];
        var error = AssertWord(word, () => Load(Wrap(changed)));
        Assert.DoesNotContain("Parameter", error.Message, StringComparison.Ordinal);
    }

    // The largest value of an optional integer stands for a missing one, so a file cannot give it as a value or a key.
    [Theory]
    [InlineData("int8", "127", "128")]
    [InlineData("int8", "-128", "-129")]
    [InlineData("int8", "12", "12.0")]
    [InlineData("int8", "12", "1.2e1")]
    [InlineData("uint8", "0", "-1")]
    [InlineData("na_int8", "126", "127")]
    [InlineData("na_uint64", "18446744073709551614", "18446744073709551615")]
    [InlineData("float16", "65504", "65520")]
    [InlineData("na_float32", "3e38", "4e38")]
    [InlineData("decimal", "79228162514264337593543950335", "79228162514264337593543950336")]
    public void AValueMustFitInItsType(string type, string good, string bad)
    {
        ArgumentNullException.ThrowIfNull(type);
        Assert.Single(Load(Number(good)).Estimands);
        Assert.EndsWith(" at $.content.estimands[0].first.k.",
            AssertWord("InvalidValue", () => Load(Number(bad))).Message, StringComparison.Ordinal);
        if (type.Contains("int", StringComparison.Ordinal))
        {
            Assert.Single(Load(Key(good)).Estimands);
            AssertWord("InvalidValue", () => Load(Key(bad)));
        }

        string Number(string value) => Wrap(Minimal($$"""{'name':'k','kind':'continuous','type':'{{type}}','center':0,'divisor':1}""",
            "['k']", Quantity("q", $"'k':{value}", "'k':1")));

        string Key(string value) => Wrap(Minimal($$"""{'name':'k','kind':'categorical','type':'{{type}}','keys':[1,{{value}}],'coding':'sum'}""",
            "['k']", Quantity("q", $"'k':{value}", "'k':1")));
    }

    [Fact]
    public void AnErrorGivesThePlaceAndDoesNotRepeatTheText()
    {
        var content = Compact(VersionOne);
        AssertPlace("$.content.estimands[0].first.group", "\"group\":\"B\"", "\"group\":\"Someone\"");
        AssertPlace("$.content.inputs[0].center", "\"center\":10", "\"center\":\"Someone\"");
        AssertPlace("$.content.estimands", "\"estimands\":[", "\"estimands\":[" + content[(content.IndexOf("[{\"id\":\"B-A", StringComparison.Ordinal) + 1)..^2] + ",");

        void AssertPlace(string place, string old, string replacement)
        {
            var error = AssertWord("InvalidValue", () => Load(Wrap(content.Replace(old, replacement, StringComparison.Ordinal))));
            Assert.EndsWith($" at {place}.", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Someone", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ACutOrChangedFileIsAnError()
    {
        var text = Encoding.UTF8.GetString(Save(Plan()));
        for (var length = 0; length < text.Length - 1; length++)
        {
            Assert.Throws<FormatException>(() => Load(text[..length]));
        }

        AssertWord("InvalidJson", () => Load(text + "{}"));
        AssertWord("InvalidJson", () => Load("\ufeff" + text));
        AssertWord("Damaged", () => Load(text.Replace("\"center\": 10", "\"center\": 11", StringComparison.Ordinal)));
        AssertWord("Damaged", () => Load(text.Replace("\"center\": 10", "\"center\": 10.0", StringComparison.Ordinal)));
        AssertWord("Damaged", () => Load(text.Replace("\"id\": \"B-A-at-12\"", "\"id\": \"B-A at 12\"", StringComparison.Ordinal)));
        AssertWord("Damaged", () => Load(text.Replace("\"allowsExtrapolation\": false", "\"allowsExtrapolation\": true", StringComparison.Ordinal)));
        AssertWord("Damaged", () => Load(text.Replace("a99b8f0a", "A99B8F0A", StringComparison.Ordinal)));
        AssertWord("MissingField", () => Load($$"""{"content":{{Compact(text)}}}"""));
        AssertWord("UnknownField", () => Load(text.Replace("\"sha256\"", "\"note\": \"\",\"sha256\"", StringComparison.Ordinal)));
        AssertWord("RepeatedField", () => Load(text.Replace("\"sha256\"", "\"sha256\": \"\",\"sha256\"", StringComparison.Ordinal)));
        AssertWord("InvalidText", () => LoadBytes([.. Encoding.UTF8.GetBytes(text[..20]), 0xff, .. Encoding.UTF8.GetBytes(text[20..])]));

        // The hash of the fields in another order is different, so one plan has one text.
        var root = JsonNode.Parse(text)!;
        var content = root["content"]!.AsObject();
        var id = content["id"]!.DeepClone();
        content.Remove("id");
        content.Add("id", id);
        AssertWord("Damaged", () => Load(root.ToJsonString()));
    }

    [Fact]
    public void SpacesAndLineEndingsDoNotDamageAPlan()
    {
        var bytes = Save(Plan());
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain('\r', text);
        Assert.Equal(bytes, Save(Load(text.Replace("\n", "\r\n", StringComparison.Ordinal))));
        Assert.Equal(bytes, Save(Load(text.Replace("  ", "\t", StringComparison.Ordinal) + "\n\n")));
        Assert.Equal(bytes, Save(Load(Wrap(Compact(text)))));

        // Spaces inside a name are part of the plan. An escaped quotation mark does not end the name.
        var spaced = Save(AnalysisPlan.Create("a \" b \\", Formula()));
        var changed = Encoding.UTF8.GetString(spaced).Replace("\\\" b", "\\\"  b", StringComparison.Ordinal);
        Assert.NotEqual(Encoding.UTF8.GetString(spaced), changed);
        AssertWord("Damaged", () => Load(changed));
    }

    // Another version of .NET can write a character directly that this one escapes, or the reverse. U+0378 has no meaning in
    // Unicode yet, so .NET escapes it now. A checksum of the text in the file does not depend on that choice.
    [Theory]
    [InlineData("\u0378")]
    [InlineData("\\u0378")]
    [InlineData("\\u03b2")]
    [InlineData("\ud83d\ude00")]
    public void AnotherWriterCanEscapeOtherCharacters(string text)
    {
        var content = Compact(VersionOne).Replace("task-success-v1", text, StringComparison.Ordinal);
        Assert.Equal(JsonElement.Parse($"\"{text}\"").GetString(), Load(Wrap(content)).Id);
    }

    [Fact]
    public void WhatCannotBeSavedFailsBeforeTheFirstByte()
    {
        const string Half = "\ud800";
        Refuse("InvalidText", AnalysisPlan.Create("a" + Half, Formula()));
        Refuse("InvalidText", AnalysisPlan.Create("a", Formula()).WithUnit("age", Half));
        Refuse("InvalidText", AnalysisPlan.Create("a", Formula()).WithSample(SampleRule.RequireComplete(Half)));
        Refuse("InvalidText", AnalysisPlan.Create("a", Formula(levels: ["A", Half])));
        Refuse("InvalidText", AnalysisPlan.Create("a", Counts.On(Modeling.Formula.Continuous<int>(Half))));
        Refuse("InvalidText", AnalysisPlan.Create("a", Modeling.Formula.Binomial(Half, "n").On(Modeling.Formula.Continuous<int>("x"))));
        Refuse("InvalidText", AnalysisPlan.Create("a", Modeling.Formula.Binomial("s", Half).On(Modeling.Formula.Continuous<int>("x"))));
        Refuse("InvalidText", Plan(Estimand.LogOddsRatio(Half, At(12, "B"), At(12, "A"))));
        Refuse("LimitExceeded", Plan(), new() { MaxManifestBytes = 1000 });
        Refuse("LimitExceeded", Plan(), new() { MaxFileBytes = 1000 });
        Refuse("LimitExceeded", Plan(), new() { MaxDepth = 4 });
        Refuse("LimitExceeded", Plan(), new() { MaxColumns = 5 });
        Assert.Throws<ArgumentNullException>(() => Plan().Save(null!));
        Assert.Throws<ArgumentNullException>(() => AnalysisPlan.Load(null!));

        static void Refuse(string word, AnalysisPlan plan, SavedFileLimits? limits = null)
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => plan.Save(stream, limits));
            Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void TheReaderAppliesTheLimits()
    {
        var bytes = Save(Plan());
        SavedFileLimits exact = new() { MaxManifestBytes = bytes.Length, MaxFileBytes = bytes.Length, MaxDepth = 5, MaxColumns = 6 };
        Assert.Equal(bytes, Save(AnalysisPlan.Load(new MemoryStream(bytes), exact)));
        Refuse(new() { MaxManifestBytes = bytes.Length - 1 });
        Refuse(new() { MaxFileBytes = bytes.Length - 1 });
        Refuse(new() { MaxDepth = 4 });
        Refuse(new() { MaxColumns = 5 });

        // A stream with no end must not fill the memory.
        using var endless = new EndlessStream();
        AssertWord("LimitExceeded", () => AnalysisPlan.Load(endless, new() { MaxManifestBytes = 1 << 20 }));
        Assert.InRange(endless.BytesRead, 1 << 20, 1 << 22);

        void Refuse(SavedFileLimits limits) => AssertWord("LimitExceeded", () => AnalysisPlan.Load(new MemoryStream(bytes), limits));
    }

    [Fact]
    public void HalfOfASurrogatePairInAFileIsAnError()
    {
        var content = Compact(VersionOne);
        foreach (var place in new[] { "task", "successes", "year", "\"B\",\"C", "cell", "B-A" })
        {
            AssertWord("InvalidText", () => Load(Wrap(content.Replace(place, place + "\\ud800", StringComparison.Ordinal))));
        }

        AssertWord("InvalidText", () => Load(Wrap(content.Replace("\"intercept\"", "\"\\ud800\"", StringComparison.Ordinal))));
        AssertWord("InvalidText", () => Load(Wrap(content.Replace("\"age\":12", "\"\\ud800\":12", StringComparison.Ordinal))));
    }

    // Two sets of keys that fit in a small file can describe hundreds of millions of columns.
    [Fact]
    public void AWideInteractionFailsBeforeAnyStudyIsBound()
    {
        var keys = Enumerable.Range(0, 20_000).ToArray();
        var plan = AnalysisPlan.Create("wide", Counts.On(Modeling.Formula.Intercept +
            (Modeling.Formula.Categorical("a", levels: keys) * Modeling.Formula.Categorical("b", levels: keys))));
        Assert.StartsWith("LimitExceeded. ", Assert.Throws<NotSupportedException>(() => Save(plan)).Message, StringComparison.Ordinal);
        var input = $$"""'kind':'categorical','type':'int32','keys':[{{string.Join(",", keys)}}],'coding':'sum'}""";
        AssertWord("LimitExceeded", () => Load(Wrap(Minimal($$"""{'name':'a',{{input}},{'name':'b',{{input}}""", "['a'],['b'],['a','b']", ""))));
    }

    // The default hash code of each of these keys is zero. A lookup that used it would compare every pair of them, and one
    // that searched the list for each quantity would take as long.
    [Fact]
    public void TheTimeToLoadDoesNotGrowWithTheSquareOfTheKeysOrTheQuantities()
    {
        const int Keys = 90_000;
        const int Quantities = 20_000;
        var keys = Enumerable.Range(1, Keys).Select(i => ((long)i << 32) | (uint)i).ToArray();
        Assert.All(keys[..10], key => Assert.Equal(0, key.GetHashCode()));
        var quantities = Enumerable.Range(1, Quantities).Select(i =>
            Quantity("q" + i, $"'k':{keys[^i]}", $"'k':{keys[^(i + 1)]}"));
        var text = Wrap(Minimal($$"""{'name':'k','kind':'categorical','type':'int64','keys':[{{string.Join(",", keys)}}],'coding':'sum'}""",
            "['k']", string.Join(",", quantities)));
        var watch = Stopwatch.StartNew();
        Assert.Equal(Quantities, Load(text).Estimands.Count);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    // One predictor in the first of many products, and a profile with a value for each predictor.
    [Fact]
    public void TheTimeToLoadDoesNotGrowWithTheSquareOfTheInputs()
    {
        const int Count = 40_000;
        var names = Enumerable.Range(0, Count).Select(i => "x" + i).ToArray();
        var inputs = names.Select(name => $$"""{'name':'{{name}}','kind':'continuous','type':'int8','unit':'u','center':0,'divisor':1}""");
        var terms = names.Select(name => $"['{name}']").Concat(names.Skip(1).Select(name => $"['x0','{name}']"));
        var text = Wrap(Minimal(string.Join(",", inputs), string.Join(",", terms), Quantity("q", Values(1), Values(2))));
        var watch = Stopwatch.StartNew();
        Assert.Equal(2 * Count, Load(text).Description.Terms.Length);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));

        string Values(int value) => string.Join(",", names.Select(name => $"'{name}':{value}"));
    }

    // Each argument lists JSON values with ' in place of ".
    private static string Minimal(string inputs, string terms, string estimands) => $$"""
        {'format':'axiotypic.analysis-plan','version':1,'id':'p','response':{'family':'binomial','link':'logit',
        'successes':{'name':'s','type':'int32'},'trials':{'name':'n','type':'int32'}
        },'intercept':true,
        'inputs':[{{inputs}}],'terms':[{{terms}}],'estimands':[{{estimands}}]}
        """.ReplaceLineEndings("").Replace('\'', '"');

    private static string Quantity(string id, string first, string second) =>
        $$"""{'id':'{{id}}','kind':'logOddsRatio','first':{{{first}}},'second':{{{second}}},""" +
        "'direction':'firstMinusSecond','population':'fixedProfiles','allowsExtrapolation':false}";

    private static byte[] Save(AnalysisPlan plan)
    {
        using var stream = new MemoryStream();
        plan.Save(stream);
        Assert.True(stream.CanWrite);
        return stream.ToArray();
    }

    private static AnalysisPlan Load(byte[] bytes) => LoadBytes(bytes);

    private static AnalysisPlan Load(string text) => LoadBytes(Encoding.UTF8.GetBytes(text));

    private static AnalysisPlan LoadBytes(byte[] bytes) => AnalysisPlan.Load(new MemoryStream(bytes));

    private static string Compact(string text) => JsonSerializer.Serialize(
        JsonElement.Parse(text).GetProperty("content"), s_compact);

    // Adds the checksum that belongs to the content, so that a test reaches the checks after it.
    private static string Wrap(string content) =>
        $$"""{"content":{{content}},"sha256":"{{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))}}"}""";

    private static FormatException AssertWord(string word, Func<object> load)
    {
        var error = Assert.Throws<FormatException>(load);
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
        return error;
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        // A network stream can also give fewer bytes than were asked for.
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 7)]);
    }

    private sealed class EndlessStream : MemoryStream
    {
        public long BytesRead { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            BytesRead += buffer.Length;
            buffer.Fill((byte)' ');
            return buffer.Length;
        }
    }
}
