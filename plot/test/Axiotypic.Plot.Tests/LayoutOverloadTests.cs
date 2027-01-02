// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks that each way to lay out a figure draws the same page, and that calls in C# choose the intended overload.</summary>
public class LayoutOverloadTests
{
    private const string FontPackages = "Axiotypic.Typography.Fonts.";

    private static readonly SizeD _page = new(640, 480);

    // The first and third points of the warning round to the same position on the page.
    private static readonly Dictionary<string, (Figure Figure, PlotDiagnosticCode[] Warnings)> _figures = new()
    {
        ["panel"] = (Figure.Single(Plots.Points([0, 1, 10], [10, -7, 22])).WithTitle("𝑥 ∼ 𝒩(μ, σ²)"), []),
        ["warning"] = (Figure.Single(Plots.Points([0, 10, double.Epsilon], [2, 0, 1])), [PlotDiagnosticCode.PrecisionLoss]),
        ["grid"] = (Figure.Grid(1, 2, Plots.Line([0, 1], [1, 3]), Plots.Line([0, 4], [2, 1])).WithSharedY().WithTheme(PlotTheme.Dark), []),
        ["surface"] = (Figure.Single(Plots.Surface((x, y) => x + y, new(0, 1), new(0, 1), 3, 3)), []),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Figures => [.. _figures.Keys];

    [Theory]
    [MemberData(nameof(Figures))]
    public void EveryDefaultCallDrawsTheSamePage(string name)
    {
        var (figure, warnings) = _figures[name];
        var prepared = figure.Prepare(Token);

        // This spells out the defaults that the documentation gives.
        var style = new TextStyle(DejaVuSans.Regular, 12) { FallbackFaces = [NotoSansMath.Regular] };
        var expected = prepared.Layout(_page, style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(warnings, expected.Diagnostics.Select(item => item.Code));

#pragma warning disable CA1304, xUnit1051 // The overloads without a culture or a token are among those compared.
        PlotLayout[] layouts =
        [
            figure.Layout(),
            figure.Layout(Token),
            figure.Layout(_page, style),
            figure.Layout(_page, style, CultureInfo.InvariantCulture),
            figure.Layout(_page, style, CultureInfo.InvariantCulture, Token),
            prepared.Layout(),
            prepared.Layout(Token),
            prepared.Layout(_page, style),
            prepared.Layout(_page, style, CultureInfo.InvariantCulture),
        ];
#pragma warning restore CA1304, xUnit1051

        var svg = Svg(expected);
        Assert.All(layouts, layout =>
        {
            Assert.Equal(_page, layout.Picture.Size);
            Assert.Equal(expected.Diagnostics.Select(item => item.ToString()), layout.Diagnostics.Select(item => item.ToString()));
            Assert.Equal(svg, Svg(layout));
        });
    }

    [Fact]
    public void DefaultLabelsDoNotDependOnTheCurrentCulture()
    {
        var prepared = Figure.Single(Plots.Points([0, 1], [0.5, 1.5])).Prepare(Token);
        var expected = Svg(prepared.Layout(Token));
        var current = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaCulture();
            Assert.Equal(expected, Svg(prepared.Layout(Token)));
        }
        finally
        {
            CultureInfo.CurrentCulture = current;
        }
    }

    [Fact]
    public void AFigureAndItsPreparedFigureUseTheSameCulture()
    {
        var figure = Figure.Single(Plots.Points([0, 1], [0.5, 1.5]).WithY(Axis.Linear().WithTicks([0.5, 1.5])));
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var layout = figure.Layout(_page, style, CommaCulture(), Token);
        Assert.Equal(["0,5", "1,5"], layout.Labels.Where(label => label.Role == LabelRole.YTick).Select(label => label.Text).Order());
        Assert.Equal(Svg(figure.Prepare(Token).Layout(_page, style, CommaCulture(), Token)), Svg(layout));
    }

    [Fact]
    public void ALayoutOfAPreparedFigureWritesSeveralFormats()
    {
        var figure = Figure.Single(Plots.Points([1, 2, 3], [2, 4, 3]));
        var layout = figure.Prepare(Token).Layout(Token);
        using var expected = new MemoryStream();
        figure.WritePng(expected, scale: 0.25, cancellationToken: Token);

        using var stream = new MemoryStream();
        layout.WritePng(stream, scale: 0.25, cancellationToken: Token);
        Assert.Equal(expected.ToArray(), stream.ToArray());
        Assert.True(stream.CanWrite);

        // Each bitmap belongs to the caller, so disposing one affects neither the next nor the layout.
        layout.ToBitmap(0.25, Token).Dispose();
        using var bitmap = layout.ToBitmap(0.25, Token);
        Assert.Equal((160, 120), (bitmap.Width, bitmap.Height));
        Assert.Equal(Svg(figure.Layout(Token)), Svg(layout));
    }

    [Fact]
    public void NullArgumentsComeBeforeCancellation()
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1.0, double.PositiveInfinity]));
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var canceled = new CancellationToken(true);
        Assert.Throws<ArgumentNullException>("style", () => figure.Layout(_page, null!, CultureInfo.InvariantCulture, canceled));
        Assert.Throws<ArgumentNullException>("culture", () => figure.Layout(_page, style, null!, canceled));
    }

    /// <summary>The compiler checks most of this. Each call must have exactly one best overload.</summary>
    [Fact]
    public void NamedArgumentsDefaultLiteralsAndMethodGroupsAreNotAmbiguous()
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1, 3]));
        var prepared = figure.Prepare(Token);
        var style = Figure.DefaultTextStyle();
        var culture = CultureInfo.InvariantCulture;
        Func<PlotLayout> figureDefault = figure.Layout;
        Func<PlotLayout> preparedDefault = prepared.Layout;
        Func<CancellationToken, PlotLayout> figureToken = figure.Layout;
        Func<CancellationToken, PlotLayout> preparedToken = prepared.Layout;
        Func<SizeD, TextStyle, PlotLayout> figurePage = figure.Layout;
        Func<SizeD, TextStyle, PlotLayout> preparedPage = prepared.Layout;
        Func<SizeD, TextStyle, CultureInfo, PlotLayout> figureCulture = figure.Layout;
        Func<SizeD, TextStyle, CultureInfo, PlotLayout> preparedCulture = prepared.Layout;
        Func<SizeD, TextStyle, CultureInfo, CancellationToken, PlotLayout> figureAll = figure.Layout;
        Func<SizeD, TextStyle, CultureInfo, CancellationToken, PlotLayout> preparedAll = prepared.Layout;

