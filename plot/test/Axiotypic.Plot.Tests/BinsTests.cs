// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Plot.Tests;

public class BinsTests
{
    [Fact]
    public void MissingIntegerEdgesAreInvalidArguments()
    {
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges<NaInt<int>>([NaInt<int>.Na, 1]));
    }

    [Fact]
    public void MissingFloatingPointEdgesAreInvalidArguments()
    {
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges<NaFloat<double>>([new(0), NaFloat<double>.Na]));
    }
    [Fact]
    public void EveryValueIsInTheIntervalThatExactArithmeticFinds()
    {
        var random = new Philox(20261229);
        double[] doubles = [-1e300, -0.1, 0, 0.1, 0.3, 1, 1e300];
        decimal[] decimals = [-7.5m, -0.1m, 0, 0.1m, 0.3m, 1, 1000];
        long[] integers = [long.MinValue, -1, 0, 1, (1L << 53) + 1, long.MaxValue];
        for (var i = 0; i < 1000; i++)
        {
            var part = random.NextDouble() - 0.25;
            Check(Bins.Edges(doubles), [part, .. doubles, .. doubles.Select(Math.BitIncrement), .. doubles.Select(Math.BitDecrement)]);
            Check(Bins.Edges(decimals), [(decimal)part, .. decimals, .. decimals.Select(value => value + 0.0000000000000001m)]);
            Check(Bins.Edges(integers), [(long)(part * (1L << 55)), .. integers]);

            // The observations need not have the type of the edges.
            Check(Bins.Edges(doubles), [(decimal)part, .. decimals]);
            Check(Bins.Edges(decimals), [part, .. doubles]);
            Check(Bins.Edges(decimals), [random.NextInt32(-10, 1010), 0, 1]);
        }

        static void Check<T>(Bins bins, T[] values)
            where T : notnull
        {
            var reader = NumberReader.Find<T>()!;
            Assert.All(values, value => Assert.Equal(bins.Limits.BinarySearch(reader.ToExact(value)), bins.Find(value, reader)));
        }
    }
}
