// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Checks a figure and works out its limits and tables. It goes on after a fault, to find the others.</summary>
internal static class Preparation
{
    /// <summary>Returns the prepared figure, or null when <paramref name="faults"/> has an item.</summary>
    /// <param name="figure">The figure.</param>
    /// <param name="cancellation">Stops the work. Cancellation comes before any fault, even one that was already found.</param>
    /// <param name="faults">Every problem that was found.</param>
    public static PreparedFigure? Prepare(Figure figure, PreparationCancellation cancellation, out ImmutableArray<PlotDiagnostic> faults)
    {
        cancellation.Check();
        var found = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        if (figure.Surface is { } panel)
        {
            var surface = SurfacePreparation.Prepare(panel, found, cancellation);
            faults = found.DrainToImmutable();
            return surface is not null ? new(figure.Title, [], figure.Shape, figure.Description, figure.Style) { Surface = surface } : null;
        }

        var panels = ImmutableArray.CreateBuilder<PreparedPanel>(figure.Panels.Length);
        var shape = figure.Shape;
        var shared = shape.Sharing.Legend ? new SeriesIndex(true, found) : null;
        var inputs = new PanelPreparation[figure.Panels.Length];
        var sharesColors = shape.Sharing.Colors && figure.Panels.Any(PanelPreparation.HasColors);
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i] = new(figure.PanelKeys[i], figure.Panels[i], found, cancellation);
            inputs[i].Prepare(shared ?? new SeriesIndex(false, found), sharesColors);
        }

        if (found.Count == 0)
        {
            Share(shape.Sharing.X, input => input.X);
            Share(shape.Sharing.Y, input => input.Y);
            if (sharesColors)
            {
                ColorPreparation.Share([.. inputs.Where(input => input.UsesColors).Select(input => input.Colors)]);
            }
        }

        foreach (var input in inputs)
        {
            cancellation.Check();
            input.CheckUnits();
        }

        void Share(AxisSharing scope, Func<PanelPreparation, ScalePreparation> axis)
        {
            if (scope != AxisSharing.Independent)
            {
                foreach (var group in shape.Groups(scope))
                {
                    ScalePreparation.Share([.. group.Select(i => axis(inputs[i]))]);
                }
            }
        }

        faults = found.DrainToImmutable();
        if (!faults.IsEmpty)
        {
            return null;
        }

        foreach (var input in inputs)
        {
            cancellation.Check();
            panels.Add(input.Finish());
        }

        var prepared = panels.MoveToImmutable();
        return new(figure.Title, prepared, shape, figure.Description, figure.Style)
        {
            SharedColorBar = shape.Sharing.Colors
                ? prepared.FirstOrDefault(panel => panel.ColorBar is not null)?.ColorBar!.Add(prepared.SelectMany(panel => panel.Layers))
                : null,
        };
    }
}

