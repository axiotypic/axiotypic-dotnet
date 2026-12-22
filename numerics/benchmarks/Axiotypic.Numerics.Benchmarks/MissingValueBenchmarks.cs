// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
[CategoriesColumn]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class MissingValueBenchmarks
{
    private const int Length = 1_024;
    private readonly int[] _integers = new int[Length];
    private readonly NaInt<int>[] _naIntegers = new NaInt<int>[Length];
    private readonly double[] _doubles = new double[Length];
    private readonly NaFloat<double>[] _naDoubles = new NaFloat<double>[Length];
    private readonly char[] _chars = new char[Length];
    private readonly NaValue<char>[] _naChars = new NaValue<char>[Length];

    [Params(false, true)]
    public bool IncludeMissing { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < Length; i++)
        {
            var missing = IncludeMissing && i % 8 == 0;
            var value = i % 5;
            var letter = (char)('a' + value);

            // Each primitive sentinel is outside the search values, so both scans count the same matches.
            _integers[i] = missing ? int.MaxValue : value;
            _naIntegers[i] = missing ? NaInt<int>.Na : value;
            _doubles[i] = missing ? double.NaN : value;
            _naDoubles[i] = missing ? NaFloat<double>.Na : new NaFloat<double>(value);
            _chars[i] = missing ? '\0' : letter;
            _naChars[i] = missing ? NaValue<char>.Na : letter;
        }
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Int32")]
    public int CountInt32() => CountMatches(_integers, 1);

    [Benchmark, BenchmarkCategory("Int32")]
    public int CountNaInt() => CountMatches<NaInt<int>>(_naIntegers, 1);

    [Benchmark(Baseline = true), BenchmarkCategory("Double")]
    public int CountDouble() => CountMatches(_doubles, 1.0);

    [Benchmark, BenchmarkCategory("Double")]
    public int CountNaFloat() => CountMatches<NaFloat<double>>(_naDoubles, 1.0);

    [Benchmark(Baseline = true), BenchmarkCategory("Char")]
    public int CountChar() => CountMatches(_chars, 'b');

    [Benchmark, BenchmarkCategory("Char")]
    public int CountNaValue() => CountMatches<NaValue<char>>(_naChars, 'b');

    private static int CountMatches<T>(T[] values, T target) where T : IEqualityOperators<T, T, bool>
    {
        var count = 0;
        foreach (var value in values)
        {
            if (value == target)
            {
                count++;
            }
        }

        return count;
    }
}