#pragma warning disable xUnit1051 // A default token and the overloads without one are what this compares.
        PlotLayout[] layouts =
        [
            figure.Layout(default),
            figure.Layout(cancellationToken: default),
            figure.Layout(new(640, 480), new(DejaVuSans.Regular, 12), culture, default),
            figure.Layout(cancellationToken: default, culture: culture, style: style, size: _page),
            figure.Layout(culture: culture, style: style, size: _page),
            prepared.Layout(default),
            prepared.Layout(cancellationToken: default),
            prepared.Layout(new(640, 480), new(DejaVuSans.Regular, 12), culture, default),
            prepared.Layout(cancellationToken: default, culture: culture, style: style, size: _page),
            figureDefault(),
            preparedDefault(),
            figureToken(default),
            preparedToken(default),
            figurePage(_page, style),
            preparedPage(_page, style),
            figureCulture(_page, style, culture),
            preparedCulture(_page, style, culture),
            figureAll(_page, style, culture, default),
            preparedAll(_page, style, culture, default),
            .. new[] { prepared }.Select(item => item.Layout()),
        ];
#pragma warning restore xUnit1051

        var expected = Svg(figure.Layout(Token));
        Assert.All(layouts, layout => Assert.Equal(expected, Svg(layout)));
    }

    /// <summary>
    /// Runs in a separate load context, because other tests in this process have loaded the default fonts already.
    /// </summary>
    [Fact]
    public void OnlyTheDefaultStyleLoadsTheDefaultFonts()
    {
        using var font = new MemoryStream();
        using (var resource = typeof(DejaVuSans).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!)
        {
            resource.CopyTo(font);
        }

        var context = new IsolatedContext();
        var isolated = context.LoadFromAssemblyPath(typeof(LayoutOverloadTests).Assembly.Location).GetType(typeof(LayoutOverloadTests).FullName!)!;
        Run(nameof(DrawWithoutTheDefaultStyle), font.ToArray());
        Assert.Contains(context.Assemblies, assembly => assembly.GetName().Name == "Axiotypic.Plot");
        Assert.DoesNotContain(context.Assemblies, IsFontPackage);

        Run(nameof(DrawWithTheDefaultStyle));
        Assert.Contains(context.Assemblies, IsFontPackage);

        void Run(string method, params object[] arguments) =>
            isolated.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments);

        static bool IsFontPackage(Assembly assembly) => assembly.GetName().Name!.StartsWith(FontPackages, StringComparison.Ordinal);
    }

    private static void DrawWithoutTheDefaultStyle(byte[] font)
    {
        using var stream = new MemoryStream(font);
        var style = new TextStyle(FontFace.Load(stream), 12);
        var figure = Figure.Single(Plots.Line([0, 1], [1, 3]));
        var prepared = figure.Prepare(CancellationToken.None);
        figure.Layout(new(640, 480), style, CultureInfo.InvariantCulture, CancellationToken.None);
        prepared.Layout(new(640, 480), style, CultureInfo.InvariantCulture, CancellationToken.None);
        Assert.Throws<OperationCanceledException>(() => prepared.Layout(new CancellationToken(true)));
    }

    private static void DrawWithTheDefaultStyle() =>
        Figure.Single(Plots.Line([0, 1], [1, 3])).Prepare(CancellationToken.None).Layout(CancellationToken.None);

    /// <summary>A culture that writes a half as 0,5 on every operating system.</summary>
    private static CultureInfo CommaCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = " ";
        return culture;
    }

    private static byte[] Svg(PlotLayout layout)
    {
        using var stream = new MemoryStream();
        layout.WriteSvg(stream);
        Assert.True(stream.CanWrite);
        return stream.ToArray();
    }

    /// <summary>Loads its own copy of each library in this repository, and shares the rest.</summary>
    private sealed class IsolatedContext() : AssemblyLoadContext(nameof(IsolatedContext))
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = Path.Combine(AppContext.BaseDirectory, assemblyName.Name + ".dll");
            return assemblyName.Name!.StartsWith("Axiotypic.", StringComparison.Ordinal) && File.Exists(path)
                ? LoadFromAssemblyPath(path)
                : null;
        }
    }
}
