// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using static Axiotypic.Modeling.StudyExample;

namespace Axiotypic.Modeling;

/// <summary>The C# half of a check that a plan saved in one language asks the same question in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. Both build the same two
/// plans in code, so a file must also have the bytes that the reader would write. Run alone, each test does both halves.
/// </remarks>
public sealed class PlanExchangeTests
{
    [Fact]
    public void Save() => ExchangeFolder.Use((folder, _) =>
    {
        SaveAll(folder);
        Assert.Equal(2, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => ExchangeFolder.Use((folder, isShared) =>
    {
        if (!isShared)
        {
            SaveAll(folder);
        }

        foreach (var (name, plan) in Plans())
        {
            var bytes = File.ReadAllBytes(Path.Combine(folder, name));
            Assert.Equal(Bytes(plan), bytes);
            Assert.Equal(bytes, Bytes(AnalysisPlan.Load(new MemoryStream(bytes))));
        }

        using var file = File.OpenRead(Path.Combine(folder, "study.plan.json"));
        var loaded = AnalysisPlan.Load(file);
        foreach (var bound in new[] { loaded.Bind(Study(Original), OriginalRequest), loaded.Bind(Study(Replication), ReplicationRequest) })
        {
            var quantity = bound.Resolve(Effect);
            Assert.Equal([0, 0, 1, 0, 2, 0], quantity.Contrast.RowSpan(0));
            Assert.Equal(5, quantity.UnitPriorVariance);
        }
    });

    private static void SaveAll(string folder)
    {
        // The two languages can run on machines with different settings.
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            foreach (var (name, plan) in Plans())
            {
                using var file = File.Create(Path.Combine(folder, name));
                plan.Save(file);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static (string Name, AnalysisPlan Plan)[] Plans() => [("study.plan.json", Plan()), ("types.plan.json", Types())];

    // The types, transforms and characters that the first plan does not have.
    private static AnalysisPlan Types()
    {
        var dose = Modeling.Formula.Continuous<decimal>("dose", Center.Mean, Scale.SampleStandardDeviation);
        var weight = Modeling.Formula.Continuous<float>("weight", Center.At(-0.1), Scale.By(1e-7));
        var site = Modeling.Formula.Categorical("site", Coding.Sum(), [3L, -1, long.MaxValue]);
        var blind = Modeling.Formula.Categorical("blind", Coding.Treatment(true), [false, true]);
        var start = Profile.Empty.With("site", long.MaxValue).With("blind", false).With("weight", 0.1f);
        return AnalysisPlan.Create("types β", Modeling.Formula.Binomial<short, byte>("successes", "trials")
                .On(Modeling.Formula.Interaction(site, dose) + dose + site + blind + weight))
            .WithUnit("dose", "µg/kg").WithSample(SampleRule.RequireComplete("row"))
            .WithEstimand(Estimand.LogOddsRatio("a \"quoted\" name", start.With("dose", 1.10m), start.With("dose", 0.1m)).AllowExtrapolation());
    }

    private static byte[] Bytes(AnalysisPlan plan)
    {
        using var stream = new MemoryStream();
        plan.Save(stream);
        return stream.ToArray();
    }
}
