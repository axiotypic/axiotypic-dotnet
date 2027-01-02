// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

// Two chains of three draws. Each value of the vector v is 100 * chain + 10 * draw + element, so a value in the wrong place
// shows where it came from. The scalar s adds 1000 and has no element.
public sealed class DrawExportTests
{
    private const double Gap = double.NaN;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FlatArraysHoldOneChainAfterAnother()
    {
        var draws = Draws();
        var (v, s) = (draws["v"], draws["s"]);
        Assert.Equal([0, 10, 20, 100, 110, 120], v.ToArray(element: 0));
        Assert.Equal([1, 11, 21, 101, 111, 121], v.ToArray(element: 1));
        Assert.Equal([1, 11, 21, 101, 111, 121], draws.GetQuantity("v", 1).ToArray());
        Assert.Equal([1000, 1010, 1020, 1100, 1110, 1120], s.ToArray());
        Assert.Equal(121, v.ToArray(element: 1)[1 * v.DrawsPerChain + 2]);

        Assert.Equal([[1, 11, 21], [101, 111, 121]], v.ToChainArrays(element: 1));
        Assert.Equal([[1, 11, 21], [101, 111, 121]], draws.GetQuantity("v", 1).ToChainArrays());
        Assert.Equal([[1000, 1010, 1020], [1100, 1110, 1120]], s.ToChainArrays());
    }

    [Fact]
    public void AViewOfAChainHasDrawsThenElements()
    {
        var draws = Draws();
        var v = draws["v"].ChainValues(1);
        Assert.Equal([3, 2], v.Lengths.ToArray());
        Assert.Equal([100, 101, 110, 111, 120, 121], Flat(v));

        // A scalar keeps its element axis, but one quantity has only draws.
        var s = draws["s"].ChainValues(1);
        Assert.Equal([3, 1], s.Lengths.ToArray());
        Assert.Equal([1100, 1110, 1120], Flat(s));
        var one = draws.GetQuantity("v", 1).ChainValues(1);
        Assert.Equal([3], one.Lengths.ToArray());
        Assert.Equal([101, 111, 121], Flat(one));
    }

    [Fact]
    public void ACallersBufferHasChainsThenDrawsThenElements()
    {
        var draws = Draws();
        var (v, s) = (draws["v"], draws["s"]);
        var dense = new double[v.TotalDraws * v.ElementCount];
        v.CopyDrawsTo(new TensorSpan<double>(dense, [2, 3, 2]));
        Assert.Equal([0, 1, 10, 11, 20, 21, 100, 101, 110, 111, 120, 121], dense);
        Assert.Equal(120, dense[(1 * v.DrawsPerChain + 2) * v.ElementCount + 0]);

        // The chains alternate, and each pair of elements has a gap after it.
        var strided = Gaps(18);
        v.CopyDrawsTo(new TensorSpan<double>(strided, [2, 3, 2], [3, 6, 1]));
        Assert.Equal([0, 1, Gap, 100, 101, Gap, 10, 11, Gap, 110, 111, Gap, 20, 21, Gap, 120, 121, Gap], strided);

        // The draws change slowest, so this is also how R stores a matrix with a row for each chain.
        var columns = new double[6];
        v.CopyDrawsTo(1, new TensorSpan<double>(columns, [2, 3], [1, 2]));
        Assert.Equal([1, 101, 11, 111, 21, 121], columns);

        var scalar = Gaps(12);
        s.CopyDrawsTo(new TensorSpan<double>(scalar, [2, 3, 1], [6, 2, 0]));
        Assert.Equal([1000, Gap, 1010, Gap, 1020, Gap, 1100, Gap, 1110, Gap, 1120, Gap], scalar);
        var quantity = Gaps(12);
        draws.GetQuantity("s").CopyDrawsTo(new TensorSpan<double>(quantity, [2, 3], [6, 2]));
        Assert.Equal(scalar, quantity);
    }

