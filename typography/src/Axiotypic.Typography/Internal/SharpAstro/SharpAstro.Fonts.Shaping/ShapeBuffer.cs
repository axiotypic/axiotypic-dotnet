// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.SharpAstro.Otl;

namespace Axiotypic.Typography.Internal.SharpAstro;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/ShapeBuffer.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>Direction a run is laid out in. The engine does not do bidi (UAX #9) —
/// callers pass pre-segmented single-direction runs, exactly like HarfBuzz.</summary>
internal enum ShapeDirection
{
    LeftToRight,
    RightToLeft,
}

/// <summary>How a glyph is attached to its <see cref="ShapeBuffer"/> chain parent, so the
/// positioning-finish pass propagates it correctly: a <see cref="Mark"/> folds in the
/// parent's offset and subtracts the advances between them; a <see cref="Cursive"/> glyph
/// only inherits the parent's cross-stream (y) offset (its main-stream advance is adjusted
/// in place when the attachment is recorded).</summary>
internal enum AttachType : byte
{
    None = 0,
    Mark = 1,
    Cursive = 2,
}

/// <summary>What a glyph stands for, if its character draws nothing. A rule of the font can make it a glyph like any other.</summary>
internal enum InvisibleKind : byte
{
    /// <summary>An ordinary glyph.</summary>
    None = 0,

    /// <summary>A character such as a soft hyphen. No rule sees it unless the rule names it.</summary>
    Ordinary = 1,

    /// <summary>A zero-width non-joiner. It keeps a substitution from joining the letters around it.</summary>
    NonJoiner = 2,

    /// <summary>A zero-width joiner. Some features see it.</summary>
    Joiner = 3,

    /// <summary>A character that every substitution sees, such as a tag, although it draws nothing.</summary>
    Seen = 4,
}

/// <summary>
/// The mutable glyph run a shaper works on: parallel arrays of glyph data, reusable
/// across calls (geometric growth, no steady-state allocation). Fill it with
/// <see cref="AddText"/>, hand it to <see cref="Shaper.Shape"/>, then read the results.
///
/// <para><b>Slots hold codepoints before shaping, glyph ids after</b> — shaping maps
/// codepoints through cmap in place (HarfBuzz's model). <see cref="Clusters"/> are
/// UTF-16 code-unit offsets into the source text (plus the <c>clusterOffset</c> passed
/// to <see cref="AddText"/>) — the same convention DIR.Lib's <c>ShapedGlyph.Cluster</c>
/// uses; a ligature merges clusters to the minimum (cluster level 0).</para>
///
/// <para><b>Positions are deltas in font units.</b> <see cref="XAdvanceDeltas"/> is the
/// GPOS/kern adjustment <em>relative to the glyph's hmtx advance</em> — deliberately not
/// the absolute advance, so renderer-side glyph caches stay authoritative for base
/// advances (the A2 renderer contract). <see cref="XOffsets"/>/<see cref="YOffsets"/>
/// are placement shifts (Y up, font units).</para>
///
/// <para>Not thread-safe; use one buffer per shaping thread.</para>
/// </summary>
internal sealed class ShapeBuffer
{
    private uint[] _glyphs = new uint[64];
    private int[] _clusters = new int[64];
    private ushort[] _masks = new ushort[64];
    private byte[] _classes = new byte[64];
    private InvisibleKind[] _invisible = []; // Has slots only while _hasInvisible is true
    private int[] _advDeltas = new int[64];
    private int[] _xOffsets = new int[64];
    private int[] _yOffsets = new int[64];
    // Relative buffer offset to a glyph's attachment parent (0 = not attached), and the
    // kind of attachment. Set by GPOS mark/cursive positioning, then consumed (zeroed) by
    // the positioning-finish propagation pass — HarfBuzz's attach_chain, same delta model.
    private int[] _attachChain = new int[64];
    private byte[] _attachType = new byte[64];
    private int[] _bases = [];
    private int _length;

    // While substitutions run, the arrays can have a gap of unused slots: slot i is at i before _gapStart and at
    // i + _gapLength from there on. A lookup walks forward, so moving the gap to each change costs little, where
    // moving the rest of the run would cost its whole length each time.
    private int _gapStart;
    private int _gapLength;

    // Far more than text needs, so only a damaged or hostile font reaches a limit.
    private const int MinLimit = 16_384;
    private const int MaxNewGlyphsPerCharacter = 64;
    private const int MaxNestedLookupsPerCharacter = 1024;
    private const int MaxComparisonsPerCharacter = 16_384;
    private int _newGlyphsLeft = int.MaxValue;
    private int _nestedLookupsLeft = int.MaxValue;
    private int _comparisonsLeft = int.MaxValue;
    private bool _sharesLimits;

    // Largest input codepoint added since Clear (AddText), and whether any GPOS mark/cursive
    // attachment was recorded — cheap signals that let the shaper skip the canonical-mark passes
    // for sub-U+0300 runs, and the finish pass's chain resolution when nothing attached.
    private uint _maxCodepoint;
    private bool _hasAttachments;

    // Whether any slot has an invisible kind, and what the lookup that runs now does with one.
    private bool _hasInvisible;
    private bool _isPositioning;
    private bool _seesJoiners;

    // The last search for a visible glyph in each direction while positioning.
    private (int From, LookupFlags Flags, int MarkFilteringSet, int Found)? _nextVisible;
    private (int From, LookupFlags Flags, int MarkFilteringSet, int Found)? _previousVisible;

    // The last long search for each value of a rule. Most text needs none.
    private Dictionary<Search, Stop>? _found;

    /// <summary>Number of glyphs currently in the buffer.</summary>
    public int Length => _length;

    /// <summary>The largest input codepoint added since <see cref="Clear"/> (see <see cref="AddText"/>).
    /// The shaper skips canonical mark reordering/merging when this is below U+0300 (no marks live
    /// below it), so a pure Basic-Latin run pays for neither pass.</summary>
    internal uint MaxCodepoint => _maxCodepoint;

    /// <summary>Whether any GPOS mark or cursive attachment was recorded this pass — lets the
    /// positioning-finish pass skip chain resolution when nothing attached.</summary>
    internal bool HasAttachments => _hasAttachments;

    /// <summary>Whether any character of the run draws nothing.</summary>
    internal bool HasInvisible => _hasInvisible;

    /// <summary>Run direction. Set before shaping; RTL runs are reversed into visual
    /// order by <see cref="Shaper.Shape"/> (mirroring arrives with the H4 shapers).</summary>
    public ShapeDirection Direction { get; set; } = ShapeDirection.LeftToRight;

    /// <summary>Glyph ids after shaping (Unicode codepoints before — see class remarks).</summary>
    public ReadOnlySpan<uint> GlyphIds => _glyphs.AsSpan(0, _length);

    /// <summary>UTF-16 cluster offsets into the source text (see class remarks).</summary>
    public ReadOnlySpan<int> Clusters => _clusters.AsSpan(0, _length);

    /// <summary>X-advance adjustments in font units, relative to each glyph's hmtx advance.</summary>
    public ReadOnlySpan<int> XAdvanceDeltas => _advDeltas.AsSpan(0, _length);

    /// <summary>X placement offsets in font units.</summary>
    public ReadOnlySpan<int> XOffsets => _xOffsets.AsSpan(0, _length);

    /// <summary>Y placement offsets in font units (positive = up).</summary>
    public ReadOnlySpan<int> YOffsets => _yOffsets.AsSpan(0, _length);

    // Mutable views for the shaper/appliers (same assembly).
    internal Slots<uint> GlyphsMutable => new(_glyphs.AsSpan(0, _length + _gapLength), _gapStart, _gapLength);
    internal Span<int> ClustersMutable => _clusters.AsSpan(0, _length);
    internal Slots<ushort> MasksMutable => new(_masks.AsSpan(0, _length + _gapLength), _gapStart, _gapLength);
    internal Slots<byte> ClassesMutable => new(_classes.AsSpan(0, _length + _gapLength), _gapStart, _gapLength);
    private Slots<InvisibleKind> InvisibleMutable => new(_invisible.AsSpan(0, _length + _gapLength), _gapStart, _gapLength);
    internal Span<int> AdvDeltasMutable => _advDeltas.AsSpan(0, _length);
    internal Span<int> XOffsetsMutable => _xOffsets.AsSpan(0, _length);
    internal Span<int> YOffsetsMutable => _yOffsets.AsSpan(0, _length);
    internal Span<int> AttachChainMutable => _attachChain.AsSpan(0, _length);
    internal Span<byte> AttachTypeMutable => _attachType.AsSpan(0, _length);

    /// <summary>Reset to an empty buffer (keeps capacity). Direction is preserved.</summary>
    public void Clear()
    {
        _length = 0;
        _gapLength = 0;
        _maxCodepoint = 0;
        _hasAttachments = false;
        _hasInvisible = false;
        _found?.Clear();
    }

    /// <summary>
    /// Set how much work a font can ask for, from the length of the text. Run it before the first lookup.
    /// </summary>
    internal void StartLimits()
    {
        if (!_sharesLimits)
        {
            SetLimits(_length);
        }
    }

    /// <summary>
    /// Set how much work a font can ask for in all the runs of one text together. Otherwise each run could use the
    /// smallest limit again, however short it is. Use a new buffer for each text.
    /// </summary>
    /// <param name="length">The length of the whole text.</param>
    internal void ShareLimits(int length)
    {
        SetLimits(length);
        _sharesLimits = true;
    }

    private void SetLimits(int length)
    {
        _newGlyphsLeft = Limit(length, MaxNewGlyphsPerCharacter);
        _nestedLookupsLeft = Limit(length, MaxNestedLookupsPerCharacter);
        _comparisonsLeft = Limit(length, MaxComparisonsPerCharacter);
    }

    /// <summary>
    /// Count one lookup that another lookup runs. Nesting multiplies them, so a limit on its depth is not enough.
    /// </summary>
    internal void CountNestedLookup()
    {
        if (_nestedLookupsLeft-- == 0)
        {
            throw FontError.TooLarge("The font runs too many nested lookups for this text.");
        }
    }

    /// <summary>
    /// Count the glyphs that a lookup looks at beside its own. A rule can be as long as the text, and a font can have
    /// many of them, so the work could otherwise grow with the square of the length.
    /// </summary>
    internal void CountComparisons(int count)
    {
        _comparisonsLeft -= count;
        if (_comparisonsLeft < 0)
        {
            throw FontError.TooLarge("The font compares too many glyphs for this text.");
        }
    }

    private static int Limit(int length, int perCharacter)
        => (int)Math.Clamp((long)length * perCharacter, MinLimit, int.MaxValue);

    /// <summary>
    /// Append one run of text as unshaped codepoints. Ill-formed UTF-16 yields U+FFFD
    /// (the <see cref="MemoryExtensions.EnumerateRunes(ReadOnlySpan{char})"/> convention —
    /// the same the pre-seam renderers used). <paramref name="clusterOffset"/> biases the
    /// recorded cluster values: pass the run's start offset within the full line so
    /// clusters index the line, not the run.
    /// </summary>
    public void AddText(ReadOnlySpan<char> text, int clusterOffset = 0)
    {
        var cluster = clusterOffset;
        foreach (var rune in text.EnumerateRunes())
        {
            Add((uint)rune.Value, cluster);
            cluster += rune.Utf16SequenceLength;
        }
    }

    /// <summary>
    /// Append one unshaped codepoint, with the start of its cluster in the source text.
    /// </summary>
    internal void Add(uint codepoint, int cluster)
    {
        EnsureCapacity(_length + 1);
        _glyphs[_length] = codepoint;
        if (codepoint > _maxCodepoint)
        {
            _maxCodepoint = codepoint;
        }

        _clusters[_length] = cluster;
        _masks[_length] = ushort.MaxValue; // all features apply until a shaper assigns per-glyph masks (H4)
        _classes[_length] = 0;
        _advDeltas[_length] = 0;
        _xOffsets[_length] = 0;
        _yOffsets[_length] = 0;
        _attachChain[_length] = 0;
        _attachType[_length] = 0;
        _length++;
    }

    /// <summary>Replace the glyph id at <paramref name="index"/> in place (GSUB single substitution).
    /// Without a class, the new glyph keeps that of the old one.</summary>
    internal void Substitute(int index, uint glyphId, GlyphClass? glyphClass)
    {
        GlyphsMutable[index] = glyphId;
        MoveFound(index, index, 0);
        if (_hasInvisible)
        {
            InvisibleMutable[index] = InvisibleKind.None;
        }

        if (glyphClass is { } known)
        {
            ClassesMutable[index] = (byte)known;
        }
    }

    /// <summary>Add positioning deltas (font units) to the glyph at <paramref name="index"/> (GPOS).</summary>
    internal void AddPosition(int index, int xAdvance, int xOffset, int yOffset)
    {
        _advDeltas[index] += xAdvance;
        _xOffsets[index] += xOffset;
        _yOffsets[index] += yOffset;
    }

    /// <summary>
    /// Record a GPOS mark attachment (types 4/5/6): the mark at <paramref name="markIndex"/>
    /// is anchored to the glyph at <paramref name="parentIndex"/> with the raw
    /// (base-anchor − mark-anchor) placement. Offsets are <em>set</em> (not accumulated),
    /// mirroring HarfBuzz's <c>mark_array.apply</c> which overwrites the mark's position.
    /// The final on-line offset is computed later by <see cref="Shaper"/>'s propagation
    /// pass, which folds in the parent's offset and the advances between them.
    /// </summary>
    internal void AttachMark(int markIndex, int parentIndex, int xOffset, int yOffset)
    {
        _xOffsets[markIndex] = xOffset;
        _yOffsets[markIndex] = yOffset;
        _attachChain[markIndex] = parentIndex - markIndex;
        _attachType[markIndex] = (byte)AttachType.Mark;
        _hasAttachments = true;
    }

    /// <summary>Record that the character of a glyph draws nothing. Run it before the first lookup.</summary>
    internal void SetInvisible(int index, InvisibleKind kind)
    {
        if (!_hasInvisible)
        {
            _hasInvisible = true;
            _invisible = new InvisibleKind[_glyphs.Length];
        }

        InvisibleMutable[index] = kind;
    }

    /// <summary>Whether a glyph still stands for a character that draws nothing, because no rule replaced it.</summary>
    internal bool IsInvisible(int index) => _hasInvisible && InvisibleMutable[index] != InvisibleKind.None;

    /// <summary>Set how the next lookup treats the invisible characters.</summary>
    /// <param name="isPositioning">Whether the lookup moves glyphs, and does not replace them.</param>
    /// <param name="seesJoiners">Whether a zero-width joiner counts as a glyph for its feature.</param>
    internal void StartLookup(bool isPositioning, bool seesJoiners)
    {
        _isPositioning = isPositioning;
        _seesJoiners = seesJoiners;
        _nextVisible = null;
        _previousVisible = null;
        _found?.Clear();
    }

    /// <summary>
    /// Get the nearest visible glyph before or after another, if the last search in that direction passed over this one.
    /// If not, <paramref name="found"/> is <paramref name="from"/>. Positioning changes no glyph, so the answer holds until
    /// <see cref="StartLookup"/>.
    /// </summary>
    internal bool TryGetVisible(bool backward, int from, LookupFlags flags, int markFilteringSet, out int found)
    {
        found = from;
        if ((backward ? _previousVisible : _nextVisible) is not { } last || last.Flags != flags
            || last.MarkFilteringSet != markFilteringSet || !Passed(backward, last.From, last.Found, from))
        {
            return false;
        }

        found = last.Found;
        return true;
    }

    /// <summary>Keep the result of a search for <see cref="TryGetVisible"/>.</summary>
    internal void SetVisible(bool backward, int from, LookupFlags flags, int markFilteringSet, int found)
    {
        if (backward)
        {
            _previousVisible = (from, flags, markFilteringSet, found);
        }
        else
        {
            _nextVisible = (from, flags, markFilteringSet, found);
        }
    }

    /// <summary>
    /// Get where a search stops, or -1 at the end of the run, if the last one for the same value passed over this glyph.
    /// If not, <paramref name="found"/> is <paramref name="from"/>.
    /// </summary>
    internal bool TryGetFound(Search search, int from, out int found)
    {
        found = from;
        if (_found is null || !_found.TryGetValue(search, out var last) || !last.IsKnown
            || !Passed(search.Backward, last.From, last.Found, from))
        {
            return false;
        }

        found = last.Found;
        return true;
    }

    /// <summary>Keep the result of a search for <see cref="TryGetFound"/>.</summary>
    internal void SetFound(Search search, int from, int found)
    {
        _found ??= [];
        if (!_found.TryGetValue(search, out var stop))
        {
            _found.Add(search, stop = new());
        }

        (stop.IsKnown, stop.From, stop.Found) = (true, from, found);
    }

    // Whether a search that started at a slot and stopped at another, or at the end of the run, passed over a third one.
    // It would then have the same result from there.
    private static bool Passed(bool backward, int from, int found, int slot)
        => backward ? slot <= from && slot > found : slot >= from && (found < 0 || slot < found);

    /// <summary>
    /// Follow a change of glyphs. A rule can change each glyph of a long run in turn, so keep a search that did not look at
    /// the changed slots.
    /// </summary>
    /// <param name="first">The first slot that changes.</param>
    /// <param name="last">The last one.</param>
    /// <param name="delta">The change in the number of slots.</param>
    private void MoveFound(int first, int last, int delta)
    {
        if (_found is null)
        {
            return;
        }

        foreach (var (search, stop) in _found)
        {
            // A search does not look at the slot that it starts from, only at the ones after it, or before it if backward.
            var isBefore = search.Backward ? stop.From <= first : stop.Found >= 0 && stop.Found < first;
            if (isBefore)
            {
                continue;
            }

            stop.IsKnown &= search.Backward ? stop.Found > last : stop.From >= last;
            stop.From += delta;
            stop.Found += stop.Found < 0 ? 0 : delta;
        }
    }

    /// <summary>
    /// Whether the lookup that runs now can pass over a glyph that its rule does not name, because the glyph is
    /// invisible. HarfBuzz has the same rules, in <c>matcher_t::may_skip</c>.
    /// </summary>
    /// <param name="index">The slot of the glyph.</param>
    /// <param name="inContext">Whether the rule compares the glyph before or after the ones that it changes.</param>
    internal bool CanPass(int index, bool inContext)
        => _hasInvisible && InvisibleMutable[index] switch
        {
            InvisibleKind.None => false,
            InvisibleKind.NonJoiner => _isPositioning || inContext,
            InvisibleKind.Joiner => inContext || !_seesJoiners,
            InvisibleKind.Seen => _isPositioning,
            _ => true,
        };

    /// <summary>
    /// Put an empty glyph in place of each character that draws nothing, or remove it if the font has no empty glyph.
    /// </summary>
    /// <param name="blank">The empty glyph, or 0.</param>
    /// <param name="advance">Its width, which the change in the advance takes away again.</param>
    internal void HideInvisible(uint blank, int advance)
    {
        var write = 0;
        for (var read = 0; read < _length; read++)
        {
            if (_invisible[read] != InvisibleKind.None)
            {
                if (blank == 0)
                {
                    continue;
                }

                _glyphs[read] = blank;
                _advDeltas[read] = -advance;
            }

            if (write != read)
            {
                CopySlot(read, write);
            }

            write++;
        }

        _length = write;
    }

    /// <summary>
    /// Find, for each glyph, the last glyph before it that is not a mark and that the next lookup cannot pass. Run it
    /// after the last substitution and <see cref="StartLookup"/>.
    /// </summary>
    internal void FindBases()
    {
        if (_bases.Length < _length)
        {
            _bases = new int[_glyphs.Length];
        }

        var last = -1;
        for (var i = 0; i < _length; i++)
        {
            _bases[i] = last;
            if ((GlyphClass)_classes[i] != GlyphClass.Mark && !CanPass(i, inContext: false))
            {
                last = i;
            }
        }
    }

    /// <summary>
    /// The last glyph before <paramref name="index"/> that is not a mark, or −1 if none, from <see cref="FindBases"/>.
    /// </summary>
    internal int PreviousUnmarked(int index) => _bases[index];

    /// <summary>
    /// Record a GPOS cursive attachment (type 3): <paramref name="childIndex"/> connects to
    /// <paramref name="parentIndex"/> so their entry/exit anchors align on the cross-stream
    /// (y) axis. The main-stream (advance) adjustment is applied in place by the caller; only
    /// the y-offset chains, so the finish pass inherits the parent's y without subtracting
    /// advances.
    /// </summary>
    internal void AttachCursive(int childIndex, int parentIndex, int yOffset)
    {
        _yOffsets[childIndex] = yOffset;
        _attachChain[childIndex] = parentIndex - childIndex;
        _attachType[childIndex] = (byte)AttachType.Cursive;
        _hasAttachments = true;
    }

    /// <summary>Set the GDEF glyph class at <paramref name="index"/> (used when a substitution
    /// changes what a slot holds — the new glyph's class is re-derived from GDEF).</summary>
    internal void SetClass(int index, GlyphClass glyphClass) => ClassesMutable[index] = (byte)glyphClass;

    /// <summary>
    /// Replace the single glyph at <paramref name="index"/> with the <paramref name="glyphs"/>
    /// sequence (GSUB type 2, multiple substitution). All output slots inherit the replaced
    /// glyph's cluster and feature mask; positions reset to zero and classes are taken from
    /// <paramref name="classes"/> (GDEF-derived by the caller). An empty sequence deletes the
    /// slot (some fonts spell "remove this glyph" as a zero-length MultipleSubst).
    /// </summary>
    internal void ReplaceWithSequence(int index, ReadOnlySpan<uint> glyphs, ReadOnlySpan<byte> classes)
    {
        var n = glyphs.Length;
        var delta = n - 1;
        if (delta > 0)
        {
            // A later lookup can remove these glyphs, but the work was done.
            _newGlyphsLeft -= delta;
            if (_newGlyphsLeft < 0)
            {
                throw FontError.TooLarge("The font makes too many glyphs from this text.");
            }
        }

        MoveFound(index, index, delta);

        // With the gap right after the slot, the sequence can grow into it.
        MoveGap(index + 1);
        if (delta > _gapLength)
        {
            GrowGap(delta);
        }

        var cluster = _clusters[index];
        var mask = _masks[index];
        for (var t = 0; t < n; t++)
        {
            var at = index + t;
            _glyphs[at] = glyphs[t];
            _clusters[at] = cluster;
            _masks[at] = mask;
            _classes[at] = classes[t];
            if (_hasInvisible)
            {
                _invisible[at] = InvisibleKind.None;
            }

            _advDeltas[at] = 0;
            _xOffsets[at] = 0;
            _yOffsets[at] = 0;
            _attachChain[at] = 0;
            _attachType[at] = 0;
        }
        _gapStart += delta;
        _gapLength -= delta;
        _length += delta;
    }

    /// <summary>Remove the slots for which a test holds, and keep the order of the rest. Run it before the first lookup.</summary>
    internal void RemoveSlots(ReadOnlySpan<bool> removed)
    {
        var write = 0;
        for (var read = 0; read < _length; read++)
        {
            if (removed[read])
            {
                continue;
            }

            if (write != read)
            {
                CopySlot(read, write);
            }

            write++;
        }

        _length = write;
    }

    /// <summary>Swap two slots and all their parallel data (canonical mark reordering).</summary>
    internal void SwapSlots(int a, int b)
    {
        if (a == b)
        {
            return;
        }

        (_glyphs[a], _glyphs[b]) = (_glyphs[b], _glyphs[a]);
        (_clusters[a], _clusters[b]) = (_clusters[b], _clusters[a]);
        (_masks[a], _masks[b]) = (_masks[b], _masks[a]);
        (_classes[a], _classes[b]) = (_classes[b], _classes[a]);
        if (_hasInvisible)
        {
            (_invisible[a], _invisible[b]) = (_invisible[b], _invisible[a]);
        }

        (_advDeltas[a], _advDeltas[b]) = (_advDeltas[b], _advDeltas[a]);
        (_xOffsets[a], _xOffsets[b]) = (_xOffsets[b], _xOffsets[a]);
        (_yOffsets[a], _yOffsets[b]) = (_yOffsets[b], _yOffsets[a]);
        (_attachChain[a], _attachChain[b]) = (_attachChain[b], _attachChain[a]);
        (_attachType[a], _attachType[b]) = (_attachType[b], _attachType[a]);
    }

    /// <summary>
    /// Form a ligature (GSUB type 4). <paramref name="componentIndices"/> are the ascending
    /// buffer positions of the matched components (found skip-aware, so possibly
    /// non-contiguous); <paramref name="componentIndices"/>[0] receives the ligature glyph and
    /// the remaining component slots are removed. Glyphs <em>between</em> components that were
    /// skipped (marks) are preserved, shifting left to close the gaps. Clusters across the whole
    /// span [first..last] merge to their minimum — the HarfBuzz cluster-level-0 rule A4's caret
    /// mapping expects. The rest of the last cluster, such as a mark on the last component, merges too.
    /// Without a class from the font, a glyph joined only with marks keeps its class, so that joined marks stay a mark.
    /// </summary>
    internal void Ligate(ReadOnlySpan<int> componentIndices, uint ligatureGlyph, GlyphClass? glyphClass)
    {
        var first = componentIndices[0];
        var last = componentIndices[^1];
        MoveFound(first, last, 1 - componentIndices.Length);
        MoveGap(last + 1);

        // Merge clusters to the minimum over the whole covered span (components + intervening marks).
        var minCluster = _clusters[first];
        for (var k = first + 1; k <= last; k++)
        {
            if (_clusters[k] < minCluster)
            {
                minCluster = _clusters[k];
            }
        }

        var lastCluster = _clusters[last];
        if (lastCluster != minCluster)
        {
            for (var k = _gapStart + _gapLength; k < _length + _gapLength && _clusters[k] == lastCluster; k++)
            {
                _clusters[k] = minCluster;
            }
        }

        var joinsOnlyMarks = true;
        foreach (var component in componentIndices[1..])
        {
            joinsOnlyMarks &= (GlyphClass)_classes[component] == GlyphClass.Mark;
        }

        _glyphs[first] = ligatureGlyph;
        if (_hasInvisible)
        {
            _invisible[first] = InvisibleKind.None;
        }

        _classes[first] = (byte)(glyphClass ?? (joinsOnlyMarks ? (GlyphClass)_classes[first] : GlyphClass.Ligature));
        for (var k = first; k <= last; k++)
        {
            _clusters[k] = minCluster;
        }

        // Compact out the non-first component slots, keeping everything else (marks).
        // componentIndices is ascending; walk source positions, dropping components 1..n-1.
        var write = first + 1;
        var ci = 1; // next component to drop
        for (var read = first + 1; read <= last; read++)
        {
            if (ci < componentIndices.Length && read == componentIndices[ci])
            {
                ci++; // drop this component slot
                continue;
            }
            if (write != read)
            {
                CopySlot(read, write);
            }

            write++;
        }

        var removed = _gapStart - write;
        _gapStart = write;
        _gapLength += removed;
        _length -= removed;
    }

    private void CopySlot(int from, int to)
    {
        _glyphs[to] = _glyphs[from];
        _clusters[to] = _clusters[from];
        _masks[to] = _masks[from];
        _classes[to] = _classes[from];
        if (_hasInvisible)
        {
            _invisible[to] = _invisible[from];
        }

        _advDeltas[to] = _advDeltas[from];
        _xOffsets[to] = _xOffsets[from];
        _yOffsets[to] = _yOffsets[from];
        _attachChain[to] = _attachChain[from];
        _attachType[to] = _attachType[from];
    }

    /// <summary>Reverse the run in place (logical → visual order for RTL). All parallel arrays reverse together.</summary>
    internal void Reverse()
    {
        Array.Reverse(_glyphs, 0, _length);
        Array.Reverse(_clusters, 0, _length);
        Array.Reverse(_masks, 0, _length);
        Array.Reverse(_classes, 0, _length);
        if (_hasInvisible)
        {
            Array.Reverse(_invisible, 0, _length);
        }

        Array.Reverse(_advDeltas, 0, _length);
        Array.Reverse(_xOffsets, 0, _length);
        Array.Reverse(_yOffsets, 0, _length);
        Array.Reverse(_attachChain, 0, _length);
        Array.Reverse(_attachType, 0, _length);
    }

    /// <summary>Move the slots together again. Everything but the substitutions needs them so.</summary>
    internal void CloseGap()
    {
        MoveGap(_length);
        _gapLength = 0;
    }

    private void MoveGap(int start)
    {
        if (start < _gapStart)
        {
            CopySlots(start, start + _gapLength, _gapStart - start);
        }
        else
        {
            CopySlots(_gapStart + _gapLength, _gapStart, start - _gapStart);
        }

        _gapStart = start;
    }

    // Gives the gap all the free capacity, so that it seldom has to grow again.
    private void GrowGap(int needed)
    {
        EnsureCapacity(_length + needed);
        var length = _glyphs.Length - _length;
        CopySlots(_gapStart + _gapLength, _gapStart + length, _length - _gapStart);
        _gapLength = length;
    }

    private void CopySlots(int from, int to, int count)
    {
        if (from == to || count == 0)
        {
            return;
        }

        Array.Copy(_glyphs, from, _glyphs, to, count);
        Array.Copy(_clusters, from, _clusters, to, count);
        Array.Copy(_masks, from, _masks, to, count);
        Array.Copy(_classes, from, _classes, to, count);
        if (_hasInvisible)
        {
            Array.Copy(_invisible, from, _invisible, to, count);
        }

        Array.Copy(_advDeltas, from, _advDeltas, to, count);
        Array.Copy(_xOffsets, from, _xOffsets, to, count);
        Array.Copy(_yOffsets, from, _yOffsets, to, count);
        Array.Copy(_attachChain, from, _attachChain, to, count);
        Array.Copy(_attachType, from, _attachType, to, count);
    }

    private void EnsureCapacity(int needed)
    {
        if (needed <= _glyphs.Length)
        {
            return;
        }

        var newSize = Math.Max(needed, _glyphs.Length * 2);
        Array.Resize(ref _glyphs, newSize);
        Array.Resize(ref _clusters, newSize);
        Array.Resize(ref _masks, newSize);
        Array.Resize(ref _classes, newSize);
        if (_hasInvisible)
        {
            Array.Resize(ref _invisible, newSize);
        }

        Array.Resize(ref _advDeltas, newSize);
        Array.Resize(ref _xOffsets, newSize);
        Array.Resize(ref _yOffsets, newSize);
        Array.Resize(ref _attachChain, newSize);
        Array.Resize(ref _attachType, newSize);
    }

    /// <summary>What a rule looks for past invisible glyphs: a value that one subtable gives a meaning.</summary>
    internal readonly record struct Search(
        Lookup? Lookup, int Subtable, int ClassOffset, ushort Value, bool InContext, bool Backward);

    /// <summary>Where a search started and where it stopped, or -1 if it reached the end of the run.</summary>
    private sealed class Stop
    {
        public bool IsKnown { get; set; }

        public int From { get; set; }

        public int Found { get; set; }
    }

    /// <summary>One array of the run, read past the gap.</summary>
    internal readonly ref struct Slots<T>(Span<T> slots, int gapStart, int gapLength)
    {
        private readonly Span<T> _slots = slots;

        public int Length => _slots.Length - gapLength;

        public ref T this[int index] => ref _slots[index < gapStart ? index : index + gapLength];
    }
}
