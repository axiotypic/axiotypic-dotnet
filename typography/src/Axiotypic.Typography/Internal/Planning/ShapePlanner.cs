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
    /// <param name="font">The font that the run uses.</param>
    /// <param name="style">The style.</param>
    /// <param name="run">The run.</param>
    /// <param name="needsFeatures">Whether a feature that the style turns on and the font lacks is an error.</param>
    /// <exception cref="TypographyException">
    /// The library does not support the script, the language or a feature, the font lacks a feature that the style turns
    /// on, or a layout table is damaged.
    /// </exception>
    public static ShapePlan Create(ShapingFont font, TextStyle style, ScriptRun run, bool needsFeatures = true)
    {
        if (!OpenTypeTags.TryGetScript(run.Script, out var script))
        {
            throw new TypographyException(new TextDiagnostic(
                TextDiagnosticCode.UnsupportedScript, $"The library does not lay out the script {run.Script}.", run));
        }

        if (FindProblem(style) is { } problem)
        {
            throw new TypographyException(new TextDiagnostic(problem.Code, problem.Message, run));
        }

        Tag? language = null;
        if (style.Language is { } name)
        {
            _ = OpenTypeTags.TryGetLanguage(name, out language);
        }

        var choices = style.Features.DistinctBy(feature => feature.Tag)
            .ToDictionary(feature => Tag.Parse(feature.Tag), feature => feature.Value == 1);
        var policy = Shaper.SelectShaper(script);
        var forms = new Dictionary<Tag, ushort>();
        var present = new HashSet<Tag>();
        var substitutions = PlanStage(font.GsubRunner?.Table, policy.GsubFeatures, policy.PerGlyphFeatures);
        var positions = PlanStage(font.GposRunner?.Table, policy.GposFeatures, []);

        var missing = choices.Where(choice => choice.Value && !present.Contains(choice.Key)).ToArray();
        if (needsFeatures && missing.Length > 0)
        {
            throw new TypographyException(
                [.. missing.Select(choice => new TextDiagnostic(
                    TextDiagnosticCode.UnsupportedFeature,
                    $"The font has no feature '{choice.Key}' for the script {run.Script} and the language of the style.",
                    run))]);
        }

        return new ShapePlan(script, substitutions, positions, forms);

        ImmutableArray<ShapePlan.PlannedLookup> PlanStage(LayoutTable? table, Tag[] defaults, Tag[] formFeatures)
        {
            var masks = new SortedDictionary<ushort, ushort>();
            var joinerLookups = new HashSet<ushort>();
            table?.VisitFeatures(script, language, (tag, lookups, isRequired) =>
            {
                present.Add(tag);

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
                    if (!isRequired && policy.JoinerFeatures.Contains(tag))
                    {
                        joinerLookups.Add(lookup);
                    }
                }
            });
            return [.. masks.Select(lookup => new ShapePlan.PlannedLookup(lookup.Key, lookup.Value, joinerLookups.Contains(lookup.Key)))];
        }
    }

    /// <summary>Finds a language or a feature that the library does not support, whatever the text and the font.</summary>
    public static (TextDiagnosticCode Code, string Message)? FindProblem(TextStyle style)
    {
        if (style.Language is { } language && !OpenTypeTags.TryGetLanguage(language, out _))
        {
            return (TextDiagnosticCode.UnsupportedLanguage, $"The library does not know the language '{language}'.");
        }

        foreach (var feature in style.Features)
        {
            if (!s_choices.Contains(Tag.Parse(feature.Tag)) || feature.Value > 1)
            {
                var what = feature.Value > 1 ? $"the value {feature.Value} for feature" : "feature";
                return (TextDiagnosticCode.UnsupportedFeature, $"The library does not support {what} '{feature.Tag}'.");
            }
        }

        return null;
    }
}
