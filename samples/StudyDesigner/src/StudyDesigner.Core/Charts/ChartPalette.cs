// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Plot;

namespace StudyDesigner.Core.Charts;

/// <summary>The colors of a chart in one theme.</summary>
public sealed class ChartPalette
{
    private readonly Rgba32 _power;
    private readonly Rgba32 _success;
    private readonly Rgba32 _precision;
    private readonly Rgba32 _muted;

    private ChartPalette(PlotTheme theme, Rgba32 background, Rgba32 text, Rgba32 quietText, Rgba32 power, Rgba32 success,
        Rgba32 precision, Rgba32 muted)
    {
        (Theme, Background, Text, QuietText) = (theme, background, text, quietText);
        (_power, _success, _precision, _muted) = (power, success, precision, muted);
    }

    /// <summary>The colors on a light background.</summary>
    public static ChartPalette Light { get; } = new(PlotTheme.Light, new(255, 255, 255, 255), new(27, 27, 27, 255),
        new(96, 96, 96, 255), new(0, 95, 184, 255), new(200, 74, 0, 255), new(16, 124, 16, 255), new(138, 138, 138, 255));

    /// <summary>The colors on a dark background.</summary>
    public static ChartPalette Dark { get; } = new(PlotTheme.Dark, new(26, 31, 40, 255), new(255, 255, 255, 255),
        new(200, 200, 200, 255), new(51, 140, 237, 255), new(231, 102, 36, 255), new(84, 176, 84, 255),
        new(157, 157, 157, 255));

    /// <summary>The background, which Plot chooses with its theme.</summary>
    public Rgba32 Background { get; }

    internal PlotTheme Theme { get; }

    internal Rgba32 Text { get; }

    internal Rgba32 QuietText { get; }

    /// <summary>The color that stands for something.</summary>
    public Rgba32 this[ChartColor color] => color switch
    {
        ChartColor.Power => _power,
        ChartColor.Success => _success,
        ChartColor.Precision => _precision,
        _ => _muted,
    };
}
