// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.Planning;

/// <summary>
/// The lookups to run for one script, language and choice of features. It is immutable, so that threads can share it.
/// </summary>
/// <param name="script">The OpenType script tag, which selects the shaper.</param>
/// <param name="substitutionLookups">The GSUB lookups, in the order to run them.</param>
/// <param name="positioningLookups">The GPOS lookups, in the order to run them.</param>
/// <param name="glyphFeatureMasks">
/// The mask bit of each GSUB feature that applies to chosen glyphs, such as the Arabic positional forms. Give each feature
/// a bit of its own. Leave out a feature that the font lacks.
/// </param>
internal sealed class ShapePlan(
    Tag script,
    ImmutableArray<ShapePlan.PlannedLookup> substitutionLookups,
    ImmutableArray<ShapePlan.PlannedLookup> positioningLookups,
    IEnumerable<KeyValuePair<Tag, ushort>> glyphFeatureMasks)
{
    private readonly FrozenDictionary<Tag, ushort> _glyphFeatureMasks = glyphFeatureMasks.ToFrozenDictionary();

    /// <summary>
    /// Gets the OpenType script tag, which selects the shaper.
    /// </summary>
    public Tag Script { get; } = script;

    /// <summary>
    /// Gets the GSUB lookups, in the order to run them.
    /// </summary>
    public ImmutableArray<PlannedLookup> SubstitutionLookups { get; } = substitutionLookups;

    /// <summary>
    /// Gets the GPOS lookups, in the order to run them.
    /// </summary>
    public ImmutableArray<PlannedLookup> PositioningLookups { get; } = positioningLookups;

    /// <summary>
    /// Gets the mask bit of a GSUB feature that applies to chosen glyphs, or 0 if this plan has no bit for it.
    /// </summary>
    public ushort GsubFeatureMask(Tag feature)
    {
        return _glyphFeatureMasks.GetValueOrDefault(feature);
    }

    /// <summary>
    /// One lookup to run. It starts only at a glyph whose mask shares a bit with <paramref name="Mask"/>.
    /// </summary>
    /// <param name="LookupIndex">The position of the lookup in the table's lookup list.</param>
    /// <param name="Mask">The bits of the features that ask for this lookup.</param>
    /// <param name="SeesJoiners">
    /// Whether a zero-width joiner counts as a glyph, as <see cref="ShaperBase.JoinerFeatures"/> says. If not, the lookup
    /// passes over one that its rule does not name.
    /// </param>
    internal readonly record struct PlannedLookup(ushort LookupIndex, ushort Mask, bool SeesJoiners = false);
}
