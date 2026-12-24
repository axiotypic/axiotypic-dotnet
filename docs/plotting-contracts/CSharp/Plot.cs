// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Numerics.Tensors;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;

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

        extension(PreparedFigure figure)
        {
            /// <exception cref="PlotException">A label cannot be drawn, or the size leaves no room for the plot.</exception>
            public PlotLayout Layout(SizeD size, TextStyle style) => throw null!;

            /// <summary>On success, <paramref name="diagnostics"/> equals <see cref="PlotLayout.Diagnostics"/>.</summary>
            public bool TryLayout(
                SizeD size,
                TextStyle style,
                [NotNullWhen(true)] out PlotLayout? layout,
                out ImmutableArray<PlotDiagnostic> diagnostics) => throw null!;
        }

        extension(PlotDiagnostic diagnostic)
        {
            /// <summary>The whole text of the label behind an <c>UnsupportedLabel</c>.</summary>
            public string? Label => throw null!;

            /// <summary>The Typography diagnostic for that label. Its range counts from the start of the label.</summary>
            public TextDiagnostic? Text => throw null!;
        }

        extension(PlotDiagnosticCode)
        {
            public static PlotDiagnosticCode UnsupportedLabel => throw null!;

            public static PlotDiagnosticCode NotEnoughSpace => throw null!;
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

    /// <summary>A figure at one logical size. P4 adds the transforms between values and positions.</summary>
    public sealed class PlotLayout
    {
        private PlotLayout() { }

        public Picture Picture => throw null!;

        /// <summary>The labels that show a replacement glyph. Empty unless the style asks for replacement.</summary>
        public ImmutableArray<PlotDiagnostic> Diagnostics => throw null!;
    }
}

namespace Axiotypic.Plot.Svg
{
    public static class PlotSvg
    {
        public static void Write(Panel panel, Stream stream) => throw null!;

        public static void Write(Panel panel, Stream stream, SizeD size, TextStyle style) => throw null!;

        public static void Write(Figure figure, Stream stream) => throw null!;

        public static void Write(Figure figure, Stream stream, SizeD size, TextStyle style) => throw null!;
    }
}
