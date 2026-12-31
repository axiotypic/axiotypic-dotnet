// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal.Modeling;

/// <summary>Checks of data support and the scope of a comparison, separate from the graph decision.</summary>
public sealed class BindingReport : IContentSource
{
    internal BindingReport(IReadOnlyList<ModelDiagnostic> diagnostics, BindingStatus treatmentSupport)
    {
        Diagnostics = diagnostics;
        TreatmentSupport = treatmentSupport;
        Status = diagnostics.Any(d => d.Severity == ModelSeverity.Failure) ? BindingStatus.Failed
            : diagnostics.Any(d => d.Severity == ModelSeverity.Unverified) ? BindingStatus.Unverified
            : treatmentSupport;
    }

    /// <summary>Gets the reasons the comparison cannot proceed, including any missing input rows.</summary>
    /// <remarks>An empty list does not mean that the data passed. <see cref="Status"/> says whether every check ran.</remarks>
    public IReadOnlyList<ModelDiagnostic> Diagnostics { get; }

    /// <summary>Gets the result of all the data checks. A failure takes precedence over an unverified finding.</summary>
    /// <remarks>
    /// It is <see cref="BindingStatus.NotEvaluated"/> if there are no findings but the check of treatment support did not run.
    /// This happens when no predictor holds the treatment or an endpoint of the question is latent.
    /// <see cref="OutcomeBinding.Report"/> then gives the reason.
    /// </remarks>
    public BindingStatus Status { get; }

    /// <summary>
    /// Gets the result of one check: the data must have exactly two treatment levels, and both must occur for every
    /// combination of baseline inputs.
    /// </summary>
    /// <remarks>
    /// It is <see cref="BindingStatus.NotEvaluated"/> if no predictor holds the treatment, an endpoint is latent, or an earlier
    /// finding, such as a missing value, stopped the check. It is never <see cref="BindingStatus.Unverified"/>.
    /// </remarks>
    public BindingStatus TreatmentSupport { get; }

    /// <summary>
    /// Gets whether every data check ran and found no problems. A plan also requires a passing graph check.
    /// </summary>
    /// <remarks>False does not mean that the data failed. <see cref="Status"/> tells the other cases apart.</remarks>
    public bool Passed => Status == BindingStatus.Passed;

    /// <summary>Gives the verdict, says if treatment support was not checked, and adds a warning for each diagnostic.</summary>
    /// <remarks>It leaves out the graph check, which <see cref="OutcomeBinding.Report"/> describes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string verdict = Status switch
        {
            BindingStatus.Passed => "The data passed the checks.",
            BindingStatus.Failed => "The data failed the checks.",
            BindingStatus.Unverified => "The data could not be verified.",
            _ => "The data checks are incomplete.",
        };
        if (TreatmentSupport == BindingStatus.NotEvaluated)
        {
            verdict += " Treatment support was not checked.";
        }
        else if (Status == BindingStatus.Unverified)
        {
            verdict += " Treatment support passed its check.";
        }

        if (Status == BindingStatus.NotEvaluated)
        {
            verdict += " The graph report gives the reason.";
        }

        return ModelText.Describe(verdict, Diagnostics, options);
    }

    /// <summary>Writes the verdict and diagnostics as plain text in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