/// <summary>Prepares one panel. When it reports a fault, the panel that it returns is not complete.</summary>
internal sealed partial class PanelPreparation(
    string key, Panel panel, ImmutableArray<PlotDiagnostic>.Builder faults, PreparationCancellation cancellation)
{
    private readonly ScalePreparation _x = new("x", panel.X, key, faults, cancellation);
    private readonly ScalePreparation _y = new("y", panel.Y, key, faults, cancellation);
    private readonly ColorPreparation _colors = new(key, panel.ColorScale, faults, cancellation);

    private ImmutableArray<PreparedLayer> _layers;

    public ScalePreparation X => _x;

    public ScalePreparation Y => _y;

    public ColorPreparation Colors => _colors;

    /// <summary>Gets whether a layer takes the colors of its points or cells from numbers.</summary>
    public bool HasColorValues => HasColors(panel);

    /// <summary>Gets whether the panel has a say in a color scale that it shares. A panel without numbers can set its limits.</summary>
    public bool UsesColors => panel.ColorScale is not null || HasColorValues;

    public static bool HasColors(Panel panel) => panel.Layers.Any(layer => layer.ColorValues is not null || layer.Data.IsHeatMap);

    /// <summary>Checks the axes and the color scale, and reads the layers.</summary>
    /// <param name="series">Numbers the series.</param>
    /// <param name="sharesColors">Whether the panels share a color scale that at least one of them uses.</param>
    public void Prepare(SeriesIndex series, bool sharesColors)
    {
        // The limits of an axis come before the layers, so that the faults follow the order of the figure.
        _x.CheckLimits();
        _y.CheckLimits();
        if (HasColorValues || sharesColors)
        {
            _colors.CheckLimits();
        }

        _layers = ImmutableArray.CreateRange(panel.Layers, layer =>
        {
            cancellation.Check();
            return layer.Data.Prepare(layer, this) with { Series = series.Index(key, layer, out var look), Look = look, Style = layer.Style };
        });
        for (var i = 0; i < _layers.Length; i++)
        {
            // A vertical rule has no height, so it is not on this axis.
            if (_layers[i].Kind != MarkKind.RuleX)
            {
                _y.AddLayer(panel.Layers[i].Data.IsCount);
            }
        }

        if (panel.BarLayout == BarLayout.Grouped)
        {
            GroupBars();
        }
        else if (panel.BarLayout == BarLayout.Stacked && faults.Count == 0)
        {
            StackBars();
        }
    }

    /// <summary>Checks the axes for equal units. An axis that the panel does not set can take its kind from another panel first.</summary>
    public void CheckUnits()
    {
        if (panel.EqualUnits)
        {
            _x.RequireEqualUnits();
            _y.RequireEqualUnits();
        }
    }

    public PreparedPanel Finish()
    {
        var result = new PreparedPanel(key, _x.Finish(), _y.Finish(), _layers) { EqualUnits = panel.EqualUnits };
        if (!HasColorValues)
        {
            return result;
        }

        var bar = _colors.FinishBar();
        var layers = ImmutableArray.CreateRange(_layers, layer => layer with { Colors = layer.Colors?.Apply(bar.Scale, layer.Runs, cancellation) });
        return result with { Layers = layers, ColorBar = bar.Add(layers) };
    }

    public PreparedLayer PreparePair<TX, TY>(Layer layer, PairData<TX, TY> data)
        where TX : notnull
        where TY : notnull
    {
        var runs = FindRuns(data.X, data.Y);
        var bars = data.Kind == MarkKind.Bars;
        var horizontal = _x.Bind(layer.Key!, data.X, runs, bars);
        var vertical = bars ? _y.BindHeights(layer.Key!, data.Y, runs) : _y.Bind(layer.Key!, data.Y, runs);

        return new(
            layer.Key!,
            data.Kind,
            layer.Title,
            [horizontal, vertical],
            runs,
            new RowSource(),
            bars && panel.BarLayout != BarLayout.Overlay ? BarTable(data.X, data.Y, runs)
                : layer.ColorValues is { } values ? ColorTable(data.X, data.Y, values, runs)
                : null)
        {
            Colors = BindColors(layer, runs),
        };
    }

    private PointColors? BindColors(Layer layer, ImmutableArray<RowRun> runs)
    {
        if (layer.ColorValues is not { } values)
        {
            return null;
        }

        if (layer.Style.Color is not null)
        {
            faults.Add(new(
                PlotDiagnosticCode.InvalidData,
                $"Layer '{MessageText.Describe(layer.Key!)}' has a fixed color and color values. Use only one of "
                    + $"{nameof(Layer)}.{nameof(Layer.WithColor)} and {nameof(Layer)}.{nameof(Layer.WithColorValues)}.",
                key,
                layer.Key,
                ColorPreparation.Channel));
        }

        return new(_colors.Bind(layer.Key!, values, runs));
    }

    private PreparedTable ColorTable<TX, TY>(Column<TX> x, Column<TY> y, RowValues colors, ImmutableArray<RowRun> runs)
        where TX : notnull
        where TY : notnull
    {
        var rows = new CompleteRows(runs, x.Values.Length);
        return new([
            rows.Keep("x", x, cancellation) with { IsCategory = _x.IsCategorical },
            rows.Keep("y", y, cancellation) with { IsCategory = _y.IsCategorical },
            colors.Keep(ColorPreparation.Channel, rows, cancellation),
        ], rows, cancellation);
    }

    public PreparedLayer PrepareFittedLine<T>(Layer layer, FittedLineData data, Column<T> x)
        where T : notnull
    {
        ImmutableArray<RowRun> runs = [new(0, x.Values.Length)];
        _x.AddFit(layer.Key!, x, runs);
        var fit = data.Fit;
        var y = ImmutableArray<double>.Empty;
        if (!double.IsFinite(fit.Slope) || !double.IsFinite(fit.Intercept))
        {
            Report(string.Create(
                CultureInfo.InvariantCulture,
                $"The fit of layer '{MessageText.Describe(layer.Key!)}' has the slope {fit.Slope} and the intercept {fit.Intercept}. Both must be finite."));
        }
        else if (NumberReader.Find<T>() is { } reader)
        {
            // A limit such as 2⁵³ + 1 has no double, so LinearRegressionResult.Predict would move it. Work with the exact limit
            // and round only the result. For a limit that a double can hold, this gives the same bits as Predict, except that
            // Predict can return a negative zero and this cannot.
            var (slope, intercept) = (ExactNumber.FromDouble(fit.Slope), ExactNumber.FromDouble(fit.Intercept));
            y = ImmutableArray.CreateRange(x.Values, value => ((slope * reader.ToExact(value)) + intercept).ToDouble());
            if (y.All(double.IsFinite))
            {
                _y.AddFit(layer.Key!, Column.Share(y), runs);
            }
            else
            {
                Report($"The fitted line of layer '{MessageText.Describe(layer.Key!)}' reaches a value that is too large for a Double.");
            }
        }

        return new(
            layer.Key!,
            MarkKind.Line,
            layer.Title,
            [new PreparedColumn<T>("x", x), new PreparedColumn<double>("y", Column.Share(y))],
            runs,
            new FitSource(fit),
            new([
                new PreparedColumn<double>("intercept", Column.Share([fit.Intercept])),
                new PreparedColumn<double>("slope", Column.Share([fit.Slope])),
            ]));

        void Report(string message)
        {
            faults.Add(new(PlotDiagnosticCode.InvalidData, message, key, layer.Key, "y"));
        }
    }

    private ImmutableArray<RowRun> FindRuns<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return FindRuns(x.Values.Length, row => x.IsValid(row) && y.IsValid(row));
    }

    private ImmutableArray<RowRun> FindRuns(int length, Func<int, bool> valid)
    {
        var runs = ImmutableArray.CreateBuilder<RowRun>();
        var start = 0;
        for (var row = 0; row <= length; row++)
        {
            cancellation.Check();
            if (row < length && valid(row))
            {
                continue;
            }

            if (row > start)
            {
                runs.Add(new(start, row - start));
            }

            start = row + 1;
        }

        return runs.DrainToImmutable();
    }
}

