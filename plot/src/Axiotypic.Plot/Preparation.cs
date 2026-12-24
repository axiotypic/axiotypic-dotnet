// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>Checks a figure and works out its limits and tables. It goes on after a fault, to find the others.</summary>
internal static class Preparation
{
    // Long enough to recognize a key or a title.
    private const int MaxShown = 64;

    /// <summary>Returns the prepared figure, or null when <paramref name="faults"/> has an item.</summary>
    public static PreparedFigure? Prepare(Figure figure, out ImmutableArray<PlotDiagnostic> faults)
    {
        var found = ImmutableArray.CreateBuilder<PlotDiagnostic>();
        var panels = ImmutableArray.CreateBuilder<PreparedPanel>(figure.Panels.Length);
        foreach (var panel in figure.Panels)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"panel-{panels.Count + 1}");
            panels.Add(new PanelPreparation(key, panel, found).Prepare());
        }

        faults = found.DrainToImmutable();
        return faults.IsEmpty ? new(figure.Title, panels.MoveToImmutable()) : null;
    }

    /// <summary>Shortens a long key or title for a message. A fault can repeat in every row, and each has its own message.</summary>
    public static string Shorten(string text)
    {
        if (text.Length <= MaxShown)
        {
            return text;
        }

        // Do not cut a surrogate pair in half.
        var end = char.IsHighSurrogate(text[MaxShown - 1]) ? MaxShown - 1 : MaxShown;
        return $"{text.AsSpan(0, end)}…";
    }
}

/// <summary>Prepares one panel. When it reports a fault, the panel that it returns is not complete.</summary>
internal sealed class PanelPreparation(string key, Panel panel, ImmutableArray<PlotDiagnostic>.Builder faults)
{
    // An axis that is not set is linear, unless a layer cannot use a linear one.
    private readonly ScalePreparation _x = new(
        "x", panel.X, panel.Layers.Any(layer => layer.Data.NeedsCategories) ? ScaleKind.Category : ScaleKind.Linear, key, faults);

    private readonly ScalePreparation _y = new("y", panel.Y, ScaleKind.Linear, key, faults);

    public ScalePreparation X => _x;

    public ScalePreparation Y => _y;

    public PreparedPanel Prepare()
    {
        // The limits of an axis come before the layers, so that the faults follow the order of the figure.
        _x.CheckLimits();
        _y.CheckLimits();
        var layers = ImmutableArray.CreateRange(panel.Layers, layer => layer.Data.Prepare(layer, this));
        return new(key, _x.Finish(), _y.Finish(), layers);
    }

    public PreparedLayer PreparePair<TX, TY>(Layer layer, PairData<TX, TY> data)
        where TX : notnull
        where TY : notnull
    {
        var (hasX, hasY) = (_x.FindPresent(data.X), _y.FindPresent(data.Y));
        var runs = FindRuns(data.X.Values.Length, row => hasX(row) && hasY(row));
        PreparedColumn[] channels = [_x.Add(layer.Key!, data.X, runs), _y.Add(layer.Key!, data.Y, runs)];
        return new(layer.Key!, data.Kind, layer.Title, [.. channels], runs, new RowSource(), null);
    }

