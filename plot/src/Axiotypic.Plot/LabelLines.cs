// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>Sets the texts of one layout in the caller's style. It sets each text once, however often the layout asks.</summary>
/// <remarks>
/// It always lets Typography replace what it cannot set, and then looks at what the caller wanted. A style that rejects such
/// text therefore gives the same ticks and finds the same labels as one that replaces it. Use an instance for one layout only,
/// because it keeps every line, including those of ticks that did not fit.
/// </remarks>
internal sealed class LabelLines : TextMeasurer
{
    private readonly TextStyle _style;
    private readonly bool _replaces;
    private readonly Dictionary<string, (TextLine? Line, TextProblems Problems)> _lines = new(StringComparer.Ordinal);

    /// <exception cref="ArgumentException">The size of the style is so extreme that no glyph can be drawn.</exception>
    public LabelLines(TextStyle style)
    {
        // Drawing needs this transform. Without the check, it would fail only after the layout.
        if (!Affine2D.Scaling(style.Size / style.Face.UnitsPerEm).TryInvert(out _))
        {
            throw new ArgumentException("The size of the text is too large or too small to draw.", nameof(style));
        }

        _replaces = style.UnsupportedText == UnsupportedText.Replace;
        _style = _replaces ? style : WithReplacement(style);

        // An empty line has the height of the font. If the style itself is at fault there is none, and each label reports it.
        if (TextLayout.TrySingleLine("", _style, out var line, out _))
        {
            (Ascent, Descent) = (line.Ascent, line.Descent);
        }
    }

    public override double Ascent { get; }

    public override double Descent { get; }

    /// <summary>Returns the advance, which is zero for a text that Typography cannot set even with replacement.</summary>
    public override double Measure(string text)
    {
        return Find(text).Line?.Advance ?? 0;
    }

    public override TextProblems FindProblems(string text)
    {
        return Find(text).Problems;
    }

    public override void Draw(PictureBuilder picture, PlacedLabel label)
    {
        if (Find(label.Text).Line is not { } line)
        {
            throw new InvalidOperationException("A text with no line reached the drawing.");
        }

        if (label.Role != LabelRole.YTitle)
        {
            picture.DrawText(line, label.Baseline, Colors.Black);
            return;
        }

        // Turn the text about the start of its baseline, so that it reads upward.
        var title = new PictureBuilder(default);
        title.DrawText(line, new(0, 0), Colors.Black);
        picture.DrawPicture(
            title.Build(), Affine2D.RotationDegrees(-90).Then(Affine2D.Translation(label.Baseline.X, label.Baseline.Y)));
    }

    /// <summary>Copies a style, but for what it does with text that Typography cannot set.</summary>
    internal static TextStyle WithReplacement(TextStyle style)
    {
        return new(style.Face, style.Size)
        {
            UnsupportedText = UnsupportedText.Replace,
            Language = style.Language,
            Features = style.Features,
        };
    }

    private (TextLine? Line, TextProblems Problems) Find(string text)
    {
        if (!_lines.TryGetValue(text, out var found))
        {
            var isSet = TextLayout.TrySingleLine(text, _style, out var line, out var problems);
            found = (line, new(problems, StopsLayout: !isSet || (!_replaces && !problems.IsEmpty)));
            _lines.Add(text, found);
        }

        return found;
    }
}
