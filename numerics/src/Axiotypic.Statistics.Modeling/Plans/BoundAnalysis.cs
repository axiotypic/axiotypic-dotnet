// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A plan with the rows of one study that passed its checks, ready to fit. It never changes.</summary>
/// <remarks>
/// Use <see cref="Specification"/> as input to a binomial fitting method. Use
/// <see cref="Resolve"/> to get the weights that turn its coefficients into a log odds ratio.
/// Check <see cref="Notes"/> for restrictions on individual methods or comparisons.
/// </remarks>
public sealed class BoundAnalysis
{
    private readonly BoundEstimand[] _estimands;
    private readonly Lazy<StudyFingerprint> _fingerprint;

    internal BoundAnalysis(AnalysisPlan plan, StudyData data, RunRequest request, RegressionSpec specification,
        string[] rowKeys, BoundEstimand[] estimands, BoundPopulation? population, RunIssue[] notes, Lazy<StudyFingerprint> fingerprint)
    {
        Plan = plan;
        Data = data;
        Request = request;
        Specification = specification;
        RowKeys = ImmutableCollectionsMarshal.AsImmutableArray(rowKeys);
        Notes = ImmutableCollectionsMarshal.AsImmutableArray(notes);
        _estimands = estimands;
        Population = population;
        _fingerprint = fingerprint;
    }

    internal StudyFingerprint Fingerprint => _fingerprint.Value;

    /// <summary>Gets the population in this study's coordinates, or null if the plan has none.</summary>
    public BoundPopulation? Population { get; }

    /// <summary>Gets the plan.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets the data of the study.</summary>
    public StudyData Data { get; }

    /// <summary>Gets the request, with the seed, any expected grid and any earlier run.</summary>
    public RunRequest Request { get; }

    /// <summary>Gets the design and the counts of this study, for any method that fits a <see cref="RegressionSpec"/>.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets the key of each row of <see cref="Specification"/> as text. The keys are not predictors.</summary>
    public IReadOnlyList<string> RowKeys { get; }

    /// <summary>Gets the issues that did not stop the binding. Report them with the results.</summary>
    /// <remarks>One of these can still block a method, or the comparison with an earlier run. See <see cref="RunIssue.Scope"/>.</remarks>
    public IReadOnlyList<RunIssue> Notes { get; }

    /// <summary>Gets an estimand of the plan as a contrast of the coefficients of this study.</summary>
    /// <param name="id">The name of a log odds ratio. For a population prediction, use <see cref="Population"/>.</param>
    /// <exception cref="ArgumentException">The plan has no such estimand.</exception>
    public BoundEstimand Resolve(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Array.Find(_estimands, estimand => estimand.Estimand.Id == id)
            ?? throw new ArgumentException($"The plan has no estimand {PlanText.Show(id)}.", nameof(id));
    }

    /// <summary>Gets whether an issue in <see cref="Notes"/> blocks a method. Ask before you run it.</summary>
    /// <remarks>Record a blocked method with <see cref="MethodOutcome.Blocked"/>. The other methods can run.</remarks>
    /// <param name="methodId">The name of the method in the plan.</param>
    /// <exception cref="ArgumentException">The plan has no such method.</exception>
    public bool IsBlocked(string methodId)
    {
        ArgumentNullException.ThrowIfNull(methodId);
        return Plan.FindMethod(methodId) is not null ? Notes.Any(note => note.IsBlocking && note.MethodId == methodId)
            : throw new ArgumentException($"The plan has no method {PlanText.Show(methodId)}.", nameof(methodId));
    }

    /// <summary>Gets each issue that blocks a method, or null if none does. A method records it as the reason.</summary>
    /// <exception cref="ArgumentException">The plan has no such method.</exception>
    internal string? FindBlock(string methodId) => !IsBlocked(methodId) ? null
        : string.Join(" ", Notes.Where(note => note.IsBlocking && note.MethodId == methodId));

    /// <summary>Starts to record what the methods of the plan do with this study. Each call starts another run.</summary>
    /// <exception cref="InvalidOperationException">The plan has no method.</exception>
    public AnalysisRun StartRun() => Plan.Methods.Count > 0 ? new AnalysisRun(this)
        : throw new InvalidOperationException("The plan has no method. Add one with WithMethod.");
}
