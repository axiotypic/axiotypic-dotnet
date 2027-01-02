// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>Finds the range of the numbers that give the points and cells of a panel their colors.</summary>
/// <param name="panel">The key of the panel.</param>
/// <param name="title">The caller's title for the color bar, or null to use the name of the columns.</param>
/// <param name="fixedLimits">The limits that the caller fixed, or null to find them from the numbers.</param>
/// <param name="middle">The value with the neutral color, or null for a scale from low to high.</param>
/// <param name="faults">Receives each problem with the values or the limits.</param>
/// <param name="missingLabel">The caller's label for missing values, or null for the default.</param>
/// <param name="isSet">Whether the caller gave the panel a scale. A panel without one can take its middle from another panel.</param>
/// <param name="cancellation">Stops the work.</param>
internal sealed class ColorPreparation(
    string panel, string? title, Domain? fixedLimits, ColorMiddle? middle, ImmutableArray<PlotDiagnostic>.Builder faults,
    string? missingLabel = null, bool isSet = true, PreparationCancellation cancellation = default)
{
    /// <summary>The name of the channel in a diagnostic and of the column in a table.</summary>
    public const string Channel = "color";

    // The limits, their type checks and their ticks follow a linear axis.
    private readonly ScalePreparation _scale = new(Channel, Axis.ForColors(title, fixedLimits), panel, faults, cancellation);

    private ColorMiddle? _middle = middle;
    private string? _missingLabel = missingLabel;
    private bool _hasNumbers;

    /// <summary>Prepares the scale that the caller gave the panel, or the default one.</summary>
    public ColorPreparation(
        string panel, ColorScale? scale, ImmutableArray<PlotDiagnostic>.Builder faults, PreparationCancellation cancellation)
        : this(panel, scale?.Title, scale?.Domain, scale?.Middle, faults, scale?.MissingLabel, scale is not null, cancellation)
    {
    }

    private bool IsSet => isSet;

    private ExactNumber? MiddleValue => _middle?.Value;

    /// <summary>Uses the range of all the panels together for each of them, and reports settings that one color bar cannot show.</summary>
    public static void Share(ImmutableArray<ColorPreparation> group)
    {
        // Two middles would give one number two colors, and so would a scale from low to high beside one with a middle.
        var first = group.FirstOrDefault(color => color.IsSet) ?? group[0];
        foreach (var color in group.Where(color => !color.IsSet))
        {
            color._middle = first._middle;
            color.IncludeMiddle();
        }

        ImmutableArray<ColorPreparation> others = [.. group.Where(color => color.MiddleValue != first.MiddleValue)];
        foreach (var other in others)
        {
            other._scale.Conflict(first._scale, PlotDiagnosticCode.InvalidData, "the same middle value");
        }

        ShareMissingLabel(group);

        // A panel with limits of its own has checked them already.
        ImmutableArray<ColorPreparation> inheriting = [.. group.Where(color => color._scale.FixedLimits is null)];
        ScalePreparation[] scales = [.. group.Select(color => color._scale)];
        ScalePreparation.ShareTitle(scales);
        ScalePreparation.Share(scales);

        // Limits can leave out a middle only because the panels disagree about it, which already has a report.
        if (others.IsEmpty)
        {
            foreach (var color in inheriting)
            {
                color.CheckMiddle();
            }
        }
    }

    public void CheckLimits()
    {
        _scale.CheckLimits();
        CheckMiddle();
    }

    /// <summary>Takes the numbers of one layer into the range.</summary>
    /// <param name="layer">The key of the layer.</param>
    /// <param name="values">The numbers, one for each row of the layer.</param>
    /// <param name="runs">The rows with a position. The others are not drawn, so they do not count for the range.</param>
    public PreparedColumn Bind(string layer, RowValues values, ImmutableArray<RowRun> runs)
    {
        var column = values.Bind(layer, runs, _scale, cancellation, out var any);
        _hasNumbers |= any;
        IncludeMiddle();
        return column;
    }

    // One bar has one key for missing values.
    private static void ShareMissingLabel(ImmutableArray<ColorPreparation> group)
    {
        var labeled = group.FirstOrDefault(color => color._missingLabel is not null);
        foreach (var color in group)
        {
            if (color._missingLabel is { } label && label != labeled!._missingLabel)
            {
                color._scale.Conflict(labeled._scale, PlotDiagnosticCode.InvalidData, "the same label for missing values");
            }

            color._missingLabel = labeled?._missingLabel;
        }
    }

    // A range that leaves out the middle would not show which side the values are on.
    private void IncludeMiddle()
    {
        if (_hasNumbers && _middle is { } value)
        {
            _scale.Include(value.Value, value.FromDouble);
        }
    }

    // With the middle outside the limits, the numbers inside can all get one color. A middle on a limit leaves out only one side.
    private void CheckMiddle()
    {
        if (_middle is { } value && _scale.FixedLimits is { } limits
            && (value.Value.CompareTo(limits.Start) < 0 || value.Value.CompareTo(limits.End) > 0))
        {
            var (range, number) = value.Describe(limits);
            faults.Add(new(
                PlotDiagnosticCode.InvalidData,
                $"The limits {range} of the color scale of panel '{panel}' leave out its middle value {number}.",
                panel,
                channel: Channel));
        }
    }

    /// <summary>Returns the scale, or null when there are neither numbers nor fixed limits. It never makes up a range.</summary>
    public PreparedColorScale? Finish()
    {
        var scale = _scale.Finish();
        return scale.Domain is { } limits ? new(limits, _middle?.Value, scale.Title) : null;
    }

    /// <summary>Returns what the color bar shows, before any layer adds to it.</summary>
    public PreparedColorBar FinishBar() =>
        new(_scale.Finish(), Finish(), _middle, _missingLabel ?? ColorScale.DefaultMissingLabel);
}

