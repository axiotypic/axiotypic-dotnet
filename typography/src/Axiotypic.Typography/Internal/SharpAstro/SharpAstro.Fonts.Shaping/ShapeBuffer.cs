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

/// <summary>
/// A reusable run for one shaping thread. <see cref="Shaper.Shape"/> replaces code points with glyph IDs
/// and records positioning adjustments in font units. <see cref="XAdvanceDeltas"/> are relative to hmtx
/// advances. <see cref="Clusters"/> hold UTF-16 offsets in the original text.
/// </summary>
internal sealed class ShapeBuffer
{
    private uint[] _glyphs = new uint[64];
    private int[] _clusters = new int[64];
    private ushort[] _masks = new ushort[64];
    private byte[] _classes = new byte[64];
    // A control must survive reordering and substitutions until the font has finished using it.
    private Input[] _inputs = new Input[64];

    internal readonly record struct Input(uint Control, uint Variant);

    // A ligature stores its component count. A mark skipped between its letters stores a one-based
    // component number. The ID keeps that number local to one ligature even if a later rule deletes it.
    private readonly record struct LigaturePart(int Id, int Count = 0, int Component = 0);
    private LigaturePart[]? _ligatures;
    private int _lastLigature;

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
    private int _workLeft = int.MaxValue;
    internal const int MinimumWork = 1_048_576;
    private bool _sharesLimits;

    // Largest input codepoint added since Clear (AddText), and whether any GPOS mark/cursive
    // attachment was recorded — cheap signals that let the shaper skip the canonical-mark passes
    // for sub-U+0300 runs, and the finish pass's chain resolution when nothing attached.
    private uint _maxCodepoint;
    private bool _hasAttachments;

    /// <summary>Number of glyphs currently in the buffer.</summary>
    public int Length => _length;

    /// <summary>The largest input codepoint added since <see cref="Clear"/> (see <see cref="AddText"/>).
    /// The shaper skips canonical mark reordering/merging when this is below U+0300 (no marks live
    /// below it), so a pure Basic-Latin run pays for neither pass.</summary>
    internal uint MaxCodepoint => _maxCodepoint;

    /// <summary>Whether any GPOS mark or cursive attachment was recorded this pass — lets the
    /// positioning-finish pass skip chain resolution when nothing attached.</summary>
    internal bool HasAttachments => _hasAttachments;

