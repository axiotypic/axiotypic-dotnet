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

        extension(Figure figure)
        {
            /// <exception cref="PlotException">The figure has a fault. The exception lists every one that was found.</exception>
            public PreparedFigure Prepare() => throw null!;

            public bool TryPrepare(
                [NotNullWhen(true)] out PreparedFigure? prepared,
                out ImmutableArray<PlotDiagnostic> diagnostics) => throw null!;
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

    public sealed class PreparedFigure
    {
        private PreparedFigure() { }

        public PreparedTable Table(string key) => throw null!;

        /// <exception cref="PlotException">A label cannot be drawn, or the size leaves no room for the plot.</exception>
        public PlotLayout Layout(SizeD size, TextStyle style) => throw null!;

        /// <summary>On success, <paramref name="diagnostics"/> equals <see cref="PlotLayout.Diagnostics"/>.</summary>
        public bool TryLayout(
            SizeD size,
            TextStyle style,
            [NotNullWhen(true)] out PlotLayout? layout,
            out ImmutableArray<PlotDiagnostic> diagnostics) => throw null!;
    }

    public sealed class PreparedTable
    {
        private PreparedTable() { }
    }

    /// <summary>A figure at one logical size. P4 adds the transforms between values and positions.</summary>
    public sealed class PlotLayout
    {
        private PlotLayout() { }

        public Picture Picture => throw null!;

        /// <summary>The labels that show a replacement glyph. Empty unless the style asks for replacement.</summary>
        public ImmutableArray<PlotDiagnostic> Diagnostics => throw null!;
    }

    public enum PlotDiagnosticCode
    {
        InvalidData,
        AxisTypeMismatch,
        UnsupportedLabel,
        NotEnoughSpace,
    }

    /// <summary>One problem with a figure. Each location is absent where it does not apply.</summary>
    public sealed class PlotDiagnostic
    {
        private PlotDiagnostic() { }

        public PlotDiagnosticCode Code => throw null!;

        public string Message => throw null!;

        public string? Panel => throw null!;

        public string? Layer => throw null!;

        public string? Channel => throw null!;

        public int? Row => throw null!;

        /// <summary>The whole text of the label behind an <see cref="PlotDiagnosticCode.UnsupportedLabel"/>.</summary>
        public string? Label => throw null!;

        /// <summary>The Typography diagnostic for that label. Its range counts from the start of <see cref="Label"/>.</summary>
        public TextDiagnostic? Text => throw null!;
    }

    public sealed class PlotException : Exception
    {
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
