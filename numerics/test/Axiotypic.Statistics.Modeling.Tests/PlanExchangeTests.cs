// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The C# half of a check that a plan saved in one language binds in the same way in the other.</summary>
/// <remarks>
/// AnalysisPlanTests.fs in the F# test project starts each test here in a new process, and gives both languages one folder.
/// It holds the plan, <c>study.bits</c> for the design and the weights of each study as they were before the plan was
/// saved, a record of the first study, another analysis of the first study, a record of the second as its replication, and
/// a public report of the first and the last. Run alone, each test uses its own folder and <see cref="Load"/> writes the files before reading them.
/// </remarks>
public sealed class PlanExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_PLAN_EXCHANGE";

    [Fact]
    public void Save() => InFolder((folder, _) => SaveAll(folder));

    [Fact]
    public void Load() => InFolder((folder, isShared) =>
    {
        if (!isShared)
        {
            SaveAll(folder);
        }

        var bytes = File.ReadAllBytes(Path.Combine(folder, "study.plan.json"));
        using var stream = new MemoryStream(bytes);
        var plan = AnalysisPlan.Load(stream);

        // The same plan has the same bytes, whichever language wrote it.
        Assert.Equal(bytes, Bytes(plan));
        Assert.Equal(bytes, Bytes(ReplicationStudy.Plan()));
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "study.bits")), Bits(plan));

        // The fingerprints in the record come from rows that each language made for itself.
        var recordBytes = File.ReadAllBytes(Path.Combine(folder, "original.run"));
        using var recordStream = new MemoryStream(recordBytes);
        Assert.Equal(recordBytes, RecordBytes(RunRecord.Load(recordStream)));
        Assert.Equal(recordBytes, RecordBytes(Record(plan)));

        // The replication starts from the record in the file, which the other language can have made.
        recordStream.Position = 0;
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "replication.run")), RecordBytes(Replicate(RunRecord.Load(recordStream))));

        // So does the other analysis of the first study. Its link names the bytes of the file.
        recordStream.Position = 0;
        var again = File.ReadAllBytes(Path.Combine(folder, "reanalysis.run"));
        Assert.Equal(again, RecordBytes(Reanalyze(RunRecord.Load(recordStream))));
        var earlier = RunRecord.Load(new MemoryStream(again)).Request.Reanalyzed!;
        Assert.Equal($"run-v1:{Convert.ToHexStringLower(SHA256.HashData(recordBytes))}", earlier.RunFingerprint);
        Assert.Equal((AnalysisKind.Exploratory, "A wider prior"), (earlier.Kind, earlier.Reason));

        // The files of both attempts make one history, and only the first has an estimate.
        var history = StudyHistory.Create(RunRecord.Load(new MemoryStream(again)), RunRecord.Load(new MemoryStream(recordBytes)));
        Assert.Equal(earlier.RunFingerprint, history.Primary.RunFingerprint);
        Assert.Equal([1.239, null, null], history.Compare(ReplicationStudy.Effect).Estimates.Select(item => item.Effect?.Estimate));

        // Each report says what this language says about the record, and can be made again from its own file.
        CheckReport(folder, "original", parent: null, reason: "No start had a finite density.", estimate: 1.2);
        CheckReport(folder, "replication", parent: "original", reason: null, estimate: null);

        // The report about the second attempt lists both, whichever language made the records.
        var reportBytes = File.ReadAllBytes(Path.Combine(folder, "reanalysis.report.json"));
        Assert.Equal(reportBytes, ReportBytes(HistoryReport(history)));
        var report = PublicReport.Load(new MemoryStream(reportBytes));
        Assert.Equal(reportBytes, ReportBytes(PublicReport.Create(history, 2, report.Disclosure)));
        Assert.Equal([(1, null, null), (2, AnalysisKind.Exploratory, "A wider prior")],
            report.Attempts.Select(attempt => (attempt.Number, attempt.Kind, attempt.Reason)));
    });

    private static void CheckReport(string folder, string name, string? parent, string? reason, double? estimate)
    {
        var record = RunRecord.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(folder, $"{name}.run"))));
        var bytes = File.ReadAllBytes(Path.Combine(folder, $"{name}.report.json"));
        Assert.Equal(bytes, ReportBytes(Report(record)));

        var report = PublicReport.Load(new MemoryStream(bytes));
        Assert.Equal(bytes, ReportBytes(PublicReport.Create(record, report.Disclosure)));
        Assert.Equal((name, "v1", 9, 4101UL), (report.StudyId, report.Revision, report.RowCount, report.Seed));
        Assert.Equal(AnalysisKind.Planned, report.Disclosure.Kind);
        Assert.Equal(parent, report.Parent?.StudyId);
        Assert.Equal(reason, report.Outcomes[1].Reason);
        Assert.Equal(estimate, report.Outcomes[0].Effects.SingleOrDefault()?.Estimate);
    }

    private static void SaveAll(string folder)
    {
        var plan = ReplicationStudy.Plan();
        File.WriteAllBytes(Path.Combine(folder, "study.plan.json"), Bytes(plan));
        File.WriteAllBytes(Path.Combine(folder, "study.bits"), Bits(plan));
        File.WriteAllBytes(Path.Combine(folder, "original.run"), RecordBytes(Record(plan)));
        File.WriteAllBytes(Path.Combine(folder, "replication.run"), RecordBytes(Replicate(Record(plan))));
        File.WriteAllBytes(Path.Combine(folder, "reanalysis.run"), RecordBytes(Reanalyze(Record(plan))));
        File.WriteAllBytes(Path.Combine(folder, "original.report.json"), ReportBytes(Report(Record(plan))));
        File.WriteAllBytes(Path.Combine(folder, "replication.report.json"), ReportBytes(Report(Replicate(Record(plan)))));
        File.WriteAllBytes(Path.Combine(folder, "reanalysis.report.json"),
            ReportBytes(HistoryReport(StudyHistory.Create(Record(plan), Reanalyze(Record(plan))))));
    }

    private static PublicReport HistoryReport(StudyHistory history) => PublicReport.Create(history, 2,
        Disclosure.Create(AnalysisKind.Exploratory, "https://example.org/analysis, commit 4f2a", "Ask the data committee.").ReleaseAttemptReason(history.Attempts[1]));

    // The F# half makes the same choices. The report of the replication does not say why its second method was blocked.
    private static PublicReport Report(RunRecord record)
    {
        var disclosure = Disclosure.Create(AnalysisKind.Planned, "https://example.org/analysis, commit 4f2a", "Ask the data committee.")
            .WithRemark("The counts are made up.").WithSignificantDigits(2).ReleaseDetails(ReplicationStudy.Wald, "standardError");
        return PublicReport.Create(record, record.Request.Parent is null ? disclosure.ReleaseReason(ReplicationStudy.Nuts) : disclosure);
    }

    private static byte[] ReportBytes(PublicReport report)
    {
        using var stream = new MemoryStream();
        report.Save(stream);
        return stream.ToArray();
    }

    private static RunRecord Record(AnalysisPlan plan)
    {
        var bound = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original, "original"), ReplicationStudy.OriginalRequest);
        return RunRecordTests.Finish(bound, MethodOutcome.Succeeded(bound, ReplicationStudy.Wald, [RunRecordTests.WaldEffect()]),
            MethodOutcome.Failed(bound, ReplicationStudy.Nuts, "No start had a finite density."));
    }

    // The same seed as the first study, so the second method must not run.
    private static RunRecord Replicate(RunRecord original)
    {
        var bound = original.Plan.Bind(ReplicationStudy.Data(ReplicationStudy.Replication, "replication"), ReplicateTests.Replicate(original, 4101));
        return RunRecordTests.Finish(bound, MethodOutcome.Blocked(bound, ReplicationStudy.Nuts, "StreamOverlap"));
    }

    // The sampler failed for the first record, so this analysis has another prior.
    private static RunRecord Reanalyze(RunRecord original)
    {
        var nuts = MethodSpec.Create(ReplicationStudy.Nuts, "nuts-logit", 1, ReplicationStudy.Effect)
            .WithSettings(MethodValues.Empty.With("priorStandardDeviation", 2)).WithStreams(RandomStreamOperation.BayesianFit, 4)
            .WithCode(MethodCode.Create("https://example.org/analysis", "4f2a", "Fit.run"));
        var plan = AnalysisPlan.Create("task-success-v2", ReplicationStudy.Formula(Center.At(10))).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell")).WithEstimand(original.Plan.Estimands[0]).WithMethod(nuts);
        var bound = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original, "original"),
            RunRequest.Reanalyze(original, 4102, AnalysisKind.Exploratory, "A wider prior"));
        return RunRecordTests.Finish(bound, MethodOutcome.Failed(bound, ReplicationStudy.Nuts, "No start had a finite density."));
    }

    private static byte[] RecordBytes(RunRecord record)
    {
        using var stream = new MemoryStream();
        record.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Bytes(AnalysisPlan plan)
    {
        using var stream = new MemoryStream();
        plan.Save(stream);
        return stream.ToArray();
    }

    // The design and then the weights of the estimand, for each study.
    private static byte[] Bits(AnalysisPlan plan)
    {
        var original = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original, "original"), ReplicationStudy.OriginalRequest);
        var replication = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Replication, "replication"), ReplicationStudy.ReplicationRequest);
        return [.. new[] { original, replication }.SelectMany(Values).SelectMany(BitConverter.GetBytes)];

        static IEnumerable<double> Values(BoundAnalysis bound)
        {
            var design = bound.Specification.Design;
            return Enumerable.Range(0, design.RowCount).SelectMany(row => design.RowSpan(row).ToArray())
                .Concat(bound.Resolve(ReplicationStudy.Effect).Contrast.RowSpan(0).ToArray());
        }
    }

    private static void InFolder(Action<string, bool> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared, true);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-plan-");
        try
        {
            test(folder.FullName, false);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
