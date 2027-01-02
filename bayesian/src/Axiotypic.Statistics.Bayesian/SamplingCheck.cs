// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SamplingDiagnostic;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The warnings and missing diagnostics of the retained draws, and whether warm-up was long enough to learn the scales.</summary>
/// <remarks>
/// Read <see cref="Findings"/> for warnings and <see cref="Unavailable"/> for checks
/// that could not run. Even close agreement between chains can miss a region they all
/// failed to visit. Check the precision of the quantity you plan to report as well.
/// <para>
/// A fit with one chain never passes. Its R-hat compares only the two halves of that chain, so nothing shows whether a
/// chain from another start would agree. <see cref="Findings"/> still has every problem that the one chain shows.
/// </para>
/// <para>
/// A fit with fewer than 20 warm-up steps never passes while <see cref="NutsOptions.AdaptMass"/> is on, because the sampler
/// then uses the same scale for every parameter. The check reads no other result of warm-up.
/// </para>
/// </remarks>
/// <example>
/// For a standard normal parameter, symmetry gives a probability of 0.5 above zero.
/// The estimated probability varies with the draws. Its Monte Carlo standard error measures
/// how precisely this run estimates that probability.
/// <code language="csharp">
/// using System;
/// using Axiotypic.Statistics.Bayesian;
///
/// var model = new Model();
/// model.Parameter("x", new Normal(0, 1));
/// var fit = model.Sample(new NutsOptions(42));
/// var check = fit.CheckSampling();
/// var positive = fit["x"].ProbabilityPrecision(x =&gt; x &gt; 0);
/// if (check.Passed &amp;&amp; positive.Failure is null)
///     Console.WriteLine($"{positive.Estimate} (MCSE {positive.MonteCarloStandardError})");
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
///
/// let model = Model()
/// model.Parameter("x", Normal(0., 1.)) |&gt; ignore
/// let fit = model.Sample(NutsOptions 42UL)
/// let check = fit.CheckSampling()
/// let positive = fit["x"].ProbabilityPrecision(fun x -&gt; x &gt; 0.)
/// if check.Passed &amp;&amp; not positive.Failure.HasValue then
///     printfn "%g (MCSE %g)" positive.Estimate positive.MonteCarloStandardError
/// </code>
/// </example>
public sealed class SamplingCheck : IContentSource
{
    private const int MostNames = 5;
    private const string OneChain = "One chain cannot show whether chains from other starts agree. Run at least two, and preferably four.";

    private readonly List<SamplingFinding> _findings = [];
    private readonly List<UnavailableSamplingCheck> _unavailable = [];

    internal SamplingCheck(ParameterDraws fit, SamplingCheckOptions options, ElementDraws? prediction = null,
        SummaryCancellation cancellation = default)
    {
        cancellation.Start(SummaryPhase.Setup);
        Findings = _findings.AsReadOnly();
        Unavailable = _unavailable.AsReadOnly();

        var refusal = fit switch
        {
            { ParticleRows: true } => "Importance selection lost the time order of the draws. Check the fit before resampling.",
            { Importance: not null } => "Importance weights change what the draws represent. Check the original fit before updating.",
            { Sampler: null, Import: null } => "These draws have no record of a sampler run.",
            _ => null,
        };
        if (refusal is not null)
        {
            // These reasons do not concern warm-up. The check of the original fit covers it, unless its number of steps is unknown.
            foreach (var diagnostic in Enum.GetValues<SamplingDiagnostic>().Where(diagnostic => diagnostic != WarmupSteps))
            {
                _unavailable.Add(new(diagnostic, refusal));
            }

            cancellation.Check();
            return;
        }

        if (fit.Sampler is { } sampler)
        {
            // This can cause the other problems, so it comes first. An import has no finding, because its file does not give the steps.
            if (sampler.Options.IsWarmupTooShortForScales)
            {
                _findings.Add(new(WarmupSteps, sampler.Options.Warmup, MassAdaptation.MinimumIterations, null, null));
            }

            CheckChains(sampler, options, cancellation);
        }
        else
        {
            CheckImport(fit.Import!, options, cancellation);
        }

        // Listing the quantities for the first time makes an object for each one.
        cancellation.Check();
        CheckQuantities(fit, options, prediction, cancellation);
        cancellation.Check();
    }

    /// <summary>Gets whether every check ran and found no problem. A pass cannot establish that every region was reached.</summary>
    /// <remarks>
    /// It is false for a fit with one chain, because <see cref="Unavailable"/> then lists R-hat. It is also false if warm-up was too
    /// short to learn the scales, because <see cref="Findings"/> then has <see cref="WarmupSteps"/>.
    /// </remarks>
    public bool Passed => Findings.Count == 0 && Unavailable.Count == 0;

