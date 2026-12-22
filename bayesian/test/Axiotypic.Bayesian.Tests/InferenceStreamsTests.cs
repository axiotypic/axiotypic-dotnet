// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed class InferenceStreamsTests
{
    [Fact]
    public void VersionOneReplaysTheFirstTwoWordsOfEachReferenceStream()
    {
        Assert.Equal("philox4x64-10-v1", InferenceStreams.Scheme);
        // Direct Philox calls with hexadecimal seeds [operation:8][update:8][seed:16].
        Check(1, InferenceOperation.Fit, 0, 0, 0x999DDB7861837F8FUL, 0xD1345566EEED900CUL);
        Check(1, InferenceOperation.Update, 1, 0, 0xE35445E502632DACUL, 0x79DA93FC7EB091EFUL);
        Check(1, InferenceOperation.Update, 2, 0, 0x8804BC93EC05CD00UL, 0x48EDCE6B0BF0B015UL);
        Check(ulong.MaxValue, InferenceOperation.Move, uint.MaxValue, uint.MaxValue,
            0x1FC37D9E64A134FEUL, 0x4CB5BC1A5BB16BF9UL);

        static void Check(ulong seed, InferenceOperation op, long update, long chain, ulong first, ulong second)
        {
            var source = InferenceStreams.Create(seed, op, update, chain);
            Assert.Equal(first, source.NextUInt64());
            Assert.Equal(second, source.NextUInt64());
        }
    }

    [Fact]
    public void ChainOrderAndParallelSchedulingDoNotAffectReplay()
    {
        var operations = Enum.GetValues<InferenceOperation>();
        var work = operations.SelectMany(op => Enumerable.Range(0, 4).Select(chain => (op, chain))).ToArray();
        var expected = work.Select(item => Draw(item.op, item.chain)).ToArray();
        Assert.Equal(work.Length, expected.Distinct().Count());
        var actual = new (ulong, ulong)[work.Length];
        Parallel.ForEach(Enumerable.Range(0, work.Length).Reverse(), i =>
        {
            actual[i] = Draw(work[i].op, work[i].chain);
        });
        Assert.Equal(expected, actual);

        static (ulong, ulong) Draw(InferenceOperation operation, int chain)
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
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, InferenceOperation.Fit, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, InferenceOperation.Fit, 0, Overflow));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, InferenceOperation.Update, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => InferenceStreams.Create(1, InferenceOperation.Update, Overflow, 0));
    }
}
