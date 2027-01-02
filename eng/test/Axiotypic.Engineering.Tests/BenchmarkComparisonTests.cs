// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Benchmarking;
using Axiotypic.Benchmarking.Suite;
using Axiotypic.Engineering.Tests;
using Axiotypic.Numerics.SciPyComparison;
using Axiotypic.Statistics.Bayesian.PyMCComparison;

namespace Axiotypic.Engineering;

/// <summary>Checks the parts of the benchmark comparisons that decide whether an answer is right and a version slower.</summary>
public sealed class BenchmarkComparisonTests
{
    private static readonly Machine s_machine = new("", 1, 128, "", "", "", "", "", "", "", "", "", "", 9);

    private static readonly double[] s_steady = [0.98, 1.01, 1.00, 0.99, 1.02, 1.00, 1.01, 0.99, 1.00];

    [Theory]
    [InlineData(1.0, "WithinLimit")]
    [InlineData(1.5, "Slower")]
    [InlineData(1.1, "Unclear")]
    [InlineData(0.5, "Faster")]
    [InlineData(0.95, "WithinLimit")]
    public void TheVerdictComparesTheWholeIntervalWithTheLimit(double change, string expected)
    {
        var judgment = Judgment.Of(s_steady.Select(r => r * change), 1.1);

        Assert.Equal(expected, judgment.Verdict.ToString());
        Assert.Equal(change, judgment.Median, 12);
    }

    [Fact]
    public void OneFreakPairOfNineDoesNotChangeTheVerdict()
    {
        double[] slower = [1.5, 1.5, 1.5, 1.5, 0.2, 1.5, 1.5, 1.5, 1.5];
        double[] same = [1, 1, 1, 1, 7, 1, 1, 1, 1];

        Assert.Equal(Verdict.Slower, Judgment.Of(slower, 1.1).Verdict);
        Assert.Equal(Verdict.WithinLimit, Judgment.Of(same, 1.1).Verdict);
    }

    // The largest number of ratios to leave out at each end with P(X <= number) <= 0.02 for X ~ Binomial(pairs, 1/2).
    // For 9 pairs, P(X <= 1) = 10/512 = 0.0195. For 12, P(X <= 2) = 79/4096 = 0.0193. The rest are from the same sums.
    [Theory]
    [InlineData(6, 0)]
    [InlineData(8, 0)]
    [InlineData(9, 1)]
    [InlineData(11, 1)]
    [InlineData(12, 2)]
    [InlineData(20, 4)]
    public void TheEndsOfTheIntervalHaveARiskOfAtMostTwoPercent(int pairs, int leftOut)
    {
        var judgment = Judgment.Of(Enumerable.Range(1, pairs).Select(i => (double)i).Reverse(), 1.1);

        Assert.Equal(1 + leftOut, judgment.Low);
        Assert.Equal(pairs - leftOut, judgment.High);
    }

