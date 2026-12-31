// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

public sealed class PhiloxStreamsTests
{
    [Fact]
    public void LearningSplitReplaysThePublishedFieldLayout()
    {
        Assert.Equal("philox4x64-10-v1", PhiloxStreams.Scheme);
        const ulong seed = 0xFF12_3456_789A_BCDE;
        var expected = new Philox(((UInt128)0x0000_0100_ABCD_1234 << 64) | seed, 19);
        var actual = PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit, run: 0xABCD_1234, job: 19);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
        }
    }

    [Fact]
    public void LearningShapPermutationUsesOperation259AndThePairAsChild()
    {
        const ulong seed = 0xFF12_3456_789A_BCDE;
        var expected = new Philox(((UInt128)259 << 96) | seed, 17);
        var actual = PhiloxStreams.Create(seed, RandomStreamOperation.LearningShapPermutation, job: 17);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
        }
    }

    [Fact]
    public void LearningCandidatesUseOperation260AndTheTrialAsChild()
    {
        const ulong Seed = 42;
        for (var run = 0; run < 2; run++)
        {
            var expected = new Philox(((UInt128)260 << 96) | ((UInt128)run << 64) | Seed, 7);
            var actual = PhiloxStreams.Create(Seed, RandomStreamOperation.LearningCandidate, run, job: 7);
            for (var i = 0; i < 8; i++)
            {
                Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
            }
        }
    }

    [Fact]
    public void ForecastPathsUseOperation515AndThePathAsChild()
    {
        const ulong Seed = 42;
        for (var run = 0; run < 2; run++)
        {
            var expected = new Philox(((UInt128)515 << 96) | ((UInt128)run << 64) | Seed, 7);
            var actual = PhiloxStreams.Create(Seed, RandomStreamOperation.NumericsForecast, run, job: 7);
            for (var i = 0; i < 8; i++)
            {
                Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
            }
        }
    }

    [Fact]
    public void SimulatedStudiesUseOperation516WithTheSizeAsRunAndTheStudyAsChild()
    {
        const ulong Seed = 42;
        foreach (var size in new[] { 1, 64 })
        {
            var expected = new Philox(((UInt128)516 << 96) | ((UInt128)size << 64) | Seed, 7);
            var actual = PhiloxStreams.Create(Seed, RandomStreamOperation.NumericsStudySimulation, size, job: 7);
            for (var i = 0; i < 8; i++)
            {
                Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
            }
        }
    }

    [Fact]
    public void SimulatedPeopleUseOperation517AndThePersonAsChild()
    {
        const ulong Seed = 42;
        for (var run = 0; run < 2; run++)
        {
            var expected = new Philox(((UInt128)517 << 96) | ((UInt128)run << 64) | Seed, 7);
            var actual = PhiloxStreams.Create(Seed, RandomStreamOperation.NumericsItemResponses, run, job: 7);
            for (var i = 0; i < 8; i++)
            {
                Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
            }
        }
    }

    [Fact]
    public void LearningOutcomePermutationUsesOperation261AndThePermutationAsChild()
    {
        const ulong Seed = 42;
        var expected = new Philox(((UInt128)261 << 96) | Seed, 98);
        var actual = PhiloxStreams.Create(Seed, RandomStreamOperation.LearningOutcomePermutation, job: 98);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
        }
    }

    [Fact]
    public void LearningClusterStartUsesOperation262AndTheStartAsChild()
    {
        const ulong Seed = 42;
        var expected = new Philox(((UInt128)262 << 96) | Seed, 9);
        var actual = PhiloxStreams.Create(Seed, RandomStreamOperation.LearningClusterStart, job: 9);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(expected.NextUInt64(), actual.NextUInt64());
        }
    }

    [Fact]
    public void RejectsUnknownOperationsAndOutOfRangeIndices()
    {
        const RandomStreamOperation Split = RandomStreamOperation.LearningSplit;
        const long Overflow = 1L + uint.MaxValue;
        Assert.Throws<ArgumentOutOfRangeException>(() => PhiloxStreams.Create(42, RandomStreamOperation.None));
        var unknown = Assert.Throws<ArgumentOutOfRangeException>(
            () => PhiloxStreams.Create(42, (RandomStreamOperation)255));
        Assert.Equal((RandomStreamOperation)255, unknown.ActualValue);
        Assert.Throws<ArgumentOutOfRangeException>(() => PhiloxStreams.Create(42, Split, run: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PhiloxStreams.Create(42, Split, run: Overflow));
        Assert.Throws<ArgumentOutOfRangeException>("job", () => PhiloxStreams.Create(42, Split, job: -1));
        Assert.Throws<ArgumentOutOfRangeException>("job", () => PhiloxStreams.Create(42, Split, job: Overflow));
        Assert.Throws<ArgumentOutOfRangeException>("first", () => new PhiloxStreamRange(42, Split, 1, first: -1));
        Assert.Throws<ArgumentOutOfRangeException>("first", () => new PhiloxStreamRange(42, Split, 1, first: Overflow));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => new PhiloxStreamRange(42, Split, 0));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => new PhiloxStreamRange(42, Split, Overflow, first: 1));
    }

    [Fact]
    public void IntersectionsIncludeTheLastChildOnlyForTheSameSeedOperationAndRun()
    {
        const RandomStreamOperation Split = RandomStreamOperation.LearningSplit;
        const long Last = uint.MaxValue;
        var all = new PhiloxStreamRange(42, Split, Last + 1, run: Last);
        var last = new PhiloxStreamRange(42, Split, 1, run: Last, first: Last);
        var prefix = new PhiloxStreamRange(42, Split, Last, run: Last);
        var suffix = new PhiloxStreamRange(42, Split, 2, run: Last, first: Last - 1);

        Assert.Equal(last, all.Intersect(last));
        Assert.Equal(last, last.Intersect(all));
        Assert.Null(prefix.Intersect(last));
        Assert.Equal(new PhiloxStreamRange(42, Split, 1, run: Last, first: Last - 1), prefix.Intersect(suffix));
        Assert.Null(all.Intersect(new PhiloxStreamRange(43, Split, 1, run: Last)));
        Assert.Null(all.Intersect(new PhiloxStreamRange(42, RandomStreamOperation.BayesianFit, 1, run: Last)));
        Assert.Null(all.Intersect(new PhiloxStreamRange(42, Split, 1)));
    }
}
