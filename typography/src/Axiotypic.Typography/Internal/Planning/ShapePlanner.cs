// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.SharpAstro.IO;
using Axiotypic.Typography.Internal.SharpAstro.Otl;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Planning;

/// <summary>Chooses the lookups to run for a script, a language and the features that the caller set.</summary>
/// <remarks>
/// A plan has two stages: every substitution, and then every change of position. Each runs its lookups in the order of
/// the table, and each lookup once, however many features ask for it.
/// </remarks>
internal static class ShapePlanner
{
    // The bit of a feature that applies to every glyph. Each form of an Arabic letter gets another bit.
    private const ushort EveryGlyph = 1;

    // What a caller can change. The others hold a script together, such as 'ccmp' and 'mark', or have more than two
    // values, such as 'salt'.
    private static readonly ImmutableHashSet<Tag> s_choices =
    [
        new("kern"), new("liga"), new("locl"), new("clig"), new("calt"), new("dlig"), new("onum"),
        new("lnum"), new("pnum"), new("tnum"), new("zero"), new("smcp"), new("sups"), new("subs"),
    ];

    /// <summary>Makes the plan for one run.</summary>
    /// <exception cref="TypographyException">
    /// The library does not support the script, the language or a feature, the font lacks a feature that the style turns
    /// on, or a layout table is damaged.
    /// </exception>
    public static ShapePlan Create(ShapingFont font, TextStyle style, ScriptRun run)
    {
        if (!OpenTypeTags.TryGetScript(run.Script, out var script))
        {
            throw new TypographyException(new TextDiagnostic(
                TextDiagnosticCode.UnsupportedScript, $"The library does not lay out the script {run.Script}.", run));
        }

        if (FindProblems(style, run.Source, run.Script, out var language) is { IsEmpty: false } styleProblems)
        {
            throw new TypographyException(styleProblems);
        }

        // A style rejects conflicting choices. Track only the requested tags, even in a font with many features.
        var choices = new Dictionary<Tag, bool>();
        var missing = new HashSet<Tag>();
        foreach (var feature in style.Features)
        {
            var tag = Tag.Parse(feature.Tag);
            choices[tag] = feature.Value == 1;
            if (feature.Value == 1)
            {
                missing.Add(tag);
            }
        }

        var policy = Shaper.SelectShaper(script);
        var forms = new Dictionary<Tag, ushort>();
        var substitutions = PlanStage(font.GsubRunner?.Table, policy.GsubFeatures, policy.PerGlyphFeatures);
        var positions = PlanStage(font.GposRunner?.Table, policy.GposFeatures, []);

        if (missing.Count > 0)
        {
            var problems = ImmutableArray.CreateBuilder<TextDiagnostic>(missing.Count);
            foreach (var feature in style.Features)
            {
                if (missing.Remove(Tag.Parse(feature.Tag)))
                {
                    problems.Add(new(
                        TextDiagnosticCode.UnsupportedFeature,
                        $"The font has no feature '{feature.Tag}' for the script {run.Script} and the language of the style.",
                        run)
                    {
                        Face = style.Face,
                        Feature = feature,
                        FeatureReason = UnsupportedFeatureReason.MissingFromFont,
                    });
                }
            }

            throw new TypographyException(problems.MoveToImmutable());
        }

        return new ShapePlan(script, substitutions, positions, forms);

        ImmutableArray<ShapePlan.PlannedLookup> PlanStage(LayoutTable? table, Tag[] defaults, Tag[] formFeatures)
        {
            var masks = new SortedDictionary<ushort, ushort>();
            table?.VisitFeatures(script, language, (tag, lookups, isRequired) =>
            {
                missing.Remove(tag);

                // The font requires at most one feature for a script and language, and then no choice turns it off. Nor
                // does turning off one feature stop a lookup that another feature also asks for.
                if (!isRequired && !choices.GetValueOrDefault(tag, defaults.Contains(tag)))
                {
                    return;
                }

                var mask = EveryGlyph;
                if (!isRequired && formFeatures.Contains(tag) && !forms.TryGetValue(tag, out mask))
                {
                    mask = (ushort)(EveryGlyph << (forms.Count + 1));
                    forms.Add(tag, mask);
                }

                foreach (var lookup in lookups)
                {
                    if (lookup >= table.Lookups.Length)
                    {
                        throw LayoutException.Damaged($"selects lookup {lookup}, which it does not have").In($"Table '{table.Name}'");
                    }

                    masks[lookup] = (ushort)(masks.GetValueOrDefault(lookup) | mask);
                }
            });
            return [.. masks.Select(lookup => new ShapePlan.PlannedLookup(lookup.Key, lookup.Value))];
        }
    }

    /// <summary>Finds every language or feature that the library does not support, whatever the text and the font.</summary>
    public static ImmutableArray<TextDiagnostic> FindProblems(TextStyle style, SourceRange source)
    {
        return FindProblems(style, source, script: null, out _);
    }

    private static ImmutableArray<TextDiagnostic> FindProblems(
        TextStyle style, SourceRange source, string? script, out Tag? language)
    {
        language = null;
        ImmutableArray<TextDiagnostic>.Builder? problems = null;
        if (style.Language is { } name && !OpenTypeTags.TryGetLanguage(name, out language))
        {
            problems = ImmutableArray.CreateBuilder<TextDiagnostic>();
            problems.Add(new(TextDiagnosticCode.UnsupportedLanguage, $"The library does not know the language '{name}'.", source)
            {
                Script = script,
            });
        }

        if (!style.Features.IsEmpty)
        {
            HashSet<string>? seen = null;
            foreach (var feature in style.Features)
            {
                UnsupportedFeatureReason? reason = !s_choices.Contains(Tag.Parse(feature.Tag))
                    ? UnsupportedFeatureReason.UnsupportedTag
                    : feature.Value > 1
                        ? UnsupportedFeatureReason.UnsupportedValue
                        : null;
                if (reason is not { } failure)
                {
                    continue;
                }

                seen ??= new(StringComparer.Ordinal);
                if (!seen.Add(feature.Tag))
                {
                    continue;
                }

                var message = failure == UnsupportedFeatureReason.UnsupportedValue
                    ? $"The library does not support the value {feature.Value} for feature '{feature.Tag}'."
                    : $"The library does not support feature '{feature.Tag}'.";
                problems ??= ImmutableArray.CreateBuilder<TextDiagnostic>();
                problems.Add(new(TextDiagnosticCode.UnsupportedFeature, message, source)
                {
                    Script = script,
                    Feature = feature,
                    FeatureReason = failure,
                });
            }
        }

        return problems is null ? [] : problems.DrainToImmutable();
    }
}