    public PreparedLayer PrepareFittedLine<T>(Layer layer, FittedLineData data, Column<T> x)
        where T : notnull
    {
        ImmutableArray<RowRun> runs = [new(0, x.Values.Length)];
        _x.AddNumbers(layer.Key!, x, runs);
        var fit = data.Fit;
        var y = ImmutableArray<double>.Empty;
        if (!double.IsFinite(fit.Slope) || !double.IsFinite(fit.Intercept))
        {
            Report(string.Create(
                CultureInfo.InvariantCulture,
                $"The fit of layer '{Preparation.Shorten(layer.Key!)}' has the slope {fit.Slope} and the intercept {fit.Intercept}. Both must be finite."));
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
                _y.AddNumbers(layer.Key!, Column.Share(y), runs);
            }
            else
            {
                Report($"The fitted line of layer '{Preparation.Shorten(layer.Key!)}' reaches a value that is too large for a Double.");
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

    /// <summary>Finds the runs of rows that have a value in every column.</summary>
    public static ImmutableArray<RowRun> FindRuns(int length, Func<int, bool> isValid)
    {
        var runs = ImmutableArray.CreateBuilder<RowRun>();
        var start = 0;
        for (var row = 0; row <= length; row++)
        {
            if (row < length && isValid(row))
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

/// <summary>Checks the values that the layers put on one axis, and finds its limits and its categories.</summary>
internal sealed class ScalePreparation(
    string name, Axis? axis, ScaleKind defaultKind, string panel, ImmutableArray<PlotDiagnostic>.Builder faults)
{
    private const string NumbersOnly = "A linear axis takes only number types, such as Int32, Double and Decimal.";

    private readonly ScaleKind _kind = axis?.Kind ?? defaultKind;

    public string Name => name;

    /// <summary>Gets the key of the panel.</summary>
    public string Panel => panel;

    private PreparedCategories? _categories;

    // The last layer that does not suit this axis. A layer can put two columns on an axis, and one fault is enough.
    private string? _unsuitedLayer;

    private PreparedDomain? _limits;
    private ExactNumber? _smallest;
    private ExactNumber? _largest;
    private bool _hasOnlyIntegers = true;
    private bool _includesZero;

    public void CheckLimits()
    {
        if (axis?.Domain is not { } domain)
        {
            return;
        }

        if (domain.ToExact() is not { } limits)
        {
            Report(
                PlotDiagnosticCode.AxisTypeMismatch,
                $"The {name} axis of panel '{panel}' has {Describe(domain.ValueType)} limits. {NumbersOnly}");
        }
        else if (limits.Start == limits.End)
        {
            Report(
                PlotDiagnosticCode.InvalidData,
                $"The {name} axis of panel '{panel}' starts and ends at {limits.Start}. Give it two different limits.");
        }
        else
        {
            _limits = limits;
        }
    }

    /// <summary>
    /// Returns a function that says whether a row has a place. On a category axis, a missing value has one if its own column lists it
    /// as a category.
    /// </summary>
    public Func<int, bool> FindPresent<T>(Column<T> column)
        where T : notnull
    {
        return _kind == ScaleKind.Category && column.Categories is IEnumerable<T> categories && categories.Any(Column<T>.IsMissing)
            ? _ => true
            : column.IsValid;
    }

    /// <summary>Adds a column to an axis of either kind.</summary>
    public PreparedColumn Add<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs)
        where T : notnull
    {
        return _kind == ScaleKind.Category ? AddCategories(layer, column, needsBand: false) : AddNumbers(layer, column, runs);
    }

    /// <summary>Finds the place of each row on a category axis.</summary>
    /// <param name="layer">The key of the layer.</param>
    /// <param name="column">The categories.</param>
    /// <param name="needsBand">Whether the layer cannot use a linear axis.</param>
    public PreparedCategoryColumn<T> AddCategories<T>(string layer, Column<T> column, bool needsBand)
        where T : notnull
    {
        var categories = PreparedCategories<T>.Create(column);
        var places = PlaceCategories(layer, categories, needsBand);
        var positions = ImmutableArray.CreateBuilder<int>(column.Values.Length);
        for (var row = 0; row < column.Values.Length; row++)
        {
            var index = categories.IndexOf(column.Values[row]);
            positions.Add(index < 0 ? -1 : places[index]);
            if (index < 0 && column.IsValid(row))
            {
                ReportUndeclared(layer, row);
            }
        }

        return new(name, column, positions.MoveToImmutable());
    }

    /// <summary>
    /// Finds the place of each category of a layer. The first layer sets the categories of the axis, and the others can use only
    /// those.
    /// </summary>
    public ImmutableArray<int> PlaceCategories<T>(string layer, PreparedCategories<T> categories, bool needsBand)
        where T : notnull
    {
        var own = ImmutableArray.CreateRange(Enumerable.Range(0, categories.Values.Length));
        if (_kind != ScaleKind.Category)
        {
            if (needsBand)
            {
                Report(
                    PlotDiagnosticCode.AxisTypeMismatch,
                    $"The {name} axis of panel '{panel}' is linear, but the bars of layer '{Preparation.Shorten(layer)}' stand on categories. " +
                    "Use a category axis, or leave the axis unset.",
                    layer);
            }

            return own;
        }

        // A layer with no categories does not settle anything.
        if (own.IsEmpty)
        {
            return own;
        }

        _categories ??= categories;
        if (_categories is not PreparedCategories<T> known)
        {
            Report(
                PlotDiagnosticCode.AxisTypeMismatch,
                $"The {name} axis of panel '{panel}' has categories of type {Describe(_categories.ValueType)}, but layer " +
                $"'{Preparation.Shorten(layer)}' has {Describe(typeof(T))} values in its {name} channel. The first layer on the axis sets the type.",
                layer);
            return own;
        }

        var places = ImmutableArray.CreateBuilder<int>(own.Length);
        for (var i = 0; i < own.Length; i++)
        {
            places.Add(known.IndexOf(categories.Values[i]));
            if (places[i] < 0)
            {
                Report(
                    PlotDiagnosticCode.InvalidData,
                    $"Layer '{Preparation.Shorten(layer)}' has the category '{Preparation.Shorten(categories.Texts[i])}', but the {name} axis of " +
                    $"panel '{panel}' does not. The first layer on the axis sets its categories.",
                    layer);
            }
        }

        return places.MoveToImmutable();
    }

    /// <summary>Reports a value that its own source does not list as a category.</summary>
    public void ReportUndeclared(string layer, int row)
    {
        Report(
            PlotDiagnosticCode.InvalidData,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Layer '{Preparation.Shorten(layer)}' has a value in row {row} of its {name} channel that is not one of its declared categories."),
            layer,
            row);
    }

    /// <summary>Returns the reader of a column of numbers. Reports a type that the axis cannot place, and returns null if it has none.</summary>
    public NumberReader<T>? FindReader<T>(string layer, Column<T> column)
        where T : notnull
    {
        var reader = NumberReader.Find<T>();
        if (_kind == ScaleKind.Category)
        {
            ReportNotLinear(layer);
        }
        else if (reader is null || column.Categories is not null)
        {
            ReportType(layer, typeof(T), column.Categories is not null);
        }

        return reader;
    }

    /// <summary>Takes two numbers into the limits, for a layer that knows them without reading a column.</summary>
    public void AddLimits(string layer, ExactNumber low, ExactNumber high)
    {
        if (_kind == ScaleKind.Category)
        {
            ReportNotLinear(layer);
        }

        Widen(low, high);
    }

    /// <summary>Takes zero into the limits, because bars stand on it.</summary>
    public void IncludeZero()
    {
        _includesZero = true;
        Widen(ExactNumber.FromInteger(0), ExactNumber.FromInteger(0));
    }

    /// <summary>Reports a type that the axis cannot place and each infinite value, and takes the others into the limits.</summary>
    /// <param name="layer">The key of the layer.</param>
    /// <param name="column">The numbers.</param>
    /// <param name="runs">The rows to read.</param>
    /// <param name="columnName">The name of the result, or null for the name of the axis.</param>
    public PreparedColumn AddNumbers<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs, string? columnName = null)
        where T : notnull
    {
        columnName ??= name;
        var result = new PreparedColumn<T>(columnName, column);

        // Categories can be numbers. Go on to look for infinite values. The figure has a fault, so its limits are not used.
        if (FindReader(layer, column) is not { } reader)
        {
            return result;
        }

        // Compare in the caller's type, which is exact and fast. Only the two limits need a fraction.
        var hasValue = false;
        T smallest = default!, largest = default!;
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                var value = column.Values[row];
                if (!reader.IsFinite(value))
                {
                    Report(
                        PlotDiagnosticCode.InvalidData,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Layer '{Preparation.Shorten(layer)}' has an infinite value in row {row} of its {columnName} channel. A linear axis needs finite values."),
                        layer,
                        row);
                    continue;
                }

                smallest = !hasValue || Comparer<T>.Default.Compare(value, smallest) < 0 ? value : smallest;
                largest = !hasValue || Comparer<T>.Default.Compare(value, largest) > 0 ? value : largest;
                hasValue = true;
            }
        }

        if (hasValue)
        {
            Widen(reader.ToExact(smallest), reader.ToExact(largest));
            _hasOnlyIntegers &= reader.IsInteger;
        }

        return result;
    }

    public PreparedScale Finish()
    {
        return _kind == ScaleKind.Category
            ? new(_kind, axis?.Title, FindBands(), _categories)
            : new(_kind, axis?.Title, _limits ?? FindLimits());
    }

    private PreparedDomain? FindBands()
    {
        if (_categories is not { Texts.Length: > 0 and var count })
        {
            return null;
        }

        var half = ExactNumber.FromInteger(1) / ExactNumber.FromInteger(2);
        return new(ExactNumber.FromInteger(0) - half, ExactNumber.FromInteger(count) - half);
    }

    private void Widen(ExactNumber low, ExactNumber high)
    {
        _smallest = _smallest is { } first && first.CompareTo(low) <= 0 ? first : low;
        _largest = _largest is { } last && last.CompareTo(high) >= 0 ? last : high;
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

        if (_includesZero)
        {
            // Every bar has no height. Zero stays at the bottom, where the bars would stand.
            return new(smallest, ExactNumber.FromInteger(1));
        }

        // One value has no width to scale by. Put it in the middle of limits that suit its size.
        var step = _hasOnlyIntegers || smallest.IsZero ? ExactNumber.FromInteger(1) : smallest.TenthOfMagnitude();
        return new(smallest - step, smallest + step);
    }

    private void ReportNotLinear(string layer)
    {
        if (_unsuitedLayer == layer)
        {
            return;
        }

        _unsuitedLayer = layer;
        Report(
            PlotDiagnosticCode.AxisTypeMismatch,
            $"The {name} axis of panel '{panel}' has categories, but layer '{Preparation.Shorten(layer)}' needs a linear axis for its {name} channel.",
            layer);
    }

    private void ReportType(string layer, Type type, bool hasCategories)
    {
        if (_unsuitedLayer == layer)
        {
            return;
        }

        _unsuitedLayer = layer;
        var limits = axis?.Domain is { } domain ? $" with {Describe(domain.ValueType)} limits" : "";
        var kind = axis is null ? "is not set, so it is linear" : $"is linear{limits}";
        var advice = hasCategories
            ? "A category is not an amount, so a linear axis cannot place it. Use a category axis."
            : NumbersOnly;
        Report(
            PlotDiagnosticCode.AxisTypeMismatch,
            $"The {name} axis of panel '{panel}' {kind}, but layer '{Preparation.Shorten(layer)}' has " +
            $"{(hasCategories ? "categories of type " : "")}{Describe(type)}{(hasCategories ? "" : " values")} " +
            $"in its {name} channel. {advice}",
            layer);
    }

    public void Report(PlotDiagnosticCode code, string message, string? layer = null, int? row = null)
    {
        faults.Add(new(code, message, panel, layer, name, row));
    }

    // Writes NaInt`1 as NaInt<Int32>.
    private static string Describe(Type type)
    {
        return type.IsGenericType
            ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(Describe))}>"
            : type.Name;
    }
}