/// <summary>The value with the neutral color.</summary>
/// <param name="Value">The exact value.</param>
/// <param name="FromDouble">Whether the caller gave a binary floating-point number, which reads best as its shortest text.</param>
/// <remarks>
/// The numbers are compared exactly, as on an axis. A <see cref="float"/> of 0.1 is not the <see cref="double"/> 0.1, so in a
/// column where nothing else differs from that middle it lies furthest from it and gets the strongest color. Give the middle
/// the type of the numbers.
/// </remarks>
internal readonly record struct ColorMiddle(ExactNumber Value, bool FromDouble)
{
    /// <summary>Takes a finite number of a type that a linear axis can place.</summary>
    /// <exception cref="ArgumentException">The number is missing or infinite, or an axis cannot place its type.</exception>
    public static ColorMiddle Create<T>(T value, string parameter = "value")
        where T : notnull
    {
        return NumberReader.Find<T>() is { } reader && reader.IsFinite(value)
            ? new(reader.ToExact(value), reader.IsBinaryFloat)
            : throw new ArgumentException("The middle value must be a finite number.", parameter);
    }

    /// <summary>Writes the value for a reader.</summary>
    public string Describe() => FromDouble ? Value.ToDouble().ToString("R", CultureInfo.InvariantCulture) : Value.ToString();

    /// <summary>Writes limits and the value for a reader who compares them.</summary>
    /// <remarks>
    /// The shortest text of a double stands for a slightly different number. If the value would then seem to be on the other side of a
    /// limit, or on a limit when it is not, this writes every digit of all three.
    /// </remarks>
    public (string Limits, string Middle) Describe(PreparedDomain limits)
    {
        var value = Value;
        var shown = PreparedDomain.Shorten(value, FromDouble);
        return KeepsOrder(limits.Start, limits.StartFromDouble) && KeepsOrder(limits.End, limits.EndFromDouble)
            ? (limits.Describe(), Describe())
            : ($"{limits.Start} to {limits.End}", value.ToString());

        bool KeepsOrder(ExactNumber limit, bool fromDouble) =>
            Math.Sign(shown.CompareTo(PreparedDomain.Shorten(limit, fromDouble))) == Math.Sign(value.CompareTo(limit));
    }
}

/// <summary>Gives each number the level of its color. The points, the cells and the color bar all use this.</summary>
internal sealed class PreparedColorScale
{
    private readonly PlotScale _limits;

    // The side above the middle. A number below it has a negative share.
    private readonly PlotScale _side;
    private readonly ExactNumber _center;
    private readonly ExactNumber _reach;

    /// <param name="limits">The smallest and the largest number that the color bar shows.</param>
    /// <param name="middle">The value with the neutral color, or null for a scale from low to high.</param>
    /// <param name="title">The title of the color bar, or null.</param>
    public PreparedColorScale(PreparedDomain limits, ExactNumber? middle, string? title)
    {
        Limits = limits;
        Middle = middle;
        Title = title;
        _limits = new(limits, 0, 1);

        // Both sides of the middle change color at the rate of the longer side, so equal distances from it look equally strong.
        _center = middle ?? ((limits.Start + limits.End) / ExactNumber.FromInteger(2));
        var (below, above) = (_center - limits.Start, limits.End - _center);
        _reach = below.CompareTo(above) > 0 ? below : above;
        _side = new(new(_center, _center + _reach), 0, 1);
        LowestLevel = LevelAt(limits.Start.ToShare(_center, _reach));
        HighestLevel = LevelAt(limits.End.ToShare(_center, _reach));
    }

    public PreparedDomain Limits { get; }

    public ExactNumber? Middle { get; }

    public string? Title { get; }

    /// <summary>Gets the level of the lower limit. It is above zero when the other side of the middle is longer.</summary>
    public int LowestLevel { get; }

    /// <summary>Gets the level of the upper limit.</summary>
    public int HighestLevel { get; }

    /// <summary>Finds where the color of a level starts, as a share of the way from the lower limit to the upper one.</summary>
    /// <remarks>The color ends where that of the next level starts. Half of the first and the last color can lie outside the limits.</remarks>
    public double StartOf(int level)
    {
        var start = Limits.Start.ToShare(_center, _reach);
        var end = Limits.End.ToShare(_center, _reach);
        var edge = (level - ColorLevels.Middle - 0.5) / ColorLevels.Middle;
        return Math.Clamp((edge - start) / (end - start), 0, 1);
    }

    /// <summary>Finds the level of a row, or null when its number is missing.</summary>
    /// <param name="column">The numbers.</param>
    /// <param name="row">The row.</param>
    /// <param name="side">
    /// Zero for a number within the limits, -1 for one below and 1 for one above. A number outside takes the level of the nearer
    /// limit.
    /// </param>
    public int? LevelOf(PreparedColumn column, int row, out int side)
    {
        side = 0;
        if (!column.IsPresent(row))
        {
            return null;
        }

        side = _limits.Place(column, row, out _);
        if (side != 0)
        {
            return side < 0 ? LowestLevel : HighestLevel;
        }

        return LevelAt(_side.TryToShare(column.ReadShort(row), out var share, out _)
            ? share
            : column.ReadExact(row).ToShare(_center, _reach));
    }

    // The share is the distance from the middle, rounded once and then given its sign. Two numbers equally far from the middle
    // therefore always get levels equally far from the middle level. A share measured from the lower limit would not do that.
    private static int LevelAt(double share) =>
        ColorLevels.Middle + (int)Math.Round(share * ColorLevels.Middle, MidpointRounding.AwayFromZero);
}