    /// <summary>Gets every diagnostic outside its limit or undefined: the warm-up steps, then each chain, then each quantity.</summary>
    public IReadOnlyList<SamplingFinding> Findings { get; }

    /// <summary>Gets the checks that could not run, or could not cover every parameter or compare chains, and the reason for each.</summary>
    /// <remarks>
    /// <see cref="Findings"/> still has the problems that an incomplete check did find. <see cref="WarmupSteps"/> is never here. The
    /// check of weighted or imported draws says nothing about it.
    /// </remarks>
    public IReadOnlyList<UnavailableSamplingCheck> Unavailable { get; }

    /// <summary>Describes the result, with a warning for each finding and for each check that is missing or incomplete.</summary>
    /// <param name="options">The culture, and the most findings to show.</param>
    /// <returns>A paragraph that says whether the check passed, then the warnings.</returns>
    /// <remarks>
    /// If there are more findings than <see cref="ContentOptions.MaxRows"/>, it shows the first ones and a warning gives the
    /// number of the others. It always names every check in <see cref="Unavailable"/>.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (Passed)
        {
            return RichContent.Create(new ParagraphBlock(
                "Every sampling check ran and found no problem. This does not prove that the sampler reached every region."));
        }

        var shown = Math.Min(Findings.Count, options.MaxRows ?? Findings.Count);
        var hidden = Findings.Count - shown;
        List<RichText> warnings = [.. Findings.Take(shown).Select(finding => finding.Describe(options))];
        if (hidden > 0)
        {
            warnings.Add(options.Text($"{hidden} more {(hidden == 1 ? "problem is" : "problems are")} not shown."));
        }