    [Fact]
    public void TooFewPairsAreRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Judgment.Of(s_steady[..5], 1.1));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    public void ARatioThatIsNotAPositiveNumberIsRefused(double ratio) =>
        Assert.Throws<ArgumentException>(() => Judgment.Of([.. s_steady[1..], ratio], 1.1));

    [Fact]
    public void StanReadsTheLogDensityAndEachDerivative() =>
        Assert.Equal(new[] { -1.5, 0.002, 3 }, StanCsv.ReadPoint("-1.5,2e-3,3", "schools", 5, 2));

    [Theory]
    [InlineData("-inf,1,2")]
    [InlineData("inf,1,2")]
    [InlineData("+inf,1,2")]
    [InlineData("NaN,1,2")]
    [InlineData("1,-inf,2")]
    [InlineData("1,2,invalid")]
    [InlineData("1,2")]
    public void AnInvalidStanRowIdentifiesTheModelAndPoint(string row)
    {
        var error = Assert.Throws<InvalidDataException>(() => StanCsv.ReadPoint(row, "schools", 5, 2));
        Assert.Contains("schools at point 5", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASamplerThatNeverMovedIsAFailure()
    {
        var still = Score.Measure(new(Enumerable.Repeat(1.5, 4 * 500).ToArray(), 4, 500, 1));
        var random = new Random(1);
#pragma warning disable CA5394 // Any draws that vary will do.
        var moving = Score.Measure(new([.. Enumerable.Range(0, 4 * 500).Select(_ => random.NextDouble())], 4, 500, 1));
#pragma warning restore CA5394

        var error = Assert.Throws<InvalidDataException>(() => still.UsableBulk("the new version with seed 100"));
        Assert.Contains("the new version with seed 100", error.Message, StringComparison.Ordinal);
        Assert.Equal(moving.Bulk, moving.UsableBulk("any"));
    }

    [Theory]
    [InlineData("8", 8)]
    [InlineData("8.9", null)]
    [InlineData("-8", null)]
    [InlineData("many", null)]
    public void ACountIsAWholeNumber(string text, int? expected) =>
        Assert.Equal(expected, Parse("--pairs", text)!.Count("--pairs", 9));

    [Theory]
    [InlineData("1.25", 1.25)]
    [InlineData("Infinity", null)]
    [InlineData("NaN", null)]
    [InlineData("1,25", null)]
    public void ALimitIsAFiniteNumber(string text, double? expected) =>
        Assert.Equal(expected, Parse("--limit", text)!.Ratio("--limit", 1.1));

    [Fact]
    public void ArgumentsSelectPartsAndNamesInAnyOrder()
    {
        var chosen = Parse("radon", "--pairs", "12", "fits")!;

        Assert.Equal(["fits"], chosen.Parts);
        Assert.Equal(["radon"], chosen.Names);
        Assert.Equal(12, chosen.Count("--pairs", 9));
        Assert.Equal(1.1, chosen.Ratio("--limit", 1.1));
        Assert.Equal(["schools", "radon"], Parse("fits")!.Names);
        Assert.Null(Parse("nothing"));
        Assert.Null(Parse("--pairs"));
        Assert.Equal("12", chosen.Text("--pairs"));
        Assert.Null(chosen.Text("--limit"));
    }

    [Fact]
    public void TheTableNamesWhatIsSlowerWrongOrNew()
    {
        using var output = new StringWriter();

        var code = Compare(output, (name, _, _) => name switch
        {
            "slow" => [new("one-thread", "one-thread", Times(1.5)), new("all-threads", "all-threads", [])],
            "wrong" => throw new InvalidDataException("different answers"),
            "added" => null,
            _ => [new("one-thread", "one-thread", Times(1)), new("all-threads", "all-threads", Times(1))],
        });

        Assert.Equal(1, code);
        var text = output.ToString();
        Assert.Contains("| slow | 1.50 (1.48 to 1.52), then 1.50 (1.48 to 1.52) **slower** |  |", text, StringComparison.Ordinal);
        Assert.Contains("| wrong | failed | |", text, StringComparison.Ordinal);
        Assert.Contains("| added | new | |", text, StringComparison.Ordinal);
        Assert.Contains("| steady | 1.00 (0.99 to 1.01) | 1.00 (0.99 to 1.01) |", text, StringComparison.Ordinal);
        Assert.Contains("Slower both times: slow (one-thread).", text, StringComparison.Ordinal);
        Assert.Contains("Could not compare: wrong (different answers).", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1.5, 1)]
    [InlineData(1.1, 0)]
    [InlineData(1.0, 0)]
    public void ASlowResultFailsOnlyWhenNewPairsAreSlowToo(double again, int expected)
    {
        using var output = new StringWriter();
        var calls = new List<string>();

        var code = Compare(output, (name, parts, firstPair) =>
        {
            calls.Add($"{name} {string.Join('+', parts)} from {firstPair}");
            var times = name == "slow" ? Times(firstPair == 0 ? 1.5 : again) : Times(1);
            return [new("one-thread", "one-thread", times), new("all-threads", "all-threads", firstPair == 0 ? Times(1) : [])];
        });

        Assert.Equal(expected, code);
        // Only the slow part runs again, and its pairs have new numbers, so a fit gets new seeds.
        Assert.Equal(["slow one-thread+all-threads from 0", "slow one-thread from 9", "wrong one-thread+all-threads from 0"], calls[..3]);
        Assert.Equal(5, calls.Count);
        Assert.Contains(expected == 1 ? "**slower** |" : "*not confirmed* |", output.ToString(), StringComparison.Ordinal);
        Assert.Contains(expected == 1 ? "Slower both times: slow (one-thread)." : "No slowdown beyond the limit in any case.",
            output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AMeasureThatIsOnlyReportedNeverFailsOrRunsAgain()
    {
        using var output = new StringWriter();
        var calls = 0;

        var code = Compare(output, (_, _, _) =>
        {
            calls++;
            return [new("one-thread", "time", Times(1)), new("one-thread", "steps", Times(1.5), CanFail: false)];
        });

        Assert.Equal(0, code);
        Assert.Equal(4, calls);
        Assert.Contains("| slow | 1.00 (0.99 to 1.01) | 1.50 (1.48 to 1.52) *above the limit* |", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDataHoldEachRatioThatTheTableSumsUp()
    {
        var rows = new List<JsonObject>();

        _ = Compare(TextWriter.Null, (name, _, firstPair) => name switch
        {
            "slow" => [new("one-thread", "time", firstPair == 0 ? Times(1.5) : Times(1.2)), new("all-threads", "time", [])],
            "wrong" => throw new InvalidDataException("different answers"),
            "added" => null,
            _ => [new("one-thread", "steps", Times(1), CanFail: false)],
        }, rows.Add);

        Assert.Equal(
        [
            $$"""{"kind":"ratio","name":"slow","part":"one-thread","measure":"time","round":1,"canFail":true,"ratios":{{Json(1.5)}}}""",
            $$"""{"kind":"ratio","name":"slow","part":"one-thread","measure":"time","round":2,"canFail":true,"ratios":{{Json(1.2)}}}""",
            """{"kind":"incomparable","name":"wrong","reason":"different answers"}""",
            """{"kind":"new","name":"added"}""",
            $$"""{"kind":"ratio","name":"steady","part":"one-thread","measure":"steps","round":1,"canFail":false,"ratios":{{Json(1)}}}""",
        ], rows.Select(r => r.ToJsonString()));

        static string Json(double change) => JsonSerializer.Serialize(Times(change));
    }

    [Fact]
    public void ACaseThatFailsWhenMeasuredAgainHasNoRatios()
    {
        var rows = new List<JsonObject>();

        var code = Compare(TextWriter.Null, (_, _, firstPair) => firstPair == 0
            ? [new("one-thread", "time", Times(2)), new("all-threads", "time", [])]
            : throw new InvalidDataException("different answers"), rows.Add);

        Assert.Equal(1, code);
        Assert.All(rows, row => Assert.Equal("incomparable", (string?)row["kind"]));
        Assert.NotEmpty(rows);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void AComparisonDoesNotWriteOverAnEarlierFile()
    {
        using var directory = new TemporaryDirectory();
        var repository = new GitRepository(directory.Path);
        repository.Git("commit", "--quiet", "--allow-empty", "--message", "Baseline");
        var file = Path.Combine(directory.Path, "results.jsonl");
        File.WriteAllText(file + ".tmp", "other");

        // Another program creates the file after this one started.
        var code = OldVersion.Compare(directory.Path, "HEAD", "case", file, () =>
        {
            File.WriteAllText(file, "earlier");
            return s_machine;
        }, 1.1, (_, _) => throw new InvalidOperationException(), TextWriter.Null);

        Assert.Equal(2, code);
        Assert.Equal("earlier", File.ReadAllText(file));
        Assert.Equal("other", File.ReadAllText(file + ".tmp"));
        Assert.Equal(2, Directory.GetFiles(directory.Path).Length);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public void TheDataSayThatTheOlderLibraryDoesNotCompile()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var root = directory.FullName;
            File.WriteAllText(Path.Combine(root, "Compare.cs"), "#:property PublishAot=false\nMissing.Member();\n");
            WeeklyBenchmarkTests.Git(root, null, "init", "--quiet", "--initial-branch=main");
            var commit = WeeklyBenchmarkTests.Commit(root, "note.txt", 0);
            var file = Path.Combine(root, "results.jsonl");
            using var table = new StringWriter();

            var code = OldVersion.Compare(root, "main", "case", file, () => s_machine, 1.1,
                (_, _) => throw new InvalidOperationException(), table);

            Assert.Equal(1, code);
            Assert.Contains("Could not compare: any case", table.ToString(), StringComparison.Ordinal);
            var rows = File.ReadAllLines(file).Select(line => JsonNode.Parse(line)!.AsObject()).ToArray();
            Assert.Equal(2, rows.Length);
            Assert.Equal(commit[..12], (string?)rows[0]["baseline"]);
            Assert.Equal(1.1, (double?)rows[0]["limit"]);
            Assert.Equal($$"""{"kind":"incomparable","name":null,"reason":"the timing code does not compile with the library of {{commit[..12]}}"}""",
                rows[1].ToJsonString());
        }
        finally
        {
            WeeklyBenchmarkTests.DeleteRepository(directory);
        }
    }

    [Theory]
    [InlineData("/old/eng/benchmarks/suite/Case.cs(3,7): error CS0246: The type or namespace name 'Real' could not be found", true)]
    [InlineData("/sdk/Microsoft.NET.Sdk.targets(266,5): error NETSDK1045: The current .NET SDK does not support it", false)]
    [InlineData("/old/Library.csproj : error NU1301: Unable to load the service index", false)]
    public void OnlyACompilerErrorMeansThatTheVersionsDoNotFit(string output, bool expected) =>
        Assert.Equal(expected, OldVersion.IsIncompatible(output));

    [Fact]
    public void ANewCaseAloneIsNoFailure() => Assert.Equal(0, Compare(TextWriter.Null, (_, _, _) => null));

    // The compiler writes the path of the file first, on Windows with the other slash.
    [Theory]
    [InlineData("/tmp/old/x/Cases/One.cs(9,5): error CS0117: no", "One.cs")]
    [InlineData("""  C:\old\Cases\One.cs(9,5): error CS0117: no [C:\old\Compare.csproj]""", "One.cs")]
    [InlineData("/old/Cases/One.cs(9,5): error CS0117: no\n/old/Cases/One.cs(9,5): error CS0117: no\n/old/Cases/Two.cs(1,1): error CS0246: no",
        "One.cs Two.cs")]
    [InlineData("/old/Cases/One.cs(9,5): error CS0117: no\n/old/eng/benchmarks/Machine.cs(1,1): error CS0246: no", "")]
    [InlineData("/old/Cases/One.cs(9,5): warning CS0618: old", "")]
    [InlineData("error NU1101: no package", "")]
    public void OnlyErrorsInCasesLeaveCasesOut(string output, string expected) =>
        Assert.Equal(expected, string.Join(' ', OldVersion.CasesWithErrors(output)));

    [Fact]
    public void AnswersAgreeWithinTheTolerance()
    {
        var item = new Doubling();

        Assert.Null(item.Disagreement([1, 1000], [1.5, 1000]));
        Assert.NotNull(item.Disagreement([1, 1000], [2.5, 1000]));
        Assert.NotNull(item.Disagreement([1, 1000], [1, 1000, 1]));
        Assert.NotNull(item.Disagreement([1, double.NaN], [1, 1000]));
        Assert.NotNull(item.Disagreement([], []));
        Assert.Null(item.Disagreement([0, 0], [0, 0]));
        Assert.NotNull(item.Disagreement([0, 0], [0, 1e-300]));
    }

    // The first outputs of SplitMix64 for the seed 1234567 are 6457827717110365317 and 3203168211198807973.
    [Fact]
    public void TheInputsComeFromAFixedSequence() =>
        Assert.Equal([(6457827717110365317 >> 11) / Math.Pow(2, 53), (3203168211198807973 >> 11) / Math.Pow(2, 53)],
            new FixedRandom(1234567).Values(2));

    [Fact]
    public void ABootstrapIntervalMustEndAboveItsStart()
    {
        var item = new BootstrapCase();

        Assert.Null(item.Disagreement([1, 2], [1.05, 2]));
        Assert.NotNull(item.Disagreement([1, 2], [1.1, 2]));
        Assert.NotNull(item.Disagreement([2, 1], [1, 2]));
        Assert.NotNull(item.Disagreement([1, 2], [2, 1]));
        Assert.NotNull(item.Disagreement([1, 1], [1, 1]));
    }

    [Fact]
    public void AnOlderVersionBuildsWithoutTheProjectsThatItLacks()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var program = directory.CreateSubdirectory("program").FullName;
            File.WriteAllText(Path.Combine(directory.CreateSubdirectory("Old").FullName, "Old.csproj"), "");
            string[] lines = ["#:property A=b", "#:project ../Old/Old.csproj", "#:project ../Old", "#:project ../New/New.csproj", "#:project ../New", "return 0;"];

            var left = OldVersion.WithoutMissingProjects(lines, program);

            Assert.Equal(["#:property A=b", "#:project ../Old/Old.csproj", "#:project ../Old", "return 0;"], left);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // A command whose parts and cases all give false here has nothing to time, and must not report success.
    [Theory]
    [InlineData("one-thread", false, false, true)]
    [InlineData("all-threads", false, false, false)]
    [InlineData("all-threads", true, false, true)]
    [InlineData("all-threads", false, true, true)]
    public void ACaseOnOneThreadIsTimedWithAllThreadsOnlyNextToPython(string part, bool usesThreads, bool python, bool expected) =>
        Assert.Equal(expected, SuiteProgram.IsTimed(part, new Doubling(usesThreads), python));

    [Fact]
    public void AFileOfResultsAcceptsOnlyTheSameMachineAndMethod()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "new", "machine.jsonl");
            using var error = new StringWriter();
            ResultFile.Open(path, Machine("a"), error)!.Add(["""{"case":"one"}"""]);

            var again = ResultFile.Open(path, Machine("a"), error)!;
            Assert.Equal("one", (string)Assert.Single(again.Earlier)["case"]!);
            Assert.Equal("", error.ToString());
            Assert.Null(ResultFile.Open(path, Machine("b"), error));
            Assert.Contains("harness: a in the file, b now", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        static JsonObject Machine(string harness) => new() { ["kind"] = "machine", ["harness"] = harness };
    }

    [Fact]
    public void TheReportComparesStanToolchainsEvenWhenTheFirstFilePredatesStan()
    {
        var older = new Results("older", JsonElement.Parse("""{"kind":"machine"}"""), []);
        var first = new Results("first", JsonElement.Parse("""{"cmdStan":"2.40.0","compiler":"-O3"}"""), []);
        var second = new Results("second", JsonElement.Parse("""{"cmdStan":"2.39.0","compiler":"-O0"}"""), []);
        using var output = new StringWriter();

        ReportTables.Machines([older, first, second], output);

        var text = output.ToString();
        Assert.Contains("| cmdStan |  | 2.40.0 | 2.39.0 |", text, StringComparison.Ordinal);
        Assert.Contains("| compiler |  | -O3 | -O0 |", text, StringComparison.Ordinal);
        Assert.Contains("The files also differ in: cmdStan, compiler.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportIgnoresMissingAndEmptyCompilerSettings()
    {
        var older = new Results("older", JsonElement.Parse("{}"), []);
        var empty = new Results("empty", JsonElement.Parse("""{"cmdStan":"","compiler":""}"""), []);
        var stan = new Results("stan", JsonElement.Parse("""{"cmdStan":"2.40.0","compiler":"-O3"}"""), []);
        using var output = new StringWriter();

        ReportTables.Machines([older, empty, stan], output);

        Assert.DoesNotContain("differ", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportDividesTheOtherTimeByOursAndMarksAnUnclearOrder()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(file,
            [
                """{"kind":"machine","processor":"any"}""",
                """{"kind":"check","part":"one-thread","case":"sum","size":2000,"unit":"values","gap":1E-16,"tolerance":1E-10}""",
                .. Times(2000, "axiotypic", 1, 1.1, 1.2), .. Times(2000, "scipy", 3, 3.3, 3.6),
                .. Times(10, "axiotypic", 1, 1.1, 1.2), .. Times(10, "scipy", 1.15, 1.32, 1.4),
            ]);
            using var output = new StringWriter();

            SuiteReport.Write("SciPy", [file], output);

            Assert.Contains("| sum | 2,000 values | 3.00 |", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("| sum | 10 values | ~1.20 |", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("| sum | 2,000 values | SciPy | 3,300,000 |", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }

        static IEnumerable<string> Times(int size, string engine, params double[] seconds) => seconds.Select(s =>
            FormattableString.Invariant($$"""{"kind":"time","part":"one-thread","case":"sum","size":{{size}},"unit":"values","engine":"{{engine}}","threads":1,"seconds":{{s}}}"""));
    }

    private static int Compare(TextWriter output, Measurement measure, Action<JsonObject>? record = null) =>
        VersionTable.Write(("old", "new"), "case", ["Time on one thread", "Time on all threads"],
            ["slow", "wrong", "added", "steady"], ["one-thread", "all-threads"], 9, 1.1, measure, output, record);

    private static List<double> Times(double change) => [.. s_steady.Select(r => change * r)];

    private static Selection? Parse(params string[] arguments) =>
        Selection.Parse(arguments, ["gradients", "fits"], ["schools", "radon"], ["--pairs", "--limit"], []);
    private sealed class Doubling(bool usesThreads = false) : Case
    {
        internal override string Name => "doubling";

        internal override string Unit => "values";

        internal override int[] Sizes => [1, 2];

        internal override double Tolerance => 1e-3;

        internal override bool UsesThreads => usesThreads;

        internal override Dictionary<string, double[]> Inputs(int size) => new() { ["x"] = new double[size] };

        internal override Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads) =>
            Calculation.Of(() => inputs["x"].Select(x => 2 * x), values => [.. values]);
    }
}