    // The ratios 1 to 6 add up to 21.
    [Fact]
    public void WeightsHaveTheSameOrderAsTheDraws()
    {
        var updated = Weighted();
        double[] expected = [1 / 21d, 2 / 21d, 3 / 21d, 4 / 21d, 5 / 21d, 6 / 21d];
        Assert.Equal(expected, updated.ToWeightArray(), Close);
        Assert.Equal(updated.ToWeightArray(), updated.Weights());

        var strided = Gaps(10);
        updated.CopyWeightsTo(new TensorSpan<double>(strided, [2, 3], [1, 4]));
        double[] chainsAlternate =
            [1 / 21d, 4 / 21d, Gap, Gap, 2 / 21d, 5 / 21d, Gap, Gap, 3 / 21d, 6 / 21d];
        Assert.Equal(chainsAlternate, strided, Close);

        var raw = updated.RawLogWeights();
        Assert.Equal([2, 3], raw.Lengths.ToArray());
        Assert.Equal([0, Math.Log(2), Math.Log(3), Math.Log(4), Math.Log(5), Math.Log(6)], Flat(raw));

        // (1 * 1 + 2 * 11 + 3 * 21 + 4 * 101 + 5 * 111 + 6 * 121) / 21
        Assert.Equal(1771 / 21d, updated["v"].Mean(1), 1e-12);
        Assert.Equal(1771 / 21d, updated["v"].ToArray(1).Zip(updated.ToWeightArray(), (value, weight) => value * weight).Sum(), 1e-12);
        Assert.Equal(Enumerable.Repeat(1 / 6d, 6), Draws().ToWeightArray());
    }

    [Fact]
    public void ChangingACopyLeavesTheDrawsAndTheWeightsAlone()
    {
        foreach (var draws in new ParameterDraws[] { Draws(), Weighted() })
        {
            var (v, quantity) = (draws["v"], draws.GetQuantity("v", 1));
            var mean = v.Mean(1);
            var weights = draws.ToWeightArray();
            var saved = weights.ToArray();
            foreach (var copy in new[] { v.ToArray(1), quantity.ToArray(), draws["s"].ToArray(), weights, draws.Weights() })
            {
                Array.Fill(copy, -1);
            }

            foreach (var chain in v.ToChainArrays(1).Concat(quantity.ToChainArrays()).Concat(draws["s"].ToChainArrays()))
            {
                Array.Fill(chain, -1);
            }

            Assert.Equal([1, 11, 21, 101, 111, 121], v.ToArray(1));
            Assert.Equal([101, 111, 121], Flat(quantity.ChainValues(1)));
            Assert.Equal([1000, 1010, 1020, 1100, 1110, 1120], draws["s"].ToArray());
            Assert.Equal(saved, draws.ToWeightArray());
            Assert.Equal(mean, v.Mean(1));
        }
    }

    [Fact]
    public void RawLogWeightsAreBorrowed()
    {
        var updated = Weighted();
        Assert.True(Unsafe.AreSame(in updated.RawLogWeights()[1, 2], in updated.RawLogWeights()[1, 2]));
        var copy = Flat(updated.RawLogWeights());
        copy[5] = 0;
        Assert.Equal(Math.Log(6), updated.RawLogWeights()[1, 2]);
    }

    // No array is this long, so the variable has no elements.
    [Fact]
    public void TheTotalCanExceedAnInt32()
    {
        var variable = new VariableDraws(3, int.MaxValue, "v", 0, null, null, derived: false);
        Assert.Equal(6_442_450_941, variable.TotalDraws);
        var draws = new PriorDraws(1, [variable], []);
        Assert.Equal((int.MaxValue, 6_442_450_941), (draws.DrawsPerChain, draws.TotalDraws));
        Assert.Throws<OverflowException>(() => draws.ToWeightArray());
    }

    private static PriorDraws Draws()
    {
        var v = new VariableDraws(2, 3, "v", 2, null, null, derived: false);
        var s = new VariableDraws(2, 3, "s", 1, null, null, derived: false);
        for (var chain = 0; chain < 2; chain++)
        {
            for (var draw = 0; draw < 3; draw++)
            {
                var value = 100 * chain + 10 * draw;
                v.Store(chain, draw, [value, value + 1], ParameterTransform.Identity);
                s.Store(chain, draw, [1000 + value], ParameterTransform.Identity);
            }
        }

        return new PriorDraws(1, [v, s], []);
    }

    private static UpdatedPosterior Weighted() =>
        Draws().Reweight(draw => Math.Log(3 * draw.Chain + draw.Draw + 1), smooth: false, Token);

    // A gap is NaN on both sides.
    private static bool Close(double expected, double actual) =>
        expected.Equals(actual) || Math.Abs(expected - actual) < 1e-15;

    private static double[] Gaps(int length)
    {
        var values = new double[length];
        Array.Fill(values, Gap);
        return values;
    }

    private static double[] Flat(ReadOnlyTensorSpan<double> values)
    {
        var copy = new double[values.FlattenedLength];
        values.FlattenTo(copy);
        return copy;
    }
}
