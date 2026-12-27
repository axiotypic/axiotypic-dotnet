// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

/// <summary>One scientific question to ask of several studies. A plan does not change after creation.</summary>
/// <remarks>
/// <para>
/// A plan holds a formula, the unit of each numeric predictor, a rule for the rows and the quantities to estimate. It holds
/// nothing from a study. <see cref="Bind"/> applies it to one study and learns any centers and divisors from that study.
/// </para>
/// <para>
/// This version supports fixed effects on binomial counts with a column of trials. The formula must list the levels of each
/// category, so that a coefficient means the same in every study.
/// </para>
/// </remarks>
public sealed class AnalysisPlan
{
    private readonly ImmutableDictionary<string, string> _units;
    private readonly ImmutableArray<Estimand> _estimands;

    private AnalysisPlan(string id, RegressionFormula formula, FormulaDescription description,
        ImmutableDictionary<string, string> units, SampleRule? sample, ImmutableArray<Estimand> estimands)
    {
        Id = id;
        Formula = formula;
        Description = description;
        _units = units;
        Sample = sample;
        _estimands = estimands;
    }

    /// <summary>Gets the name of the plan.</summary>
    public string Id { get; }
    /// <summary>Gets the rule for the rows, or null if the plan does not have one yet.</summary>
    public SampleRule? Sample { get; }
    /// <summary>Gets the quantities to estimate, in the order in which they were added.</summary>
    public IReadOnlyList<Estimand> Estimands => _estimands;

    internal RegressionFormula Formula { get; }
    internal FormulaDescription Description { get; }

    /// <summary>Starts a plan from a formula over named columns.</summary>
    /// <exception cref="ArgumentException">The name is blank, or the levels of a category do not suit its coding.</exception>
    /// <exception cref="NotSupportedException">
    /// The formula has another response, an offset, coefficients that vary by group or no predictors, or it does not list the
    /// levels of a category, or a column has a type that a saved schema cannot hold.
    /// </exception>
    public static AnalysisPlan Create(string id, RegressionFormula formula)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(formula);
        return new AnalysisPlan(id, formula, FormulaDescription.Create(formula),
            ImmutableDictionary.Create<string, string>(StringComparer.Ordinal), null, []);
    }

    /// <summary>Returns a copy that states the unit of a numeric predictor. Each one needs a unit before a study can be bound.</summary>
    /// <remarks>
    /// A study must state exactly the same characters with <see cref="StudyData.WithUnit"/>. Use a word such as "count" or
    /// "ratio" for a number that has no unit.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A name is blank, the column is not a numeric predictor of the formula, or it already has a unit.
    /// </exception>
    public AnalysisPlan WithUnit(string column, string unit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(column);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        if (Description.Find(column) is not { IsNumeric: true })
        {
            throw new ArgumentException($"The formula has no numeric predictor '{column}'.", nameof(column));
        }

        return _units.ContainsKey(column)
            ? throw new ArgumentException($"The column '{column}' already has a unit.", nameof(column))
            : new AnalysisPlan(Id, Formula, Description, _units.Add(column, unit), Sample, _estimands);
    }

    /// <summary>Returns a copy that states what the rows of every study must have.</summary>
    /// <exception cref="ArgumentException">
    /// The formula reads the ID column, or a grid does not name a text predictor, a numeric predictor and the trials.
    /// </exception>
    /// <exception cref="InvalidOperationException">The plan already has a rule.</exception>
    public AnalysisPlan WithSample(SampleRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (Sample is not null)
        {
            throw new InvalidOperationException("The plan already has a sample rule.");
        }

        if (Description.Reads(rule.KeyColumn))
        {
            throw new ArgumentException($"The formula reads '{rule.KeyColumn}', so it cannot hold the row IDs.", nameof(rule));
        }

        if (rule.Grid is { } grid)
        {
            if (Description.Find(grid.Group) is not { IsNumeric: false } group || group.ItemType != typeof(string))
            {
                throw new ArgumentException($"The formula has no text category '{grid.Group}' for the groups.", nameof(rule));
            }

            if (Description.Find(grid.Age) is not { IsNumeric: true })
            {
                throw new ArgumentException($"The formula has no numeric predictor '{grid.Age}' for the ages.", nameof(rule));
            }

            if (grid.Trials != Description.Trials)
            {
                throw new ArgumentException($"The formula reads its trials from '{Description.Trials}' and not from '{grid.Trials}'.", nameof(rule));
            }
        }

        return new AnalysisPlan(Id, Formula, Description, _units, rule, _estimands);
    }

    /// <summary>Returns a copy with one more quantity to estimate.</summary>
    /// <exception cref="ArgumentException">
    /// The plan already has a quantity with this name, or a profile does not have one value of the right type for each
    /// predictor, or a category in a profile is not one of the levels in the formula.
    /// </exception>
    public AnalysisPlan WithEstimand(Estimand quantity)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        return WithEstimands([quantity], nameof(quantity));
    }

    /// <summary>Adds several quantities in time that is in proportion to their number.</summary>
    internal AnalysisPlan WithEstimands(ImmutableArray<Estimand> quantities, string parameter)
    {
        var ids = new HashSet<string>(_estimands.Select(quantity => quantity.Id), StringComparer.Ordinal);
        foreach (var quantity in quantities)
        {
            if (!ids.Add(quantity.Id))
            {
                throw new ArgumentException($"The plan already has a quantity '{quantity.Id}'.", parameter);
            }

            CheckProfile(quantity.First, parameter);
            CheckProfile(quantity.Second, parameter);
        }

        return new AnalysisPlan(Id, Formula, Description, _units, Sample, _estimands.AddRange(quantities));
    }

    private void CheckProfile(Profile profile, string parameter)
    {
        foreach (var value in profile.Values)
        {
            if (Description.Find(value.Name) is null)
            {
                throw new ArgumentException($"The formula has no predictor '{value.Name}'.", parameter);
            }
        }

        foreach (var predictor in Description.Predictors)
        {
            var value = profile.Find(predictor.Name) ?? throw new ArgumentException(
                $"The profile ({profile}) has no value for '{predictor.Name}'.", parameter);
            if (value.ItemType != predictor.ItemType)
            {
                throw new ArgumentException($"The profile gives '{predictor.Name}' as {StudyColumn.Label(value.ItemType)}, and " +
                    $"the formula declares {StudyColumn.Label(predictor.ItemType)}.", parameter);
            }

            if (!predictor.IsNumeric && !predictor.HasLevel(value.KeyAt(0)!))
            {
                throw new ArgumentException($"The profile ({profile}) has a level of '{predictor.Name}' that the formula " +
                    "does not list.", parameter);
            }
        }
    }

    /// <summary>Lists every way in which a study does not fit this plan, without fitting a model.</summary>
    /// <remarks>
    /// The list can also have issues that do not prevent the analysis. <see cref="RunIssue.IsBlocking"/> tells them apart. A
    /// check that needs the result of an earlier one is left out if that one failed, so correct the issues and check again.
    /// </remarks>
    public PlanCheck Check(StudyData data, RunRequest request) => Validate(data, request).Check;

    /// <summary>Makes the same checks as <see cref="Check"/>, then applies the plan to the study.</summary>
    /// <exception cref="InvalidOperationException">The study does not fit the plan. The message lists the first ten issues.</exception>
    public BoundAnalysis Bind(StudyData data, RunRequest request)
    {
        var (check, bound) = Validate(data, request);
        check.ThrowIfInvalid();
        return bound!;
    }

    /// <summary>Writes this plan to a stream as one JSON text, and leaves the stream open.</summary>
    /// <remarks>
    /// The text has every part of the plan and nothing from a study. Read it before you share it, because names, units and
    /// category keys are in it as they were given. Equal plans that were built in the same order give the same bytes.
    /// </remarks>
    /// <param name="destination">Receives nothing if the plan cannot be saved.</param>
    /// <param name="limits">
    /// The limits that the text must meet, or null for the defaults. The limits on the file and on the manifest both apply to
    /// the whole text.
    /// </param>
    /// <exception cref="NotSupportedException">A name or a key is not valid Unicode, or the text exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PlanFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved plan to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The spaces and line endings between the parts of the text can differ from those that <see cref="Save"/> wrote. Any
    /// other change is an error.
    /// </remarks>
    /// <param name="source">The stream, at the start of the text. It does not need to seek.</param>
    /// <param name="limits">The limits that the text must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The text is damaged, has an unknown format or version, or exceeds a limit.</exception>
    public static AnalysisPlan Load(Stream source, SavedFileLimits? limits = null) =>
        PlanFormat.Load(source, limits ?? SavedFileLimits.Default);

    internal string? UnitOf(string column) => _units.GetValueOrDefault(column);

    private (PlanCheck Check, BoundAnalysis? Bound) Validate(StudyData data, RunRequest request)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);
        return new StudyValidator(this, data, request).Run();
    }
}

