// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics;

/// <summary>Saves simulated studies and reads them again, with every status that a study can have.</summary>
public sealed class SavedStudiesTests
{
    private const double NaN = double.NaN;

    // Version 1 of the library's writer made this file from MakeReports.
    private const string VersionOne = "SavedFiles/mixed.v1.studies";

    private const string Content = """
        {"format":"axiotypic.study-simulation","version":1,"randomStreams":"philox4x64-10-v1","settings":[{"name":"claim","value":"p \u2264 0.05"},{"name":"note","value":""}],"values":["p","gain"],"statuses":["notStarted","completed","failed","canceled"],"failures":[{"type":"ArgumentException"},{"type":"InvalidOperationException"},{"type":"OperationCanceledException"}],"reports":[{"size":3,"seed":"9","studies":6,"status":{"array":"report0.status"},"truthKnown":{"array":"report0.truthKnown"},"truth":{"array":"report0.truth"},"results":{"array":"report0.results"},"failure":{"array":"report0.failure"}},{"size":3,"seed":"18446744073709551615","studies":2,"status":{"array":"report1.status"},"truthKnown":{"array":"report1.truthKnown"},"truth":{"array":"report1.truth"},"results":{"array":"report1.results"}}]}
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EveryStudyIsTheSameAfterALoad()
    {
        var reports = MakeReports();
        var loaded = Load(Save(reports));

        Assert.Equal(["p", "gain"], loaded.ValueNames);
        Assert.Equal([new("claim", "p ≤ 0.05"), new("note", "")], loaded.Settings);
        Assert.Equal(reports.Count, loaded.Reports.Count);
        foreach (var (report, saved) in reports.Zip(loaded.Reports))
        {
            Assert.Equal(report.ToString(), saved.ToString());
            Assert.Equal(report.Streams, saved.Streams);
            Assert.Equal((report.Completed, report.Failed, report.Canceled, report.NotStarted),
                (saved.Completed, saved.Failed, saved.Canceled, saved.NotStarted));
            Assert.Equal(report.GetRate(answer => answer.P <= 0.05), saved.GetRate(answer => answer["p"] <= 0.05));
            foreach (var (study, again) in report.Outcomes.Zip(saved.Outcomes))
            {
                Assert.Equal((study.Study, study.Status, Bits(study.Truth)), (again.Study, again.Status, Bits(again.Truth)));
                Assert.Equal(study.Failure?.GetType().Name, (again.Failure as SavedStudyException)?.TypeName);
                Assert.Equal(study.TryGetResult(out var result), again.TryGetResult(out var numbers));
                if (numbers is not null)
                {
                    Assert.Equal((Bits(result.P), Bits(result.Gain)), (Bits(numbers["p"]), Bits(numbers["gain"])));
                }
            }
        }

        // The reports have every status, and a study can fail before or after its data are made.
        Assert.Equal([StudyStatus.Completed, StudyStatus.Failed, StudyStatus.Failed, StudyStatus.Completed, StudyStatus.Canceled,
            StudyStatus.NotStarted], loaded.Reports[0].Outcomes.Select(study => study.Status));
        Assert.Equal([0.5, null, 1.5, NaN, 2.5, null], loaded.Reports[0].Outcomes.Select(study => study.Truth));
        Assert.True(double.IsNaN(loaded.Reports[0].GetRate(answer => answer["p"] <= 0.05).Rate));
        Assert.Contains("p, gain", Assert.Throws<KeyNotFoundException>(() => loaded.Reports[0].Outcomes[0].Result["P"]).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedStudyCanBeRepeatedFromTheFile()
    {
        var seen = new double[40];
        var report = StudySimulation.Run([5], 40, seed: 3, (size, random) => new SimulatedStudy<double[]>([.. Draw(random, size)], 0),
            (data, study, _) =>
            {
                seen[study.Index] = data.Sum();
                return data[0] < 0.1 ? throw new InvalidOperationException("Too low.") : data[0];
            }, cancellationToken: Token)[0];
        using var stream = new MemoryStream();
        StudySimulation.Save(stream, [report], [new("first", first => first)]);

        var saved = Load(stream.ToArray()).Reports[0];
        var failed = saved.Outcomes.First(study => study.Status == StudyStatus.Failed).Study;
        var random = PhiloxStreams.Create(saved.Seed, saved.Streams.Operation, saved.Size, failed.Index);
        Assert.Equal(failed.AnalysisSeed, random.NextUInt64());
        Assert.Equal(seen[failed.Index], Draw(random, saved.Size).Sum());

        static IEnumerable<double> Draw(IRandomSource random, int count) => Enumerable.Range(0, count).Select(_ => random.NextDouble()).ToArray();
    }

    [Fact]
    public void WorkersDoNotChangeTheFile()
    {
        Assert.Equal(Run(1), Run(4));

        static byte[] Run(int workers)
        {
            var reports = StudySimulation.Run([4, 2], 200, seed: 5, (_, random) => new SimulatedStudy<double>(random.NextDouble(), 0.5),
                (data, study, _) => study.Index % 7 == 3
                    ? throw (study.Index % 2 == 0 ? new InvalidOperationException() : new ArgumentException())
                    : data, workers, cancellationToken: Token);
            using var stream = new MemoryStream();
            StudySimulation.Save(stream, reports, [new("data", data => data)]);
            return stream.ToArray();
        }
    }

    [Fact]
    public void AMessageIsSavedOnlyOnRequest()
    {
        var reports = MakeReports();
        var bytes = Save(reports);
        Assert.False(Has(bytes, "private"));
        Assert.DoesNotContain("private", Failure(bytes).Message, StringComparison.Ordinal);

        // A file that is saved again has what the first one had.
        Assert.Equal(bytes, SaveAgain(Load(bytes), includeFailureMessages: false));
        Assert.Equal(bytes, SaveAgain(Load(bytes), includeFailureMessages: true));

        var full = Save(reports, includeFailureMessages: true);
        Assert.Equal("private β", Failure(full).Message);
        Assert.Equal(nameof(InvalidOperationException), Failure(full).TypeName);
        Assert.Equal(full, SaveAgain(Load(full), includeFailureMessages: true));
        Assert.Equal(bytes, SaveAgain(Load(full), includeFailureMessages: false));

        static SavedStudyException Failure(byte[] bytes) => Assert.IsType<SavedStudyException>(Load(bytes).Reports[0].Outcomes[2].Failure);
    }

    [Fact]
    public void TheFileHoldsTheDocumentedFields()
    {
        var expected = MakeFile(Content);
        Assert.Equal(SavedFitFile.ContentText(Save(MakeReports())), Content.Replace("\\u2264", "≤", StringComparison.Ordinal));

        // The writer pads and orders its parts as the documentation says.
        Assert.Equal(Save(MakeReports()), SaveAgain(Load(expected), includeFailureMessages: false));
    }

    [Fact]
    public void AFileOfVersionOneLoads()
    {
        var bytes = File.ReadAllBytes(VersionOne);
        Assert.Equal(bytes, Save(MakeReports()));
        Assert.Equal(bytes, SaveAgain(Load(bytes), includeFailureMessages: false));
        var info = SavedFileInfo.Read(new MemoryStream(bytes));
        Assert.Equal(("axiotypic.study-simulation", 1, SavedTrainingData.None), (info.Format, info.Version, info.TrainingData));
    }

    [Fact]
    public void AShortOrChangedFileIsAnError()
    {
        var bytes = File.ReadAllBytes(VersionOne);
        for (var i = 0; i < bytes.Length; i++)
        {
            Assert.Throws<FormatException>(() => Load(bytes[..i]));
            bytes[i] ^= 1;
            Assert.Throws<FormatException>(() => Load(bytes));
            bytes[i] ^= 1;
        }

        Assert.Throws<FormatException>(() => Load([.. bytes, 0]));
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.study-simulation", "axiotypic.item-bank")]
    [InlineData("UnknownVersion", "\"version\":1", "\"version\":2")]
    [InlineData("UnknownType", "philox4x64-10-v1", "philox4x64-10-v2")]
    [InlineData("UnknownType", "\"canceled\"", "\"stopped\"")]
    [InlineData("UnknownField", "\"settings\"", "\"note\":1,\"settings\"")]
    [InlineData("MissingField", "\"values\":[\"p\",\"gain\"],", "")]
    [InlineData("InvalidValue", "[\"p\",\"gain\"]", "[]")]
    [InlineData("DimensionMismatch", "[\"p\",\"gain\"]", "[\"p\"]")]
    [InlineData("RepeatedKey", "[\"p\",\"gain\"]", "[\"p\",\"p\"]")]
    [InlineData("InvalidValue", "[\"p\",\"gain\"]", "[\"p\",\" \"]")]
    [InlineData("RepeatedKey", "\"note\"", "\"claim\"")]
    [InlineData("InvalidValue", "\"note\"", "\"\"")]
    [InlineData("InvalidValue", "{\"type\":\"ArgumentException\"}", "{\"type\":\"\"}")]
    [InlineData("InvalidValue", ",{\"type\":\"OperationCanceledException\"}", "")]
    [InlineData("InvalidValue", "\"size\":3,\"seed\":\"9\"", "\"size\":0,\"seed\":\"9\"")]
    [InlineData("InvalidValue", "\"seed\":\"9\"", "\"seed\":9")]
    [InlineData("InvalidValue", "\"seed\":\"9\"", "\"seed\":\"09\"")]
    [InlineData("InvalidValue", "\"seed\":\"9\"", "\"seed\":\"-9\"")]
    [InlineData("InvalidValue", "18446744073709551615", "18446744073709551616")]
    [InlineData("DimensionMismatch", "\"studies\":6", "\"studies\":5")]
    [InlineData("InvalidValue", "\"studies\":6", "\"studies\":-6")]
    [InlineData("RepeatedKey", "18446744073709551615", "9")]
    public void AFileWithAWrongFieldIsAnError(string word, string old, string replacement) =>
        Fails(word, MakeFile(SavedFitFile.Replace(Content, old, replacement)));

    [Fact]
    public void TheNumbersOfAStudyMustFitItsStatus()
    {
        Fails("InvalidValue", MakeFile(Content, arrays => ((byte[])arrays["report0.status"].Values)[0] = 4));

        // A study that never started has no data, and one with a result has a true effect.
        Fails("InvalidValue", MakeFile(Content, arrays => ((bool[])arrays["report0.truthKnown"].Values)[5] = true));
        Fails("InvalidValue", MakeFile(Content, arrays => ((bool[])arrays["report0.truthKnown"].Values)[3] = false));
        Fails("InvalidValue", MakeFile(Content, arrays => ((double[])arrays["report0.truth"].Values)[1] = 1));

        // Only a study with a result has numbers, and only one without has a failure.
        Fails("InvalidValue", MakeFile(Content, arrays => ((double[])arrays["report0.results"].Values)[3] = 0.5));
        Fails("InvalidValue", MakeFile(Content, arrays => ((int[])arrays["report0.failure"].Values)[0] = 0));
        Fails("InvalidValue", MakeFile(Content, arrays => ((int[])arrays["report0.failure"].Values)[1] = -1));
        Fails("InvalidValue", MakeFile(Content, arrays => ((int[])arrays["report0.failure"].Values)[1] = 3));
        Fails("InvalidValue", MakeFile(Content, arrays => ((byte[])arrays["report1.status"].Values)[0] = 2));
    }

    [Fact]
    public void AFileWithoutReportsIsAnError()
    {
        var start = Content.IndexOf("\"reports\":[", StringComparison.Ordinal);
        Fails("InvalidValue", SavedFitFile.Wrap(Content[..start] + "\"reports\":[]}", []));
    }

    [Fact]
    public void ReportsThatShareRandomNumbersCannotBeSavedTogether()
    {
        var first = Simulate([2, 3], seed: 1);
        var again = Simulate([3], seed: 1);
        var message = Assert.Throws<ArgumentException>("reports", () => Save([.. first, .. again])).Message;
        Assert.Contains("size 3 and seed 1", message, StringComparison.Ordinal);
        Assert.NotNull(first[1].Streams.Intersect(again[0].Streams));

        // Another seed gives other studies.
        Assert.Equal(3, Load(Save([.. first, .. Simulate([3], seed: 2)])).Reports.Count);

        static IReadOnlyList<StudySimulationReport<Answer>> Simulate(int[] sizes, ulong seed) =>
            StudySimulation.Run(sizes, 2, seed, (_, random) => new SimulatedStudy<double>(random.NextDouble(), 0),
                (data, _, _) => new Answer(data, data), cancellationToken: Token);
    }

    [Fact]
    public void NothingIsWrittenIfTheReportsCannotBeSaved()
    {
        var reports = MakeReports();
        StudyValue<Answer> p = new("p", answer => answer.P);
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentNullException>("destination", () => StudySimulation.Save(null!, reports, [p]));
        Assert.Throws<ArgumentNullException>("reports", () => StudySimulation.Save<Answer>(stream, null!, [p]));
        Assert.Throws<ArgumentNullException>("values", () => StudySimulation.Save(stream, reports, null!));
        Assert.Throws<ArgumentNullException>("source", () => StudySimulation.Load(null!));
        Assert.Throws<ArgumentException>("reports", () => StudySimulation.Save(stream, [], [p]));
        Assert.Throws<ArgumentException>("values", () => StudySimulation.Save(stream, reports, []));
        Assert.Throws<ArgumentException>("values", () => StudySimulation.Save(stream, reports, [p, p]));
        Assert.Throws<ArgumentException>("settings", () => StudySimulation.Save(stream, reports, [p], new Dictionary<string, string> { [" "] = "x" }));
        Assert.Throws<ArgumentException>("name", () => new StudyValue<Answer>(" ", answer => answer.P));
        Assert.Throws<ArgumentNullException>("read", () => new StudyValue<Answer>("p", null!));

        Starts("InvalidText", () => StudySimulation.Save(stream, reports, [new("\ud800", answer => answer.P)]));
        Starts("InvalidText", () => StudySimulation.Save(stream, reports, [p], new Dictionary<string, string> { ["x"] = "\ud800" }));
        Starts("LimitExceeded", () => StudySimulation.Save(stream, reports, [p], limits: new SavedFileLimits { MaxFileBytes = 100 }));
        Assert.Throws<DivideByZeroException>(() => StudySimulation.Save(stream, reports, [new("p", _ => throw new DivideByZeroException())]));
        Assert.Equal(0, stream.Length);
        Assert.Throws<FormatException>(() => StudySimulation.Load(new MemoryStream(Save(reports)), new SavedFileLimits { MaxFileBytes = 100 }));

        static void Starts(string word, Action save) =>
            Assert.StartsWith(word + ". ", Assert.Throws<NotSupportedException>(save).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoSettingsWithOneNameAreRefusedEvenIfTheDictionaryKeepsBoth()
    {
        // This dictionary tells two copies of a text apart. A file does not.
        var settings = new Dictionary<string, string>(ReferenceEqualityComparer.Instance)
        {
            [new string('x', 1)] = "first",
            [new string('x', 1)] = "second",
        };
        Assert.Equal(2, settings.Count);
        using var stream = new MemoryStream();
        var message = Assert.Throws<ArgumentException>("settings",
            () => StudySimulation.Save(stream, MakeReports(), [new("p", answer => answer.P)], settings)).Message;
        Assert.Contains("'x'", message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void AMessageThatCannotBeReadDoesNotPreventASaveWithoutMessages()
    {
        var reports = StudySimulation.Run([1], 1, seed: 1, (_, _) => new SimulatedStudy<int>(0, 0),
            Answer (_, _, _) => throw new UnreadableException(), cancellationToken: Token);
        var failure = Assert.IsType<SavedStudyException>(Load(Save(reports)).Reports[0].Outcomes[0].Failure);
        Assert.Equal(nameof(UnreadableException), failure.TypeName);
        Assert.Throws<ObjectDisposedException>(() => Save(reports, includeFailureMessages: true));
    }

    [Fact]
    public void AFileOverTheLimitIsRefusedBeforeAnyResultIsRead()
    {
        var calls = 0;
        var reports = StudySimulation.Run([1, 2], 100, seed: 1, (_, _) => new SimulatedStudy<int>(0, 0), (_, _, _) => 0.5,
            cancellationToken: Token);
        StudyValue<double>[] values = [new("a", Read), new("b", Read)];
        using var stream = new MemoryStream();

        // Each of the 200 studies needs a status, a mark for its true effect, that effect and two numbers, so 26 bytes.
        Assert.Throws<NotSupportedException>(() => StudySimulation.Save(stream, reports, values,
            limits: new SavedFileLimits { MaxFileBytes = 5_199 }));
        Assert.Equal((0, 0), (calls, stream.Length));

        // The header and the manifest need room too, which only the finished file can show.
        Assert.Throws<NotSupportedException>(() => StudySimulation.Save(stream, reports, values,
            limits: new SavedFileLimits { MaxFileBytes = 5_200 }));
        Assert.Equal((400, 0), (calls, stream.Length));
        StudySimulation.Save(stream, reports, values);
        var size = stream.Length;
        using var exact = new MemoryStream();
        StudySimulation.Save(exact, reports, values, limits: new SavedFileLimits { MaxFileBytes = size });
        Assert.Equal(size, exact.Length);

        double Read(double result)
        {
            calls++;
            return result;
        }
    }

    /// <summary>Makes a report with every status, and one whose studies all have results.</summary>
    private static IReadOnlyList<StudySimulationReport<Answer>> MakeReports()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var next = -1;
        var mixed = StudySimulation.Run([3], 6, seed: 9,
            (_, _) => ++next == 1
                ? throw new ArgumentException("private data")
                : new SimulatedStudy<int>(next, next == 3 ? NaN : (next + 1) / 2.0),
            (data, _, token) =>
            {
                if (data == 2)
                {
                    throw new InvalidOperationException("private β");
                }

                if (data == 4)
                {
                    source.Cancel();
                    token.ThrowIfCancellationRequested();
                }

                return data == 0 ? new Answer(0.01, 2.25) : new Answer(NaN, double.NegativeInfinity);
            }, maxDegreeOfParallelism: 1, cancellationToken: source.Token);
        var full = StudySimulation.Run([3], 2, seed: ulong.MaxValue, (_, _) => new SimulatedStudy<int>(0, -0.0),
            (_, study, _) => new Answer(study.Index / 4.0, -0.0), maxDegreeOfParallelism: 1, cancellationToken: Token);
        return [.. mixed, .. full];
    }

    private static Dictionary<string, (Array Values, int[] Shape)> MakeArrays() => new()
    {
        ["report0.status"] = (new byte[] { 1, 2, 2, 1, 3, 0 }, [6]),
        ["report0.truthKnown"] = (new[] { true, false, true, true, true, false }, [6]),
        ["report0.truth"] = (new[] { 0.5, NaN, 1.5, NaN, 2.5, NaN }, [6]),
        ["report0.results"] = (new[] { 0.01, 2.25, NaN, NaN, NaN, NaN, NaN, double.NegativeInfinity, NaN, NaN, NaN, NaN }, [6, 2]),
        ["report0.failure"] = (new[] { -1, 0, 1, -1, 2, -1 }, [6]),
        ["report1.status"] = (new byte[] { 1, 1 }, [2]),
        ["report1.truthKnown"] = (new[] { true, true }, [2]),
        ["report1.truth"] = (new[] { -0.0, -0.0 }, [2]),
        ["report1.results"] = (new[] { 0, -0.0, 0.25, -0.0 }, [2, 2]),
    };

    private static byte[] MakeFile(string content, Action<Dictionary<string, (Array Values, int[] Shape)>>? change = null)
    {
        var arrays = MakeArrays();
        change?.Invoke(arrays);
        return SavedFitFile.Wrap(content, arrays);
    }

    private static byte[] Save(IReadOnlyList<StudySimulationReport<Answer>> reports, bool includeFailureMessages = false)
    {
        using var stream = new MemoryStream();
        StudySimulation.Save(stream, reports, [new("p", answer => answer.P), new("gain", answer => answer.Gain)],
            new Dictionary<string, string> { ["claim"] = "p ≤ 0.05", ["note"] = "" }, includeFailureMessages);
        return stream.ToArray();
    }

    private static byte[] SaveAgain(SavedStudies studies, bool includeFailureMessages)
    {
        using var stream = new MemoryStream();
        StudySimulation.Save(stream, studies.Reports,
            [.. studies.ValueNames.Select(name => new StudyValue<SavedStudyResult>(name, result => result[name]))], studies.Settings,
            includeFailureMessages);
        return stream.ToArray();
    }

    private static SavedStudies Load(byte[] bytes)
    {
        using var stream = new SavedFitFile.ForwardOnlyStream(bytes);
        return StudySimulation.Load(stream);
    }

    private static void Fails(string word, byte[] file) =>
        Assert.StartsWith(word + ". ", Assert.Throws<FormatException>(() => Load(file)).Message, StringComparison.Ordinal);

    private static bool Has(byte[] bytes, string text) => bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    private static long? Bits(double? value) => value is { } number ? BitConverter.DoubleToInt64Bits(number) : null;

    private readonly record struct Answer(double P, double Gain);

    private sealed class UnreadableException : Exception
    {
        public override string Message => throw new ObjectDisposedException("model");
    }
}
