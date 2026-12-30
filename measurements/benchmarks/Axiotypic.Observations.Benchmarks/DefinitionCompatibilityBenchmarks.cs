// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Observations.Benchmarks;

/// <summary>Compares nominal codebooks with different display orders and numbers of conflicts.</summary>
[MemoryDiagnoser]
public class DefinitionCompatibilityBenchmarks
{
    private VariableDefinition<int> original = null!;
    private VariableDefinition<int> copy = null!;
    private VariableDefinition<int> reversed = null!;
    private VariableDefinition<int> changed = null!;
    private VariableDefinition<int> renamed = null!;
    private VariableDefinition<int> replaced = null!;

    [Params(8, 4096)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var id = new DefinitionId("item", 1);
        var categories = Enumerable.Range(0, Count).Select(i => new Category<int>($"c-{i}", i, "Answer")).ToArray();
        VariableDefinition<int> Snapshot() => Variable.Categorical(id, MeasurementScale.Nominal, categories);

        original = Snapshot();
        copy = Snapshot();
        Array.Reverse(categories);
        reversed = Snapshot();
        categories[^1] = new("c-0", Count, "Changed");
        changed = Snapshot();
        categories[0] = new("other", Count - 1, "Renamed");
        renamed = Snapshot();
        for (int i = 0; i < Count; i++) categories[i] = new($"c-{Count - 1 - i}", Count + i, "Changed");
        replaced = Snapshot();

        if (!SameOrder().HasSameRepresentation || !Reordered().HasSameRepresentation ||
            ChangedFirst().Differences.Single().Path != "domain.categories[0].code" ||
            ChangedLast().Differences.Single().Path != $"domain.categories[{Count - 1}].code" ||
            TwoConflicts().Differences.Count != 2 || AllCodesChanged().Differences.Count != Count)
        {
            throw new InvalidOperationException("Unexpected category differences.");
        }
    }

    [Benchmark]
    public CompatibilityReport SameOrder() => DefinitionCompatibility.Compare(original, copy);

    [Benchmark]
    public CompatibilityReport Reordered() => DefinitionCompatibility.Compare(original, reversed);

    [Benchmark]
    public CompatibilityReport ChangedFirst() => DefinitionCompatibility.Compare(original, changed);

    [Benchmark]
    public CompatibilityReport ChangedLast() => DefinitionCompatibility.Compare(changed, original);

    [Benchmark]
    public CompatibilityReport TwoConflicts() => DefinitionCompatibility.Compare(original, renamed);

    [Benchmark]
    public CompatibilityReport AllCodesChanged() => DefinitionCompatibility.Compare(original, replaced);
}