/// <summary>A plan applied to one study. It holds what a fit needs, and no result.</summary>
public sealed class BoundAnalysis
{
    internal BoundAnalysis(AnalysisPlan plan, StudyData data, RunRequest request, RegressionSpec specification, int rank,
        ImmutableArray<BoundEstimand> estimands, ImmutableArray<RunIssue> issues)
    {
        Plan = plan;
        Data = data;
        Request = request;
        Specification = specification;
        Rank = rank;
        Estimands = estimands;
        Issues = issues;
    }

    /// <summary>Gets the plan.</summary>
    public AnalysisPlan Plan { get; }
    /// <summary>Gets the copy of the study that the plan was applied to.</summary>
    public StudyData Data { get; }
    /// <summary>Gets the seed and the grid.</summary>
    public RunRequest Request { get; }
    /// <summary>Gets the design and the counts, in the order of the rows of the study.</summary>
    public RegressionSpec Specification { get; }
    /// <summary>Gets the number of independent columns in the design.</summary>
    /// <remarks>
    /// It can be less than the number of coefficients, because every quantity in the plan can still be estimable. A method
    /// can need all the columns to be independent, so compare the two before you fit.
    /// </remarks>
    public int Rank { get; }
    /// <summary>Gets the quantities of the plan in the same order, with their weights for this study.</summary>
    public IReadOnlyList<BoundEstimand> Estimands { get; }
    /// <summary>Gets the issues that did not prevent the binding, such as a permitted extrapolation.</summary>
    public IReadOnlyList<RunIssue> Issues { get; }

    /// <summary>Finds a quantity by its name.</summary>
    /// <exception cref="ArgumentException">The plan has no such quantity.</exception>
    public BoundEstimand Resolve(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return Estimands.FirstOrDefault(quantity => quantity.Definition.Id == id)
            ?? throw new ArgumentException($"The plan has no quantity '{id}'.", nameof(id));
    }
}
