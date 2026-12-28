// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

public sealed class InferenceStreamsTests
{
    [Fact]
    public void VersionOneReplaysTheFirstTwoWordsOfEachReferenceStream()
    {
        Assert.Equal("philox4x64-10-v1", InferenceStreams.Scheme);
        // Direct Philox calls with hexadecimal seeds [operation:8][update:8][seed:16].
        Check(1, RandomStreamOperation.BayesianFit, 0, 0, 0x999DDB7861837F8FUL, 0xD1345566EEED900CUL);
        Check(1, RandomStreamOperation.BayesianUpdate, 1, 0, 0xE35445E502632DACUL, 0x79DA93FC7EB091EFUL);
        Check(1, RandomStreamOperation.BayesianUpdate, 2, 0, 0x8804BC93EC05CD00UL, 0x48EDCE6B0BF0B015UL);
        Check(ulong.MaxValue, RandomStreamOperation.BayesianMove, uint.MaxValue, uint.MaxValue,
            0x1FC37D9E64A134FEUL, 0x4CB5BC1A5BB16BF9UL);

        static void Check(ulong seed, RandomStreamOperation op, long update, long chain, ulong first, ulong second)
        {
            var source = InferenceStreams.Create(seed, op, update, chain);
            Assert.Equal(first, source.NextUInt64());
            Assert.Equal(second, source.NextUInt64());
        }
    }

    [Fact]
    public void ChainOrderAndParallelSchedulingDoNotAffectReplay()
    {
        RandomStreamOperation[] operations =
        [
            InferenceOperation.Fit, InferenceOperation.Update, InferenceOperation.Move, InferenceOperation.Prior,
            InferenceOperation.Predict, InferenceOperation.Resample, InferenceOperation.UpdatePredict,
            InferenceOperation.NewGroup, InferenceOperation.NewGroupObservation, InferenceOperation.GaussianProcess,
        ];
        Assert.Equal(Enumerable.Range(1, 10), operations.Select(op => (int)op));
        var work = operations.SelectMany(op => Enumerable.Range(0, 4).Select(chain => (op, chain))).ToArray();
        var expected = work.Select(item => Draw(item.op, item.chain)).ToArray();
        Assert.Equal(work.Length, expected.Distinct().Count());
        var actual = new (ulong, ulong)[work.Length];
        Parallel.ForEach(Enumerable.Range(0, work.Length).Reverse(), i =>
        {
            actual[i] = Draw(work[i].op, work[i].chain);
        });
        Assert.Equal(expected, actual);

        static (ulong, ulong) Draw(RandomStreamOperation operation, int chain)
        {
            var rng = InferenceStreams.Create(456, operation, 1, chain);
            return (rng.NextUInt64(), rng.NextUInt64());
        }
    }

    [Fact]
    public void UnknownOperationsAndOverflowCannotAliasAnotherStream()
    {
        const long Overflow = 1L << 32;
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InferenceStreams.Create(1, RandomStreamOperation.LearningSplit, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, RandomStreamOperation.BayesianFit, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, RandomStreamOperation.BayesianFit, 0, Overflow));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, RandomStreamOperation.BayesianUpdate, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, RandomStreamOperation.BayesianUpdate, Overflow, 0));
    }
}