    /// <summary>Run direction. Set before shaping; RTL runs are reversed into visual
    /// order by <see cref="Shaper.Shape"/>.</summary>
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
    internal Slots<Input> Inputs => new(_inputs.AsSpan(0, _length + _gapLength), _gapStart, _gapLength);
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
        _lastLigature = 0;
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
        _workLeft = (int)Math.Clamp((long)length * 65_536, MinimumWork, int.MaxValue);
    }

    // All lookups, including ones that miss, spend the same budget across every run in the line.
    internal void Spend(int amount)
    {
        if (amount > _workLeft)
        {
            throw FontError.TooLarge("The font needs too much lookup work for this text.");
        }

        _workLeft -= amount;
    }

    /// <summary>
    /// Count one lookup that another lookup runs. Nesting multiplies them, so a limit on its depth is not enough.
    /// </summary>
    internal void CountNestedLookup()
    {
        Spend(1);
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
        Spend(count);
        _comparisonsLeft -= count;
        if (_comparisonsLeft < 0)
        {
            throw FontError.TooLarge("The font compares too many glyphs for this text.");
        }
    }

    private static int Limit(int length, int perCharacter)
        => (int)Math.Clamp((long)length * perCharacter, MinLimit, int.MaxValue);

    /// <summary>
    /// Append code points for raw shaping. Ill-formed UTF-16 yields U+FFFD.
    /// Pass the run's start in the line as <paramref name="clusterOffset"/> to give clusters line offsets.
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
    internal void Add(uint codepoint, int cluster, Input input = default)
    {
        EnsureCapacity(_length + 1);
        _glyphs[_length] = codepoint;
        if (codepoint > _maxCodepoint)
        {
            _maxCodepoint = codepoint;
        }

        _clusters[_length] = cluster;
        _masks[_length] = ushort.MaxValue; // all features apply until a shaper assigns per-glyph masks
        _classes[_length] = 0;
        _inputs[_length] = input;
        if (_ligatures is not null)
        {
            _ligatures[_length] = default;
        }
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
        if (glyphClass is { } known)
        {
            ClassesMutable[index] = (byte)known;
        }
    }

    /// <summary>Add positioning deltas (font units) to the glyph at <paramref name="index"/> (GPOS).</summary>
    internal void AddPosition(int index, int xAdvance, int xOffset, int yOffset)
    {
        _advDeltas[index] = Position((long)_advDeltas[index] + xAdvance);
        _xOffsets[index] = Position((long)_xOffsets[index] + xOffset);
        _yOffsets[index] = Position((long)_yOffsets[index] + yOffset);
    }

    // A value record contains 16-bit fields. Repeated lookups or long attachment chains can exceed 32 bits.
    internal static int Position(long value)
        => value is >= int.MinValue and <= int.MaxValue ? (int)value
            : throw FontError.TooLarge("The font places a glyph outside the supported range.");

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

    /// <summary>
    /// Find, for each glyph, the last glyph before it that is not a mark. Run it after the last substitution.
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
            if ((GlyphClass)_classes[i] != GlyphClass.Mark)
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

        // With the gap right after the slot, the sequence can grow into it.
        MoveGap(index + 1);
        if (delta > _gapLength)
        {
            GrowGap(delta);
        }

        var cluster = _clusters[index];
        var mask = _masks[index];
        var input = _inputs[index];
        var part = _ligatures?[index] ?? default;
        for (var t = 0; t < n; t++)
        {
            var at = index + t;
            _glyphs[at] = glyphs[t];
            _clusters[at] = cluster;
            _masks[at] = mask;
            _classes[at] = classes[t];
            _inputs[at] = input;
            if (_ligatures is not null)
            {
                // Copies of a mark stay on the same component. Splitting a ligature removes its identity.
                _ligatures[at] = n == 1 || (part.Component != 0 && (GlyphClass)classes[t] == GlyphClass.Mark)
                    ? part : default;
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
        (_inputs[a], _inputs[b]) = (_inputs[b], _inputs[a]);
        if (_ligatures is not null)
        {
            (_ligatures[a], _ligatures[b]) = (_ligatures[b], _ligatures[a]);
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
    /// span [first..last] merge to their minimum. The rest of the last cluster, such as a mark on
    /// the last component, merges too.
    /// Without a class from the font, a glyph joined only with marks keeps its class, so that joined marks stay a mark.
    /// </summary>
    internal void Ligate(ReadOnlySpan<int> componentIndices, uint ligatureGlyph, GlyphClass? glyphClass)
    {
        var first = componentIndices[0];
        var last = componentIndices[^1];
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
            // A later ligature can merge this same suffix again.
            for (var k = _gapStart + _gapLength; k < _length + _gapLength && _clusters[k] == lastCluster; k++)
            {
                Spend(1);
                _clusters[k] = minCluster;
            }
        }

        var joinsOnlyMarks = true;
        foreach (var component in componentIndices[1..])
        {
            joinsOnlyMarks &= (GlyphClass)_classes[component] == GlyphClass.Mark;
            if (_inputs[component].Control == 0)
            {
                _inputs[first] = default;
            }
        }

        // Joining marks on a letter, or joining marks to one another, keeps the first slot's association.
        if (!joinsOnlyMarks)
        {
            RecordLigature(componentIndices);
        }

        _glyphs[first] = ligatureGlyph;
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

    // The gap is just after the last component. Count the letters of nested ligatures before
    // compacting the run, while the marks between components still follow their original letters.
    private void RecordLigature(ReadOnlySpan<int> indices)
    {
        // Most runs are short. Allocate just the occupied span and any open gap on the first join.
        var parts = _ligatures ??= new LigaturePart[_length + _gapLength];
        var id = ++_lastLigature;
        var count = 0;
        for (var i = 0; i < indices.Length; i++)
        {
            var at = indices[i];
            var inner = parts[at];
            var before = count;
            // GPOS can address at most 65,535 components.
            count = Math.Min(ushort.MaxValue, count + Math.Max(1, inner.Count));
            if (i + 1 < indices.Length)
            {
                var end = indices[i + 1];
                Spend(end - at - 1);
                for (var k = at + 1; k < end; k++)
                {
                    if ((GlyphClass)_classes[k] == GlyphClass.Mark)
                    {
                        var mark = parts[k];
                        var component = mark.Id == inner.Id && mark.Component != 0
                            ? Math.Min(count, before + mark.Component) : count;
                        parts[k] = new(id, Component: component);
                    }
                }
            }
            else if (inner.Count != 0)
            {
                // If the last input was itself a ligature, its attached marks are beyond the gap.
                // Repeated joins can visit these marks many times, so charge each visit.
                for (var k = _gapStart + _gapLength; k < _length + _gapLength && parts[k].Id == inner.Id; k++)
                {
                    Spend(1);
                    parts[k] = new(id, Component: Math.Min(count, before + parts[k].Component));
                }
            }
        }

        parts[indices[0]] = new(id, Count: count);
    }

    /// <summary>Whether two marks may combine or stack, including during substitution while the gap is open.</summary>
    internal bool OnSameComponent(int first, int second)
    {
        if (_ligatures is null)
        {
            return true;
        }

        var parts = new Slots<LigaturePart>(_ligatures, _gapStart, _gapLength);
        return parts[first] == parts[second];
    }

    /// <summary>The one-based component after substitution, or zero for a mark with no recorded association.</summary>
    internal int LigatureComponent(int ligature, int mark)
        => _ligatures is { } parts && parts[ligature].Count != 0 && parts[ligature].Id == parts[mark].Id
            ? parts[mark].Component : 0;

    private void CopySlot(int from, int to)
    {
        _glyphs[to] = _glyphs[from];
        _clusters[to] = _clusters[from];
        _masks[to] = _masks[from];
        _classes[to] = _classes[from];
        _inputs[to] = _inputs[from];
        if (_ligatures is not null)
        {
            _ligatures[to] = _ligatures[from];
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
        Array.Reverse(_inputs, 0, _length);
        if (_ligatures is not null)
        {
            Array.Reverse(_ligatures, 0, _length);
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

    // Give the gap all the free capacity shared by the slot arrays.
    private void GrowGap(int needed)
    {
        EnsureCapacity(_length + needed);
        var length = (_ligatures?.Length ?? _glyphs.Length) - _length;
        CopySlots(_gapStart + _gapLength, _gapStart + length, _length - _gapStart);
        _gapLength = length;
    }

    private void CopySlots(int from, int to, int count)
    {
        if (from == to || count == 0)
        {
            return;
        }

        // Nested actions can move the gap back and forth across the same skipped marks.
        Spend(count);
        Array.Copy(_glyphs, from, _glyphs, to, count);
        Array.Copy(_clusters, from, _clusters, to, count);
        Array.Copy(_masks, from, _masks, to, count);
        Array.Copy(_classes, from, _classes, to, count);
        Array.Copy(_inputs, from, _inputs, to, count);
        if (_ligatures is not null)
        {
            Array.Copy(_ligatures, from, _ligatures, to, count);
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
            if (_ligatures is not null && needed > _ligatures.Length)
            {
                Array.Resize(ref _ligatures, _glyphs.Length);
            }

            return;
        }

        var newSize = Math.Max(needed, _glyphs.Length * 2);
        Array.Resize(ref _glyphs, newSize);
        Array.Resize(ref _clusters, newSize);
        Array.Resize(ref _masks, newSize);
        Array.Resize(ref _classes, newSize);
        Array.Resize(ref _inputs, newSize);
        if (_ligatures is not null)
        {
            Array.Resize(ref _ligatures, newSize);
        }
        Array.Resize(ref _advDeltas, newSize);
        Array.Resize(ref _xOffsets, newSize);
        Array.Resize(ref _yOffsets, newSize);
        Array.Resize(ref _attachChain, newSize);
        Array.Resize(ref _attachType, newSize);
    }

    /// <summary>One array of the run, read past the gap.</summary>
    internal readonly ref struct Slots<T>(Span<T> slots, int gapStart, int gapLength)
    {
        private readonly Span<T> _slots = slots;

        public int Length => _slots.Length - gapLength;

        public ref T this[int index] => ref _slots[index < gapStart ? index : index + gapLength];
    }
}