        warnings.AddRange(Unavailable.Select(missing => (RichText)(
            $"The check of {SamplingFinding.Name(missing.Diagnostic)} {(missing.IsIncomplete ? "is incomplete" : "could not run")}. {missing.Reason}")));
        return RichContent.Create([
            new ParagraphBlock(DescribeResult(options)),
            .. warnings.Select(warning => new CalloutBlock(CalloutKind.Warning, warning)),
        ]);
    }

    private RichText DescribeResult(ContentOptions options)
    {
        var problems = Findings.Count == 0 ? "no problem"
            : options.Text($"{Findings.Count} {(Findings.Count == 1 ? "problem" : "problems")}");
        var result = options.Text($"The sampling check did not pass. It found {problems}");
        var incomplete = Unavailable.Count(missing => missing.IsIncomplete);
        var absent = Unavailable.Count - incomplete;
        if (absent > 0)
        {
            result += options.Text($", {(incomplete == 0 ? "and " : "")}{absent} {(absent == 1 ? "check" : "checks")} could not run");
        }

        if (incomplete > 0)
        {
            result += options.Text($", and {incomplete} {(incomplete == 1 ? "check was" : "checks were")} incomplete");
        }

        return result + ".";
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Throws an exception that describes the result, unless the check passed.</summary>
    /// <remarks>
    /// Use this where a fit that did not pass must stop the work, such as the analysis of one simulated study. The study then counts
    /// as failed.
    /// </remarks>
    /// <exception cref="SamplingCheckException">
    /// The check found a problem, or part of it could not run or was incomplete. The message has the text from
    /// <see cref="ToString"/>.
    /// </exception>
    public void ThrowIfFailed()
    {
        if (!Passed)
        {
            throw new SamplingCheckException(this);
        }
    }

    private void CheckChains(SamplerDiagnostics sampler, SamplingCheckOptions options, SummaryCancellation cancellation)
    {
        if (sampler.Options.Draws < 2)
        {
            _unavailable.Add(new(Ebfmi, "E-BFMI needs at least two energies per chain."));
        }

        for (var chain = 0; chain < sampler.Options.Chains; chain++)
        {
            cancellation.Start(SummaryPhase.Chains);
            var divergences = 0;
            var hits = 0;
            foreach (ref readonly var record in sampler.Statistics(chain))
            {
                switch (record.Termination)
                {
                    case NutsTermination.Divergence:
                        divergences++;
                        break;
                    case NutsTermination.MaximumDepth:
                        hits++;
                        break;
                }
            }

            CheckDivergences(chain, divergences, options);
            if (hits > options.MaxDepthHitsPerChain)
            {
                _findings.Add(new(MaximumDepthHits, hits, options.MaxDepthHitsPerChain, null, chain));
            }

            if (sampler.Options.Draws >= 2)
            {
                var energy = sampler.Ebfmi(chain);
                if (!(energy >= options.MinEbfmi))
                {
                    _findings.Add(new(Ebfmi, energy, options.MinEbfmi, null, chain));
                }
            }
        }
    }

    private void CheckImport(ImportedRun import, SamplingCheckOptions options, SummaryCancellation cancellation)
    {
        _unavailable.Add(new(MaximumDepthHits, "NetMC did not record the depth limit or why each trajectory stopped."));
        _unavailable.Add(new(Ebfmi, "NetMC did not record the energy of each draw."));
        for (var chain = 0; chain < import.Chains; chain++)
        {
            cancellation.Start(SummaryPhase.Chains);
            var divergences = 0;
            foreach (ref readonly var record in import.Statistics(chain))
            {
                if (record.Diverged)
                {
                    divergences++;
                }
            }

            CheckDivergences(chain, divergences, options);
        }
    }

    private void CheckDivergences(int chain, int count, SamplingCheckOptions options)
    {
        if (count > options.MaxDivergencesPerChain)
        {
            _findings.Add(new(Divergences, count, options.MaxDivergencesPerChain, null, chain));
        }
    }

    private void CheckQuantities(ParameterDraws fit, SamplingCheckOptions options, ElementDraws? prediction,
        SummaryCancellation cancellation)
    {
        var omission = DescribeOmission(fit);
        var noEss = fit.Draws < 6 ? "Rank ESS needs at least six draws per chain." : null;
        AddMissing(RankNormalizedRHat, fit.Draws < 4 ? "Rank R-hat needs at least four draws per chain." : null,
            fit.Chains == 1 ? OneChain : null, omission);
        AddMissing(BulkEffectiveSampleSize, noEss, omission);
        AddMissing(TailEffectiveSampleSize, noEss, omission);
        if (fit.Draws < 4)
        {
            return;
        }

        // The workspace allocates each buffer when it is first used, so it costs little if the fit already has its ranks.
        var workspace = new RankWorkspace(fit.Chains, fit.Draws);
        foreach (var (quantity, ranks) in fit.Quantities.Zip(fit.QuantityRanks(workspace, cancellation)))
        {
            CheckRanks(quantity, ranks, options);
        }

        if (prediction is not null)
        {
            CheckRanks(prediction, EvaluateRanks(prediction, workspace, cancellation), options);
        }
    }

    // The workspace must have the shape of the quantity.
    internal static RankDiagnostics EvaluateRanks(ElementDraws quantity, RankWorkspace workspace, SummaryCancellation cancellation)
    {
        cancellation.Start(SummaryPhase.Quantity);
        var variable = quantity.Variable;
        var values = new TensorSpan<double>(workspace.Values, [variable.Chains, variable.DrawsPerChain]);
        variable.CopyDrawsTo(quantity.Element, values);
        return ChainDiagnostics.EvaluateRanks(values, workspace, cancellation);
    }

    private void CheckRanks(ElementDraws quantity, RankDiagnostics ranks, SamplingCheckOptions options)
    {
        // Test for success so that undefined estimates also raise a warning.
        if (!(ranks.RankNormalizedRHat <= options.MaxRHat))
        {
            _findings.Add(new(RankNormalizedRHat, ranks.RankNormalizedRHat, options.MaxRHat, quantity, null));
        }

        if (quantity.Variable.DrawsPerChain < 6)
        {
            return;
        }

        var minimum = (double)options.MinEssPerChain * quantity.Variable.Chains;
        if (!(ranks.BulkEffectiveSampleSize >= minimum))
        {
            _findings.Add(new(BulkEffectiveSampleSize, ranks.BulkEffectiveSampleSize, minimum, quantity, null));
        }

        if (!(ranks.TailEffectiveSampleSize >= minimum))
        {
            _findings.Add(new(TailEffectiveSampleSize, ranks.TailEffectiveSampleSize, minimum, quantity, null));
        }
    }

    // Too few draws rule out a diagnostic for every variable. With one chain or a dropped parameter it still covers a part. A
    // longer run cures only the first, so a check with several reasons names them all.
    private void AddMissing(SamplingDiagnostic diagnostic, string? shortage, params string?[] gaps)
    {
        var reason = string.Join(' ', gaps.Prepend(shortage).OfType<string>());
        if (reason.Length > 0)
        {
            _unavailable.Add(new(diagnostic, reason, isIncomplete: shortage is null));
        }
    }

    // Keep and a saved file retain the list of parameters, so a parameter without draws is one that the caller dropped. A
    // calculation does not count, because the parameters determine it. A NetMC file does not say which variables are
    // parameters, but it also lacks records that a pass needs.
    private static string? DescribeOmission(ParameterDraws fit)
    {
        var omitted = fit.Parameters.Where(parameter => fit.FindVariable(parameter.Name) is null)
            .Select(parameter => PlanText.Show(parameter.Name)).ToArray();
        if (omitted.Length == 0)
        {
            return null;
        }

        var names = string.Join(", ", omitted.Take(MostNames));
        var more = omitted.Length > MostNames ? FormattableString.Invariant($" and {omitted.Length - MostNames} more") : "";
        return $"The draws omit the {(omitted.Length == 1 ? "parameter" : "parameters")} {names}{more}. Check the fit before calling Keep.";
    }
}
