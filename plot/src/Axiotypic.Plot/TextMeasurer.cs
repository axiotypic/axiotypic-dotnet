// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>Formats tick labels and measures, checks and draws each line of text.</summary>
internal abstract class TextMeasurer
{
    // A neighboring panel's glyphs must not change this panel's line height.
    public virtual TextMeasurer ForPanel() => this;

    /// <summary>Gets the height above the baseline that every line needs.</summary>
    public abstract double Ascent { get; }

    /// <summary>Gets the depth below the baseline that every line needs, as a positive distance.</summary>
    public abstract double Descent { get; }

    /// <summary>Returns the length of a line of text.</summary>
    public abstract double Measure(string text);

    public virtual string Format(string number) => number;

    public virtual CultureInfo Culture => CultureInfo.InvariantCulture;

    public virtual void Draw(PictureBuilder picture, PlacedLabel label, Rgba32 ink)
    {
    }

    public virtual bool Check(string label, string? panel, string? channel, ImmutableArray<PlotDiagnostic>.Builder diagnostics)
    {
        return true;
    }
}

/// <summary>Measures and paints the same shaped lines. Only the labels finally chosen can report a problem.</summary>
internal sealed class LabelMeasurer(TextStyle style, CultureInfo culture, CancellationToken cancellationToken) : TextMeasurer
{
    public override TextMeasurer ForPanel() => new LabelMeasurer(style, culture, cancellationToken);

    public override CultureInfo Culture => culture;

    private readonly Dictionary<string, Measurement> _lines = new(StringComparer.Ordinal);
    private double _ascent;
    private double _descent;

    public override double Ascent => _ascent;

    public override double Descent => _descent;

    public override string Format(string number)
    {
        var numbers = culture.NumberFormat;
        // A custom sign can contain a period, and the separator can contain a hyphen.
        // Replace signs only in the original mantissa and exponent.
        var point = number.IndexOf('.', StringComparison.Ordinal);
        return point < 0 || numbers.NumberDecimalSeparator == "."
            ? Signs(number)
            : string.Concat(Signs(number[..point]), numbers.NumberDecimalSeparator, Signs(number[(point + 1)..]));

        string Signs(string part) => part.Replace("-", numbers.NegativeSign, StringComparison.Ordinal);
    }

    public override double Measure(string text)
    {
        var measurement = Get(text);
        return measurement.Line is { } line
            ? Math.Max(line.Advance, line.InkBounds?.Right ?? 0) + measurement.Offset
            : 0;
    }

    public override bool Check(string label, string? panel, string? channel, ImmutableArray<PlotDiagnostic>.Builder diagnostics)
    {
        var measurement = Get(label);
        foreach (var problem in measurement.Problems)
        {
            diagnostics.Add(new(PlotDiagnosticCode.UnsupportedLabel, problem.Message, panel, channel: channel)
            {
                Label = label,
                Text = problem,
            });
        }

        return measurement.Line is not null;
    }

    public override void Draw(PictureBuilder picture, PlacedLabel label, Rgba32 ink)
    {
        var measurement = Get(label.Text);
        var origin = label.Baseline;
        if (label.Role == LabelRole.YTitle)
        {
            var rotated = new PictureBuilder(default);
            rotated.DrawText(measurement.Line!, new(measurement.Offset, 0), ink);
            picture.DrawPicture(rotated.Build(), new(0, -1, 1, 0, origin.X, origin.Y));
        }
        else
        {
            picture.DrawText(measurement.Line!, new(origin.X + measurement.Offset, origin.Y), ink);
        }
    }

    private Measurement Get(string text)
    {
        // A category axis can shape thousands of labels before any marks are placed.
        cancellationToken.ThrowIfCancellationRequested();
        if (!_lines.TryGetValue(text, out var measurement))
        {
            if (TextLayout.TrySingleLine(text, style, out var line, out var problems))
            {
                _ascent = Math.Max(_ascent, Math.Max(line.Ascent, -line.InkBounds?.Top ?? 0));
                _descent = Math.Max(_descent, Math.Max(line.Descent, line.InkBounds?.Bottom ?? 0));
            }

            measurement = new(line, problems, Math.Max(0, -line?.InkBounds?.Left ?? 0));
            _lines.Add(text, measurement);
        }

        return measurement;
    }

    private sealed record Measurement(TextLine? Line, ImmutableArray<TextDiagnostic> Problems, double Offset);
}
