// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Bayesian.Sampling;
using Axiotypic.Content;
using static Axiotypic.Bayesian.SamplingDiagnostic;

namespace Axiotypic.Bayesian;

/// <summary>The warnings and missing diagnostics of a fit, excluding warm-up.</summary>
public sealed class SamplingCheck : IContentSource
{
    private readonly List<SamplingFinding> _findings = [];
    private readonly List<UnavailableSamplingCheck> _unavailable = [];

    internal SamplingCheck(ParameterDraws fit, SamplingCheckOptions options, ElementDraws? prediction = null)
    {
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
            foreach (var diagnostic in Enum.GetValues<SamplingDiagnostic>())
            {
                _unavailable.Add(new(diagnostic, refusal));
            }

            return;
        }

        if (fit.Sampler is { } sampler)
        {
            CheckChains(sampler, options);
        }
        else
        {
            CheckImport(fit.Import!, options);
        }

        CheckQuantities(fit, options, prediction);
    }

    /// <summary>Gets whether every check ran and found no problem. A pass cannot establish that every region was reached.</summary>
    public bool Passed => Findings.Count == 0 && Unavailable.Count == 0;

    /// <summary>Gets every diagnostic outside its limit or undefined, in chain order then quantity order.</summary>
    public IReadOnlyList<SamplingFinding> Findings { get; }

    /// <summary>Gets the checks that could not run and the reason for each.</summary>
    public IReadOnlyList<UnavailableSamplingCheck> Unavailable { get; }

    /// <summary>Describes the result, with a warning for each finding and for each check that could not run.</summary>
    /// <param name="options">The culture, and the most findings to show.</param>
    /// <returns>A paragraph that says whether the check passed, then the warnings.</returns>
    /// <remarks>
    /// If there are more findings than <see cref="ContentOptions.MaxRows"/>, it shows the first ones and a warning gives the
    /// number of the others. It always names every check that could not run.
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

        warnings.AddRange(Unavailable.Select(missing =>
            (RichText)$"The check of {SamplingFinding.Name(missing.Diagnostic)} could not run. {missing.Reason}"));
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
        return Unavailable.Count == 0 ? result + "."
            : result + options.Text($", and {Unavailable.Count} {(Unavailable.Count == 1 ? "check" : "checks")} could not run.");
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    private void CheckChains(SamplerDiagnostics sampler, SamplingCheckOptions options)
    {
        if (sampler.Options.Draws < 2)
        {
            _unavailable.Add(new(Ebfmi, "E-BFMI needs at least two energies per chain."));
        }

        for (var chain = 0; chain < sampler.Options.Chains; chain++)
        {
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

    private void CheckImport(ImportedRun import, SamplingCheckOptions options)
    {
        _unavailable.Add(new(MaximumDepthHits, "NetMC did not record the depth limit or why each trajectory stopped."));
        _unavailable.Add(new(Ebfmi, "NetMC did not record the energy of each draw."));
        for (var chain = 0; chain < import.Chains; chain++)
        {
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

    private void CheckQuantities(ParameterDraws fit, SamplingCheckOptions options, ElementDraws? prediction)
    {
        if (fit.Draws < 4)
        {
            _unavailable.Add(new(RankNormalizedRHat, "Rank R-hat needs at least four draws per chain."));
        }

        if (fit.Draws < 6)
        {
            const string Reason = "Rank ESS needs at least six draws per chain.";
            _unavailable.Add(new(BulkEffectiveSampleSize, Reason));
            _unavailable.Add(new(TailEffectiveSampleSize, Reason));
            if (fit.Draws < 4)
            {
                return;
            }
        }

        var minimum = (double)options.MinEssPerChain * fit.Chains;
        var scores = fit.Variables[0].CreateRankCache();
        var buffer = new double[checked(fit.Chains * fit.Draws)];
        var values = new TensorSpan<double>(buffer, [fit.Chains, fit.Draws]);
        var quantities = prediction is null ? fit.Quantities : fit.Quantities.Append(prediction);
        foreach (var quantity in quantities)
        {
            quantity.Variable.CopyDrawsTo(quantity.Element, values);
            var ranks = ChainDiagnostics.EvaluateRanks(values, scores);
            // Test for success so that undefined estimates also raise a warning.
            if (!(ranks.RankNormalizedRHat <= options.MaxRHat))
            {
                _findings.Add(new(RankNormalizedRHat, ranks.RankNormalizedRHat, options.MaxRHat, quantity, null));
            }

            if (fit.Draws >= 6)
            {
                if (!(ranks.BulkEffectiveSampleSize >= minimum))
                {
                    _findings.Add(new(BulkEffectiveSampleSize, ranks.BulkEffectiveSampleSize, minimum, quantity, null));
                }

                if (!(ranks.TailEffectiveSampleSize >= minimum))
                {
                    _findings.Add(new(TailEffectiveSampleSize, ranks.TailEffectiveSampleSize, minimum, quantity, null));
                }
            }
        }
    }
}
