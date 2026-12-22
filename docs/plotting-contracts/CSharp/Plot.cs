// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;

namespace Axiotypic.Plot
{
    public sealed class Column<T>
        where T : notnull
    {
        private Column() { }
    }

    public static class Column
    {
        public static Column<T> Copy<T>(ReadOnlySpan<T> values)
            where T : notnull => throw null!;

        /// <summary>Keeps the caller's storage. Every other factory copies.</summary>
        public static Column<T> Share<T>(ImmutableArray<T> values)
            where T : notnull => throw null!;

        public static Column<T> FromTensor<T>(in ReadOnlyTensorSpan<T> values)
            where T : notnull => throw null!;

        public static Column<T> FromSeries<T>(IReadOnlySeries<T> values)
            where T : IEquatable<T> => throw null!;

        public static Column<T> FromNullable<T>(ReadOnlySpan<T?> values)
            where T : struct => throw null!;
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

    public sealed class Layer
    {
        private Layer() { }

        public Layer WithTitle(string title) => throw null!;

        public Layer WithKey(string key) => throw null!;

        public Layer GroupBy<T>(Column<T> column)
            where T : notnull => throw null!;

        public Layer ColorBy<T>(Column<T> column)
            where T : notnull => throw null!;
    }

    public static class Mark
    {
        public static Layer Points<TX, TY>(Column<TX> x, Column<TY> y)
            where TX : notnull
            where TY : notnull => throw null!;

        public static Layer Line<TX, TY>(Column<TX> x, Column<TY> y)
            where TX : notnull
            where TY : notnull => throw null!;

        public static Layer FittedLine<T>(LinearRegressionResult fit, Range<T> domain)
            where T : INumber<T>, IMinMaxValue<T> => throw null!;

        public static Layer Histogram(ReadOnlySpan<double> values, Bins bins, HistogramScale scale) => throw null!;
    }

    public static class Plot
    {
        public static Panel Points<TX, TY>(TX[] x, TY[] y)
            where TX : notnull
            where TY : notnull => throw null!;

        public static Panel Points<TX, TY>(Column<TX> x, Column<TY> y)
            where TX : notnull
            where TY : notnull => throw null!;

        public static Panel Points<T>(DataPoint<T>[] points)
            where T : struct, INumber<T> => throw null!;

        public static Panel Points<T, TX, TY>(IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
            where TX : notnull
            where TY : notnull => throw null!;

        public static Panel Line<TX, TY>(TX[] x, TY[] y)
            where TX : notnull
            where TY : notnull => throw null!;

        public static Panel Line<TX, TY>(IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
            where TX : IEquatable<TX>
            where TY : IEquatable<TY> => throw null!;

        public static Panel Counts<T>(IReadOnlySeries<T> values)
            where T : IEquatable<T> => throw null!;
    }

    public sealed class Axis
    {
        private Axis() { }

        public static Axis Linear() => throw null!;

        public static Axis Linear<T>(Range<T> domain)
            where T : INumber<T>, IMinMaxValue<T> => throw null!;

        public Axis WithTitle(string title) => throw null!;
    }

    public sealed class Panel
    {
        private Panel() { }

        public static Panel Create(params ReadOnlySpan<Layer> layers) => throw null!;

        public Panel Add(Layer layer) => throw null!;

        public Panel WithX(Axis axis) => throw null!;

        public Panel WithY(Axis axis) => throw null!;
    }

    public sealed class Figure
    {
        private Figure() { }

        public static Figure Single(Panel panel) => throw null!;

        public static Figure FacetColumns<T>(Panel panel, Column<T> by, SharedScale shared)
            where T : notnull => throw null!;

        public Figure WithTitle(string title) => throw null!;

        /// <exception cref="PlotException">The figure has a fault. The exception lists every one that was found.</exception>
        public PreparedFigure Prepare() => throw null!;

        public bool TryPrepare(
            [NotNullWhen(true)] out PreparedFigure? prepared,
            out ImmutableArray<PlotDiagnostic> diagnostics) => throw null!;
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
