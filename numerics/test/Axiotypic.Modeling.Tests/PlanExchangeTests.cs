// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>The C# half of a check that a plan saved in one language binds in the same way in the other.</summary>
/// <remarks>
/// AnalysisPlanTests.fs in the F# test project starts each test here in a new process, and gives both languages one folder.
/// It holds the plan, and <c>study.bits</c> for the design and the weights of each study as they were before the plan was
/// saved. Run alone, each test uses its own folder and does both halves.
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
    });

    private static void SaveAll(string folder)
    {
        var plan = ReplicationStudy.Plan();
        File.WriteAllBytes(Path.Combine(folder, "study.plan.json"), Bytes(plan));
        File.WriteAllBytes(Path.Combine(folder, "study.bits"), Bits(plan));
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
