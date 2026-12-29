// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class CategoryCountsBenchmarks
{
    private Series<string> _listed = null!;
    private Series<string> _alternate = null!;

    [Params(64, 256)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var names = Enumerable.Range(0, Count)
            .Select(i => "category" + i.ToString(CultureInfo.InvariantCulture))
            .ToArray();
        var categories = new CategorySet<string>(new HashSet<string>(names, StringComparer.OrdinalIgnoreCase));
        _listed = Series.Create(names, categories: categories);
        _alternate = Series.Create(names.Select(name => name.ToUpperInvariant()).ToArray(), categories: categories);
    }

    [Benchmark(Baseline = true)]
    public int[] ListedSpellings() => _listed.CategoryCounts();

    [Benchmark]
    public int[] AlternateSpellings() => _alternate.CategoryCounts();
}
