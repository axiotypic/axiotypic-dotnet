// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Plot
{
    /// <summary>The factories that the real types do not have yet.</summary>
    public static class FactoryStubs
    {
        extension(Column)
        {
            public static Column<T> FromTensor<T>(in ReadOnlyTensorSpan<T> values)
                where T : notnull => throw null!;

            public static Column<T> FromNullable<T>(ReadOnlySpan<T?> values)
                where T : struct => throw null!;
        }

        extension(Mark)
        {
            public static Layer Histogram(ReadOnlySpan<double> values, Bins bins, HistogramScale scale) => throw null!;
        }

        extension(Plot)
        {
            public static Panel Counts<T>(IReadOnlySeries<T> values)
                where T : IEquatable<T> => throw null!;
        }

        extension(Figure)
        {
            public static Figure FacetColumns<T>(Panel panel, Column<T> by, SharedScale shared)
                where T : notnull => throw null!;
        }
    }

    /// <summary>The methods that the real types do not have yet.</summary>
    public static class MethodStubs
    {
        extension(Layer layer)
        {
            public Layer GroupBy<T>(Column<T> column)
                where T : notnull => throw null!;

            public Layer ColorBy<T>(Column<T> column)
                where T : notnull => throw null!;
        }
    }

    public sealed class Source
    {
        private Source() { }

        public static Source FromFrame(IReadOnlyDataFrame frame) => throw null!;

        public Column<T> Column<T>(string name)
            where T : IEquatable<T> => throw null!;
    }

    public sealed class Bins
    {
        private Bins() { }

        public static Bins Edges(ReadOnlySpan<double> edges) => throw null!;
    }

    public enum HistogramScale
    {
        Count,
        Density,
    }

    public enum SharedScale
    {
        None,
        X,
        Y,
        Both,
    }
}