/// <summary>Checks the values that the layers put on one axis, and finds its limits.</summary>
/// <param name="name">The channel.</param>
/// <param name="axis">The caller's axis, or null.</param>
/// <param name="panel">The key of the panel, or null for a surface.</param>
/// <param name="faults">Receives the problems.</param>
/// <param name="cancellation">Stops the work.</param>
internal sealed partial class ScalePreparation(
    string name, Axis? axis, string? panel, ImmutableArray<PlotDiagnostic>.Builder faults, PreparationCancellation cancellation)
{
    private string AxisKind => _kind switch
    {
        ScaleKind.Utc => "UTC time",
        ScaleKind.Log10 => "base-10 logarithmic",
        ScaleKind.SquareRoot => "square-root",
        ScaleKind.Category or ScaleKind.Ordinal => "category",
        _ => "linear",
    };

    // Colors have the same limits and ticks as a linear axis, but a reader does not call their scale an axis.
    private bool IsColor => name == ColorPreparation.Channel;

    private string Place => IsColor ? "color scale" : $"{name} axis";

    private string Subject => panel is null ? $"The {Place} of the surface" : $"The {Place} of panel '{panel}'";

    private string KindOfPlace => IsColor ? Place : $"{AxisKind} axis";

    private string NumbersOnly => $"A {KindOfPlace} takes only number types, such as Int32, Double and Decimal.";

    private PreparedDomain? _limits;
    private TickFormat? _format = axis?.Format;
    private ExactNumber? _smallest;
    private ExactNumber? _largest;
    private bool _smallestFromDouble;
    private bool _largestFromDouble;
    private bool _hasOnlyIntegers = true;
    private bool _hasSingles;
    private bool _hasCounts;
    private bool _hasOtherLayers;
    private string? _title = axis?.Title;
    private string? _columnName;
    private bool _hasSeveralNames;

    public void CheckLimits()
    {
        if (Ticks is { } ticks)
        {
            if (ticks.IsUtc && _kind != ScaleKind.Utc)
            {
                Report(PlotDiagnosticCode.AxisTypeMismatch, $"A {AxisKind} axis cannot use UTC ticks.");
            }
            else if (!ticks.IsUtc && (IsCategorical || _kind == ScaleKind.Utc))
            {
                Report(PlotDiagnosticCode.AxisTypeMismatch, $"A {AxisKind} axis cannot use numeric ticks.");
            }
            else if (!ticks.Entries.IsEmpty)
            {
                // Positions increase, so only the first can decide whether the entire list is in the scale's domain.
                CheckValue(ticks.Entries[0].Value);
            }
        }

        if (MinorTicks is { } minor)
        {
            if (IsCategorical || _kind == ScaleKind.Utc)
            {
                Report(PlotDiagnosticCode.AxisTypeMismatch, $"A {AxisKind} axis cannot use minor ticks.");
            }
            else
            {
                CheckValue(minor.Entries[0].Value);
                if (Ticks is { } major && minor.FindShared(major, cancellation) is { } position)
                {
                    Report(
                        PlotDiagnosticCode.InvalidData,
                        $"{Subject} has both a major and a minor tick at {position}. Keep only one of them.");
                }
            }
        }

        if (_format is not null)
        {
            if (IsCategorical || _format.IsUtc != (_kind == ScaleKind.Utc))
            {
                var content = _format.IsUtc ? "date or time" : "number";
                Report(PlotDiagnosticCode.AxisTypeMismatch, $"A {AxisKind} axis cannot use a {content} format for its ticks.");
            }
            else if (Ticks?.Literal == true)
            {
                Report(
                    PlotDiagnosticCode.InvalidData,
                    $"{Subject} has literal tick labels and a tick format. Keep only one of them.");
            }
        }

        if (axis?.Domain is not { } domain)
        {
            return;
        }

        if (domain.ToExact() is not { } limits)
        {
            Report(
                PlotDiagnosticCode.AxisTypeMismatch,
                $"{Subject} has {Describe(domain.ValueType)} limits. {NumbersOnly}");
        }
        else if (limits.Start == limits.End)
        {
            Report(
                PlotDiagnosticCode.InvalidData,
                $"{Subject} starts and ends at {limits.Start}. Give it two different limits.");
        }
        else
        {
            CheckValue(limits.Start);
            _limits = limits;
        }
    }

    public void AddFit<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs)
        where T : notnull
    {
        if (_kind is ScaleKind.Log10 or ScaleKind.SquareRoot or ScaleKind.Utc)
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch,
                $"A fitted line needs linear axes. Sample the fit before drawing it on a {AxisKind} axis.", layer);
            return;
        }

        Add(layer, column, runs);
    }

    /// <summary>Reports a logarithmic or square-root axis, and says whether the layer can go on.</summary>
    public bool RequireLinear(string layer, string message)
    {
        if (_kind is ScaleKind.Log10 or ScaleKind.SquareRoot)
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch, message, layer);
            return false;
        }

        return true;
    }

    /// <summary>Reports an axis on which the length of a unit changes or has no meaning.</summary>
    public void RequireEqualUnits()
    {
        if (_kind != ScaleKind.Linear)
        {
            Report(
                PlotDiagnosticCode.AxisTypeMismatch,
                $"{Subject} is a {AxisKind} axis. Equal units need two linear axes.");
        }
    }

    public PreparedColumn BindHeights<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs, Func<int, int?>? sourceRow = null)
        where T : notnull
    {
        if (_kind == ScaleKind.Utc)
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch, "An instant cannot be a height above zero.", layer);
            return new PreparedColumn<T>(name, column);
        }

        var heights = BindContinuous(layer, column, runs, sourceRow);
        if (!runs.IsEmpty)
        {
            IncludeZero(layer, isBaseline: true);
        }

        return heights;
    }

    public void IncludeZero(string layer, bool isBaseline)
    {
        if (_kind == ScaleKind.Log10)
        {
            Report(PlotDiagnosticCode.InvalidData, "A logarithmic axis cannot show a zero baseline.", layer);
        }

        Include(ExactNumber.FromInteger(0), isBaseline: isBaseline);
    }

    public void CheckValue(ExactNumber value, string? layer = null, int? row = null)
    {
        if ((_kind == ScaleKind.Log10 && value.Sign <= 0) || (_kind == ScaleKind.SquareRoot && value.Sign < 0))
        {
            var requirement = _kind == ScaleKind.Log10 ? "positive" : "nonnegative";
            Report(PlotDiagnosticCode.InvalidData, $"A {AxisKind} axis needs {requirement} values and limits.", layer, row);
        }
    }

    /// <summary>Reports a type that the axis cannot place and each infinite value, and takes the others into the limits.</summary>
    public void Add<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs, Func<int, int?>? sourceRow = null)
        where T : notnull
    {
        sourceRow ??= static row => row;
        if (_kind == ScaleKind.Utc)
        {
            AddInstants(layer, column, runs, sourceRow);
            return;
        }

        RequireNumeric(layer, column.Name);
        var reader = NumberReader.Find<T>();
        if (_kind is not (ScaleKind.Category or ScaleKind.Ordinal) && (reader is null || column.Categories is not null))
        {
            ReportType(layer, typeof(T), column.Categories is not null);
        }

        // Categories can be numbers. Go on to look for infinite values. The figure has a fault, so its limits are not used.
        if (reader is null)
        {
            return;
        }

        // Compare in the caller's type, which is exact and fast. Linear axes only need fractions for the two limits.
        var hasValue = false;
        T smallest = default!, largest = default!;
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellation.Check();
                var value = column.Values[row];
                if (!reader.IsFinite(value))
                {
                    var index = sourceRow(row);
                    var location = index is null ? "" : string.Create(CultureInfo.InvariantCulture, $"row {index} of ");
                    Report(
                        PlotDiagnosticCode.InvalidData,
                        $"Layer '{MessageText.Describe(layer)}' has an infinite value in {location}its {name} channel. A {KindOfPlace} needs finite values.",
                        layer,
                        index);
                    continue;
                }

                if (_kind is ScaleKind.Log10 or ScaleKind.SquareRoot && !reader.ToShort(value).IsPositive)
                {
                    // Sorted observations have a source index, but grid positions and counts have none.
                    CheckValue(reader.ToExact(value), layer, sourceRow(row));
                }

                smallest = !hasValue || Comparer<T>.Default.Compare(value, smallest) < 0 ? value : smallest;
                largest = !hasValue || Comparer<T>.Default.Compare(value, largest) > 0 ? value : largest;
                hasValue = true;
            }
        }

        if (hasValue)
        {
            Include(reader.ToExact(smallest), reader.IsBinaryFloat);
            Include(reader.ToExact(largest), reader.IsBinaryFloat);
            _hasOnlyIntegers &= reader.IsInteger;
            _hasSingles |= typeof(T) == typeof(float) || typeof(T) == typeof(NaFloat<float>);
        }
    }

    /// <summary>Records whether a layer shows counts on this axis. A layer without rows is still on the axis.</summary>
    public void AddLayer(bool isCount)
    {
        _hasCounts |= isCount;
        _hasOtherLayers |= !isCount;
    }

    public PreparedScale Finish()
    {
        var columnTitle = _title is null && !_hasSeveralNames ? _columnName : null;
        var domain = _limits ?? FindTypedLimits();
        var categories = _labels?.Texts ?? [];
        if (categories.Length > 0)
        {
            domain = new(ExactNumber.FromDecimal(-0.5m), ExactNumber.FromDecimal(categories.Length - 0.5m));
        }

        return new(_kind, _title ?? columnTitle, domain)
        {
            HasColumnTitle = columnTitle is not null,
            Reversed = _reversed,
            HasSingles = _hasSingles,
            WholeNumbers = _hasCounts && !_hasOtherLayers,
            Categories = categories,
            CategoryKeys = _categoryKeys,
            RequestedTicks = domain is null ? null : _sharedTicks?.Positions ?? Ticks?.Project(domain, _kind, cancellation),
            TickRequest = Ticks,
            LiteralTickLabels = Ticks?.Literal == true,
            MinorTicks = domain is null ? [] : _sharedMinorTicks?.Positions ?? MinorTicks?.Project(domain, _kind, cancellation) ?? [],
            MinorTickRequest = MinorTicks,
            GridLines = axis?.HasGridLines == true,
            MinorGridLines = axis?.HasMinorGridLines == true,
            TickFormat = _format,
        };
    }

    // An axis with no title takes the name of its columns. If their names differ, no single name describes the axis. A column
    // with no name does not count, so adding a fitted line keeps the title.
    private void AddName(string? columnName)
    {
        if (!string.IsNullOrWhiteSpace(columnName))
        {
            _hasSeveralNames |= _columnName is not null && _columnName != columnName;
            _columnName ??= columnName;
        }
    }

    // Limits calculated from one value have the source of that value.
    private PreparedDomain? FindTypedLimits()
    {
        if (FindLimits() is not { } limits)
        {
            return null;
        }

        limits = limits with { StartFromDouble = _smallestFromDouble, EndFromDouble = _largestFromDouble };
        return _smallest == _largest ? limits : AddMargin(limits);
    }

    private PreparedDomain? FindLimits()
    {
        if (_smallest is not { } smallest || _largest is not { } largest)
        {
            return null;
        }

        if (smallest != largest)
        {
            return new(smallest, largest);
        }

        if (_kind == ScaleKind.Utc)
        {
            var instant = (long)smallest.RoundToInteger();
            return new(ExactNumber.FromInteger(Math.Max(0, instant - TimeSpan.TicksPerSecond)),
                ExactNumber.FromInteger(Math.Min(DateTime.MaxValue.Ticks, instant + TimeSpan.TicksPerSecond)));
        }

        // One value has no width to scale by. Put it in the middle of limits that suit its size.
        if (_kind == ScaleKind.Log10)
        {
            var ten = ExactNumber.FromInteger(10);
            return new(smallest / ten, largest * ten);
        }

        if (_kind == ScaleKind.SquareRoot)
        {
            return new(ExactNumber.FromInteger(0), largest.IsZero ? ExactNumber.FromInteger(1) : largest * ExactNumber.FromInteger(4));
        }

        var step = _hasOnlyIntegers || smallest.IsZero ? ExactNumber.FromInteger(1) : smallest.TenthOfMagnitude();
        return new(smallest - step, smallest + step);
    }

    private void ReportType(string layer, Type type, bool hasCategories)
    {
        var limits = _kind != ScaleKind.Utc && axis?.Domain is { } domain ? $" with {Describe(domain.ValueType)} limits" : "";
        var kind = axis is null ? "is not set, so it is linear" : $"is {AxisKind}{limits}";
        var advice = hasCategories
            ? $"A category is not an amount, so a {KindOfPlace} cannot place it."
            : NumbersOnly;
        Report(
            PlotDiagnosticCode.AxisTypeMismatch,
            $"{Subject} {kind}, but layer '{MessageText.Describe(layer)}' has " +
            $"{(hasCategories ? "categories of type " : "")}{Describe(type)}{(hasCategories ? "" : " values")} " +
            $"in its {name} channel. {advice}",
            layer);
    }

    private void Report(PlotDiagnosticCode code, string message, string? layer = null, int? row = null)
    {
        faults.Add(new(code, message, panel, layer, name, row));
    }

    // Writes NaInt`1 as NaInt<Int32>.
    internal static string Describe(Type type)
    {
        return type.IsGenericType
            ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(Describe))}>"
            : type.Name;
    }
}
