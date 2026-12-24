// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Layout;

/// <summary>One font of a style, with what a line has found out about it. Use an instance for one line.</summary>
/// <param name="face">The font.</param>
/// <param name="size">The em size of the style.</param>
/// <param name="index">The place of the font in the order to try them.</param>
internal sealed class LineFace(FontFace face, double size, int index)
{
    // A text can change script at every letter, and a glyph can come back many times, so find each plan and shape once.
    private readonly Dictionary<string, ShapePlan> _plans = [];
    private readonly Dictionary<int, Ink?> _glyphInk = [];

    // The current run in the form that suits this font, and the first character of the last cluster that a caller asked for.
    private SourceText? _source;
    private ScriptRun _run;
    private MappedRun? _mapped;
    private int _next;

    public FontFace Face { get; } = face;

    /// <summary>The place of the font in the order to try them.</summary>
    public int Index { get; } = index;

    /// <summary>The length of a font unit on the page.</summary>
    public double Scale { get; } = size / face.UnitsPerEm;

    /// <summary>
    /// The advance of all the glyphs so far that have this font, in font units. A sum of whole numbers has no rounding
    /// error, so the position on the page is worked out from these sums each time.
    /// </summary>
    public long Pen { get; set; }

    /// <summary>
    /// The current run in the form that suits this font. A font that no text needs never makes it, and making it reads no
    /// layout table, so that damage to one matters only if the font sets a part of the text.
    /// </summary>
    public MappedRun Mapped => _mapped ??= MappedRun.Create(_source!, _run, scalar => Face.GetGlyphId((int)scalar) != 0);

    /// <summary>Starts the next run.</summary>
    public void Start(SourceText source, ScriptRun run)
    {
        (_source, _run, _mapped, _next) = (source, run, null, 0);
    }

    /// <summary>
    /// Gets the characters of a cluster as places in <see cref="Mapped"/>. Every font has the same clusters. Ask for them
    /// in the order of the text, so that the search takes linear time. An earlier one starts the search again.
    /// </summary>
    /// <param name="start">The start of the cluster in the original text.</param>
    public Range ClusterFrom(int start)
    {
        var characters = Mapped.Characters;
        _next = characters[_next].Cluster > start ? 0 : _next;
        while (characters[_next].Cluster != start)
        {
            _next++;
        }

        var end = _next + 1;
        while (end < characters.Length && characters[end].Cluster == start)
        {
            end++;
        }

        return _next..end;
    }

    /// <summary>Gets the characters from the start of a cluster to a later place in the original text.</summary>
    public ReadOnlySpan<MappedCharacter> CharactersTo(int start, int end)
    {
        var characters = Mapped.Characters.AsSpan()[ClusterFrom(start).Start..];
        var length = 0;
        while (length < characters.Length && characters[length].Cluster < end)
        {
            length++;
        }

        return characters[..length];
    }

    /// <summary>
    /// Finds the first character that needs a glyph and has none. One that draws nothing needs none, and a font can have
    /// an entry for a character together with its variation selector.
    /// </summary>
    public uint? FindMissing(ReadOnlySpan<MappedCharacter> characters)
    {
        for (var i = 0; i < characters.Length; i++)
        {
            var scalar = characters[i].Scalar;
            if (UnicodeLookup.IsDefaultIgnorable(scalar) || (!Rune.IsControl(new(scalar)) && Face.GetGlyphId((int)scalar) != 0))
            {
                continue;
            }

            if (i + 1 == characters.Length || !HasPair(scalar, characters[i + 1].Scalar))
            {
                return scalar;
            }
        }

        return null;
    }

    /// <summary>Finds the first character with a selector that asks for a form that the font lacks.</summary>
    public (uint Scalar, uint Selector)? FindUnmetSelector(ReadOnlySpan<MappedCharacter> characters)
    {
        for (var i = 1; i < characters.Length; i++)
        {
            var (scalar, selector) = (characters[i - 1].Scalar, characters[i].Scalar);
            if (UnicodeLookup.IsVariationSelector(selector)
                && UnicodeLookup.AsksForAnotherForm(scalar, selector)
                && !HasPair(scalar, selector))
            {
                return (scalar, selector);
            }
        }

        return null;
    }

    /// <summary>Gets the lookups for a script.</summary>
    /// <exception cref="TypographyException">
    /// This is the first font, and it lacks a feature that the style turns on. Or a layout table is damaged.
    /// </exception>
    public ShapePlan PlanFor(TextStyle style, ScriptRun run)
    {
        if (!_plans.TryGetValue(run.Script, out var plan))
        {
            plan = ShapePlanner.Create(Face.ShapingFont, style, run, needsFeatures: Index == 0);
            _plans.Add(run.Script, plan);
        }

        return plan;
    }

    /// <summary>Gets the edges of a glyph in font units, or no value if it paints nothing.</summary>
    public Ink? InkOf(int glyph)
    {
        if (!_glyphInk.TryGetValue(glyph, out var ink))
        {
            ink = Ink.Of(Face.GetOutline(glyph));
            _glyphInk.Add(glyph, ink);
        }

        return ink;
    }

    /// <summary>
    /// Finds a glyph that draws nothing: the space, or in a font without one the glyph of an invisible character itself.
    /// </summary>
    public int? FindBlank(uint invisible)
    {
        var blank = (int)Face.ShapingFont.BlankGlyph;
        blank = blank == 0 ? Face.GetGlyphId((int)invisible) : blank;
        return blank != 0 && InkOf(blank) is null ? blank : null;
    }

    private bool HasPair(uint scalar, uint selector)
    {
        return UnicodeLookup.IsVariationSelector(selector) && Face.GetPairGlyphId((int)scalar, (int)selector) != 0;
    }
}
