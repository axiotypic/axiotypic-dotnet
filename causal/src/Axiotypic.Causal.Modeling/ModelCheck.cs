// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>A pre-fit check of one bound specification against an adjustment question or a local mechanism.</summary>
/// <remarks>The report retains the immutable specification and graph. All returned lists are read-only.</remarks>
public sealed class ModelCheck : IContentSource
{
    internal ModelCheck(Dag graph, DagVariable response, RegressionSpec specification,
        TotalEffectQuestion? question, MechanismMode? mode, IReadOnlyList<DagVariable>? declaredAdjustment,
        IReadOnlyList<ModelSource> mapping, IReadOnlyList<DagVariable> inputs,
        IReadOnlyList<ModelDiagnostic> diagnostics, AdjustmentFormula? formula)
    {
        Graph = graph;
        Response = response;
        Specification = specification;
        Question = question;
        Mode = mode;
        DeclaredAdjustment = declaredAdjustment;
        Mapping = mapping;
        Inputs = inputs;
        Diagnostics = diagnostics;
        Result = diagnostics.Any(d => d.Severity == ModelSeverity.Failure) ? ModelResult.Fail
            : diagnostics.Any(d => d.Severity == ModelSeverity.Unverified) ? ModelResult.Unverified
            : ModelResult.Pass;
        Formula = Passed ? formula : null;
    }

    /// <summary>Gets the graph used by this check.</summary>
    public Dag Graph { get; }

    /// <summary>Gets the expected response variable.</summary>
    public DagVariable Response { get; }

    /// <summary>Gets the checked specification with its family, link, source encodings and observations.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets the total effect question, or null for a mechanism check.</summary>
    public TotalEffectQuestion? Question { get; }

    /// <summary>Gets the parent coverage rule, or null for an outcome check.</summary>
    public MechanismMode? Mode { get; }

    /// <summary>Gets the explicitly requested set, or null when none was supplied.</summary>
    public IReadOnlyList<DagVariable>? DeclaredAdjustment { get; }

    /// <summary>Gets the source matches, including unresolved names and each varying block.</summary>
    public IReadOnlyList<ModelSource> Mapping { get; }

    /// <summary>Gets the distinct matched inputs in graph order, excluding the response.</summary>
    public IReadOnlyList<DagVariable> Inputs { get; }

    /// <summary>Gets the result. A failure takes precedence over an unverified finding.</summary>
    public ModelResult Result { get; }

    /// <summary>Gets whether all requirements passed, possibly with advisories.</summary>
    public bool Passed => Result == ModelResult.Pass;

    /// <summary>Gets the evidence for the decision, including advisories.</summary>
    public IReadOnlyList<ModelDiagnostic> Diagnostics { get; }

    /// <summary>Gets the adjustment formula only for a passing outcome check. This does not fit a model.</summary>
    public AdjustmentFormula? Formula { get; }

    /// <summary>Gives the verdict and every diagnostic, with a warning for each failure or unverified finding.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var verdict = Result switch
        {
            ModelResult.Pass => "The model passed the check.",
            ModelResult.Fail => "The model failed the check.",
            _ => "The model could not be verified.",
        };
        return RichContent.Create([new ParagraphBlock(verdict), .. Diagnostics.Select(Describe)]);

        CalloutBlock Describe(ModelDiagnostic finding)
        {
            var text = options.Text($"{finding.Severity} ({RichText.Code(finding.Code.ToString())}). {finding.Message}");
            if (finding.Variables.Count > 0)
            {
                text += " Affected " + (finding.Variables.Count == 1 ? "variable " : "variables ")
                    + string.Join(", ", finding.Variables.Select(variable => variable.Id)) + ".";
            }

            if (finding.SourceName is { } name && finding.Code != ModelCode.UnverifiedInput
                && !finding.Variables.Any(variable => variable.Id == name))
            {
                text += $" Source '{name}'.";
            }

            if (finding.Row is int row)
            {
                text += options.Text($" Row {row} (zero-based).");
            }

            return new CalloutBlock(finding.Severity == ModelSeverity.Advisory ? CalloutKind.Note : CalloutKind.Warning, text);
        }
    }

    /// <summary>Writes the verdict and diagnostics as plain text in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>
    /// Returns a new report for an observation that also uses an input outside the specification.
    /// It keeps all findings and adds an unverified diagnostic. The original check is unchanged.
    /// </summary>
    /// <param name="sourceName">The name of the additional input whose sources cannot be checked.</param>
    /// <exception cref="ArgumentException">The name is null or blank.</exception>
    public ModelCheck WithUnverifiedInput(string sourceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        var diagnostic = new ModelDiagnostic(ModelCode.UnverifiedInput,
            $"The sources of '{sourceName}' are unknown. Include its inputs in the formula and check it again.",
            [], ModelSeverity.Unverified, sourceName);
        return new(Graph, Response, Specification, Question, Mode, DeclaredAdjustment, Mapping, Inputs,
            [.. Diagnostics, diagnostic], null);
    }
}
