// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Numerics;

/// <summary>NumPy bit generators and Generator methods, plus SciPy inverse transforms of NumPy uniforms.</summary>
public sealed class RandomReferenceTests
{
    private static readonly JsonElement s_vectors = ReferenceFile.Load("random_sequences.json");

    public static TheoryData<string> RawStreams => ReferenceFile.Names(s_vectors.GetProperty("raw"));
    public static TheoryData<string> Jumps => ReferenceFile.Names(s_vectors.GetProperty("jumps"));
    public static TheoryData<string> Engines => ReferenceFile.Names(s_vectors.GetProperty("mixed"));

    [Theory]
    [MemberData(nameof(RawStreams))]
    public void RawWords_MatchNumPyAcrossTenThousandAndFiveDraws(string name)
    {
        var test = ReferenceFile.Find(s_vectors.GetProperty("raw"), name);
        var index = test.GetProperty("stream");
        var source = Create(test.GetProperty("engine").GetString()!, Read128(test, "seed"),
            index.ValueKind == JsonValueKind.Null ? null : index.GetUInt32());

        // Keep readable vectors at both ends, and check every intervening word
        // without adding several megabytes of decimal numbers to the fixtures.
        var words = new ulong[10_005];
        source.Fill(words.AsSpan(0, 17));
        source.Fill(words.AsSpan(17));
        Assert.Equal(test.GetProperty("first").EnumerateArray().Select(x => x.GetUInt64()), words[..17]);
        Assert.Equal(test.GetProperty("after10000").EnumerateArray().Select(x => x.GetUInt64()), words[10_000..]);

        var bytes = new byte[words.Length * sizeof(ulong)];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(i * sizeof(ulong)), words[i]);
        }

        Assert.Equal(test.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Theory]
    [MemberData(nameof(Jumps))]
    public void Advance_MatchesNumPyIncludingBufferedWordsAndCounterCarries(string name)
    {
        var test = ReferenceFile.Find(s_vectors.GetProperty("jumps"), name);
        var source = Create(test.GetProperty("engine").GetString()!, 42);
        if (test.GetProperty("partial").GetBoolean())
        {
            _ = source.NextUInt32();
            _ = source.NextUInt64();
        }

        var delta = Read128(test, "low");
        if (source is Pcg64Dxsm pcg)
        {
            pcg.Advance(delta);
        }
        else
        {
            ((Philox)source).AdvanceBlocks(delta, Read128(test, "high"));
        }

        Assert.Equal(test.GetProperty("next32").GetUInt32(), source.NextUInt32());
        foreach (var expected in test.GetProperty("words").EnumerateArray())
        {
            Assert.Equal(expected.GetUInt64(), source.NextUInt64());
        }
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void MixedCalls_MatchNumPyExactlyIncludingTheNextWordAfterRejection(string name)
    {
        var test = ReferenceFile.Find(s_vectors.GetProperty("mixed"), name);
        var rng = Create(name, 12345);
        IEnumerable<JsonElement> Field(string key) => test.GetProperty(key).EnumerateArray();

        var unsigned = new uint[11];
        rng.Fill(unsigned);
        Assert.Equal(Field("unsigned").Select(x => x.GetUInt32()), unsigned);

        var doubles = new double[19];
        rng.Fill(doubles);
        Assert.Equal(ReferenceFile.Doubles(test.GetProperty("doubles")), doubles);
        var singles = new float[16];
        rng.Fill(singles);
        Assert.Equal(Field("singles").Select(x => x.GetSingle()), singles);

        Check("raw", rng.NextUInt64);
        Check("small", () => rng.NextInt32(-11, 23));
        Assert.Equal(test.GetProperty("unit").GetInt32(), rng.NextInt32(5, 6));
        Check("reject32", () => rng.NextInt32(int.MinValue, 1));
        Check("int32", () => rng.NextInt32(int.MinValue, int.MaxValue));
        Check("small64", () => rng.NextInt64(-(1L << 62), -(1L << 62) + 12345));
        Check("exact32", () => rng.NextInt64(1L << 32));
        Check("reject64", () => rng.NextUInt64((1UL << 63) + 1));
        Check("int64", () => rng.NextInt64(long.MinValue, long.MaxValue));

        var items = Enumerable.Range(0, 39).ToArray();
        rng.Shuffle(items.AsSpan());
        Assert.Equal(Field("shuffle").Select(x => x.GetInt32()), items);
        Check("trailing", rng.NextUInt32);

        void Check<T>(string field, Func<T> draw) where T : struct, System.Numerics.INumberBase<T>
        {
            foreach (var entry in Field(field))
            {
                var expected = T.Parse(entry.GetRawText(), CultureInfo.InvariantCulture);
                var actual = draw();
                Assert.True(expected == actual, $"{field} expected {expected}, got {actual}.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void Samples_MatchSciPyQuantilesOfTheSameUniformStream(string name)
    {
        var test = ReferenceFile.Find(s_vectors.GetProperty("samples"), name);
        var rng = Create(name, 9876);
        Check("normal", new NormalDistribution(100, 15));
        Check("student", new StudentTDistribution(7.5));
        Check("chiSquared", new ChiSquaredDistribution(3.5));
        Check("f", new FDistribution(5, 11));

        void Check(string key, ContinuousDistribution distribution)
        {
            var expected = ReferenceFile.Doubles(test.GetProperty(key));
            var actual = distribution.Sample(expected.Length, rng);
            for (var i = 0; i < expected.Length; i++)
            {
                // SciPy's inverse functions and Numerics use different approximations.
                var tolerance = (key == "student" ? 5e-11 : 5e-13) * Math.Max(1, Math.Abs(expected[i]));
                Assert.Equal(expected[i], actual[i], tolerance);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public void BootstrapMeans_MatchNumPyDrawsWithReplacement(string name)
    {
        var test = ReferenceFile.Find(s_vectors.GetProperty("bootstrap"), name);
        var sample = ReferenceFile.Doubles(test.GetProperty("sample"));
        var expected = ReferenceFile.Doubles(test.GetProperty("means"));
        var rng = Create(name, 123);

        Assert.Equal(expected, Bootstrap.Mean(sample, expected.Length, rng));
        Assert.Equal(test.GetProperty("trailing").GetUInt32(), rng.NextUInt32());
        Assert.Equal(expected, Bootstrap.Mean(Series.Create(sample), expected.Length, Create(name, 123)));
    }

    private static UInt128 Read128(JsonElement test, string name) =>
        UInt128.Parse(test.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);

    private static IRandomSource Create(string engine, UInt128 seed, uint? stream = null) => engine switch
    {
        "PCG64DXSM" => new Pcg64Dxsm(seed, stream),
        "Philox" => new Philox(seed, stream),
        _ => throw new ArgumentOutOfRangeException(nameof(engine)),
    };
}
