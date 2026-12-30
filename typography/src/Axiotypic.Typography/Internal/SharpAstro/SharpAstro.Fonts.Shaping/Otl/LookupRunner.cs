// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/LookupRunner.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Drives lookup application for one layout table (GSUB or GPOS): the spec's outer walk
/// over the run in lookup-index order, plus the nested-lookup recursion that contextual
/// lookups (GSUB 5/6, GPOS 7/8) use to invoke other lookups at matched positions.
/// A face shares one stateless runner per table across runs.
/// </summary>
internal sealed class LookupRunner
{
    // Bound recursion even for a lookup that references itself.
    private const int MaxNestingDepth = 6;

    // GSUB type 8 is Reverse Chaining Contextual Single Substitution — applied back-to-front.
    // (GPOS type 8 is chained context, applied forward like the others.)
    private const ushort GsubReverseChainType = 8;

    private readonly ShapingFont _font;
    private readonly LayoutTable _table;
    private readonly bool _isSubstitution;

    public LookupRunner(ShapingFont font, LayoutTable table, bool isSubstitution)
    {
        _font = font;
        _table = table;
        _isSubstitution = isSubstitution;
    }

    /// <summary>The font whose GDEF/metrics the appliers read.</summary>
    public ShapingFont Font => _font;

    /// <summary>The table whose lookups this runs.</summary>
    public LayoutTable Table => _table;

    /// <summary>Run the planned lookups over the whole buffer, in lookup-index order.</summary>
    public void Run(ImmutableArray<ShapePlan.PlannedLookup> planned, ShapeBuffer buffer)
    {
        if (!_isSubstitution)
        {
            // Positioning changes no glyph or class, so one search for the bases serves every lookup.
            buffer.FindBases();
        }

        foreach (var p in planned)
        {
            var lookup = _table.Lookups[p.LookupIndex];
            if (lookup.Problem is { } problem)
            {
                throw problem.In(Describe(lookup));
            }

            if (lookup.Subtables.Length == 0)
            {
                continue;
            }

            try
            {
                RunAlong(lookup, p.Mask, buffer);
            }
            catch (LayoutException exception)
            {
                throw exception.In(Describe(lookup));
            }
        }

        buffer.CloseGap();
    }

    private void RunAlong(Lookup lookup, ushort mask, ShapeBuffer buffer)
    {
        if (_isSubstitution && lookup.Type == GsubReverseChainType)
        {
            RunReverse(lookup, mask, buffer);
            return;
        }

        // Hoist the (immutable) per-lookup digest into a local — one struct copy per lookup, not
        // per position. The digest check reads the live glyph, so it stays correct as GSUB
        // substitutions rewrite the buffer under the loop.
        var digest = lookup.Digest;
        for (var i = 0; i < buffer.Length;)
        {
            buffer.Spend(1);
            // Digest before Skips: a cheap 3-word membership test that rejects most positions
            // (their glyph isn't in any subtable's coverage), skipping the GDEF class lookup in
            // Skips and the coverage binary search in ApplyLookup for those.
            if ((buffer.MasksMutable[i] & mask) == 0
                || !digest.MayContain(buffer.GlyphsMutable[i])
                || Skips(lookup, buffer, i))
            {
                i++;
                continue;
            }
            if (!ApplyLookup(lookup, buffer, ref i, depth: 0))
            {
                i++;
            }
        }
    }

    // Reverse chaining single subst walks end→start; each match substitutes in place
    // (1→1, no length change), so the index steps down whether or not a match occurred.
    private void RunReverse(Lookup lookup, ushort mask, ShapeBuffer buffer)
    {
        var digest = lookup.Digest;
        for (var i = buffer.Length - 1; i >= 0; i--)
        {
            buffer.Spend(1);
            if ((buffer.MasksMutable[i] & mask) == 0
                || !digest.MayContain(buffer.GlyphsMutable[i])
                || Skips(lookup, buffer, i))
            {
                continue;
            }

            foreach (var subtable in lookup.Subtables)
            {
                buffer.Spend(1);
                if (GsubApplier.ApplyReverseChain(this, lookup, subtable.Span, buffer, i))
                {
                    break;
                }
            }
        }
    }

    /// <summary>Apply a lookup's subtables at position <paramref name="i"/> (first match wins),
    /// advancing <paramref name="i"/> past the output on success. False means no match.</summary>
    /// <exception cref="TypographyException">The lookup is damaged or unsupported.</exception>
    public bool ApplyLookup(Lookup lookup, ShapeBuffer buffer, ref int i, int depth)
    {
        try
        {
            foreach (var subtable in lookup.Subtables)
            {
                buffer.Spend(1);
                if (_isSubstitution
                    ? GsubApplier.Apply(this, lookup, subtable.Span, buffer, ref i, depth)
                    : GposApplier.Apply(this, lookup, subtable.Span, buffer, ref i, depth))
                {
                    return true;
                }
            }
            return false;
        }
        catch (LayoutException problem)
        {
            throw problem.In(Describe(lookup));
        }
    }

    /// <summary>
    /// Apply a contextual lookup's nested action at <paramref name="position"/>. The enclosing
    /// lookup has already checked the feature mask. The nested lookup uses its own flags.
    /// </summary>
    /// <returns>The position after the output, or the original position for a deletion or no match.</returns>
    /// <exception cref="LayoutException">The font has no lookup at the index, or it is damaged or unsupported.</exception>
    /// <exception cref="TypographyException">The font nests or runs more lookups than the limits allow.</exception>
    public int ApplyNested(int lookupIndex, ShapeBuffer buffer, int position, int depth)
    {
        if ((uint)lookupIndex >= (uint)_table.Lookups.Length)
        {
            throw LayoutException.Damaged($"runs lookup {lookupIndex}, which the table does not have");
        }

        var lookup = _table.Lookups[lookupIndex];
        if (lookup.Problem is { } problem)
        {
            throw problem.In(Describe(lookup));
        }

        if (lookup.Subtables.Length == 0 || (uint)position >= (uint)buffer.Length)
        {
            return position;
        }

        if (depth >= MaxNestingDepth)
        {
            throw FontError.TooLarge($"The font nests lookups more than {MaxNestingDepth} deep.");
        }

        buffer.CountNestedLookup();
        // The outer lookup can match a glyph that the nested lookup ignores.
        if (!Skips(lookup, buffer, position))
        {
            ApplyLookup(lookup, buffer, ref position, depth + 1);
        }

        return position;
    }

    private string Describe(Lookup lookup) => $"Lookup {lookup.Index} in table '{_table.Name}'";

    private bool Skips(Lookup lookup, ShapeBuffer buffer, int i)
        => lookup.Flags.SkipsGlyph(_font.Gdef, buffer.GlyphsMutable[i],
            (GlyphClass)buffer.ClassesMutable[i], lookup.MarkFilteringSet);
}
