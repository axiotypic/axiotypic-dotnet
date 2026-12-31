// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>A reusable description of a study's model, data requirements and quantities to estimate.</summary>
/// <remarks>
/// <para>
/// To bind a study, give each numeric predictor a unit, choose a sample rule and specify
/// at least one quantity to estimate or a reference population. Use <see cref="Check"/> to
/// inspect problems before <see cref="Bind"/> prepares the model. Add a method if you want
/// to record its results with <see cref="BoundAnalysis.StartRun"/>.
/// </para>
/// <para>
/// Write the plan once and save it. Each study then loads the same file and binds its own rows, in C# or F#. The plan holds
/// no data from a study and no estimates.
/// </para>
/// <para>
/// A plan never changes. Each <c>With</c> method returns a copy with one more part, and refuses to replace a part that the
/// plan already has. A plan holds a binomial formula with named columns of successes and trials, a logit link, numeric
/// and categorical predictors and their interactions. It cannot hold an offset or effects that vary by group.
/// </para>
/// </remarks>
/// <example>
/// Compare group B with A. With A as the reference, the contrast has weights 0 for the
/// intercept and 1 for the group coefficient. The counts below let us construct that contrast.
/// Estimating its value requires a separate fit.
/// <code language="csharp">
/// using Axiotypic.DataFrames;
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Modeling.Plans;
///
/// var arm = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B"]);
/// var model = Formula.Binomial("successes", "trials").On(Formula.Intercept + arm);
/// var a = Profile.Empty.With("group", "A");
/// var b = Profile.Empty.With("group", "B");
/// var plan = AnalysisPlan.Create("comparison", model)
///     .WithSample(SampleRule.RequireComplete("id"))
///     .WithEstimand(Estimand.LogOddsRatio("B-A", b, a));
///
/// DataFrame frame =
/// [
///     Series.Create([1, 2], name: "id"),
///     Series.Create(["A", "B"], name: "group"),
///     Series.Create([4, 6], name: "successes"),
///     Series.Create([10, 10], name: "trials")
/// ];
/// var data = StudyData.FromFrame("study", "v1", frame);
/// var bound = plan.Bind(data, RunRequest.Original(42));
/// var effect = bound.Resolve("B-A");
/// </code>
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Modeling.Plans
///
/// let arm = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B" |])
/// let model = Formula.Binomial("successes", "trials").On(Formula.Intercept + arm)
/// let a = Profile.Empty.With("group", "A")
/// let b = Profile.Empty.With("group", "B")
/// let plan =
///     AnalysisPlan
///         .Create("comparison", model)
///         .WithSample(SampleRule.RequireComplete "id")
///         .WithEstimand(Estimand.LogOddsRatio("B-A", b, a))
///
/// let frame = DataFrame()
/// frame.Add(Series.Create([| 1; 2 |], name = "id"))
/// frame.Add(Series.Create([| "A"; "B" |], name = "group"))
/// frame.Add(Series.Create([| 4; 6 |], name = "successes"))
/// frame.Add(Series.Create([| 10; 10 |], name = "trials"))
/// let data = StudyData.FromFrame("study", "v1", frame)
/// let bound = plan.Bind(data, RunRequest.Original 42UL)
/// let effect = bound.Resolve "B-A"
/// </code>
/// </example>
public sealed class AnalysisPlan
{
    private readonly ImmutableSortedDictionary<string, string> _units;
    private readonly ImmutableArray<Estimand> _estimands;
    private readonly ImmutableArray<MethodSpec> _methods;

    private AnalysisPlan(string id, RegressionFormula formula, PlanFormula description, ImmutableSortedDictionary<string, string> units,
        SampleRule? sample, ImmutableArray<Estimand> estimands, ImmutableArray<MethodSpec> methods, PopulationTarget? population = null)
    {
        Id = id;
        Formula = formula;
        Description = description;
        Sample = sample;
        _units = units;
        _estimands = estimands;
        _methods = methods;
        Population = population;
    }

    /// <summary>Gets the name of the plan. Give a changed plan a new name.</summary>
    public string Id { get; }

    /// <summary>Gets the formula. Use <see cref="Bind"/> to apply it, so that the study is checked first.</summary>
    public RegressionFormula Formula { get; }

    /// <summary>Gets the unit of each numeric input that has one, in ordinal order of the names.</summary>
    public IReadOnlyDictionary<string, string> Units => _units;

    /// <summary>Gets what each study must supply, or null if the plan does not say yet.</summary>
    public SampleRule? Sample { get; }

    /// <summary>Gets the estimands in the order in which they were added.</summary>
    public IReadOnlyList<Estimand> Estimands => _estimands;

    /// <summary>Gets the methods in the order in which they were added.</summary>
    public IReadOnlyList<MethodSpec> Methods => _methods;

    /// <summary>Gets the reference population, or null if the plan has none.</summary>
    public PopulationTarget? Population { get; }

    internal PlanFormula Description { get; }

    /// <summary>Gets the numeric inputs with no unit. No study can be bound to a plan that has one.</summary>
    internal IEnumerable<PlanNumber> InputsWithoutUnit => Description.Inputs.OfType<PlanNumber>().Where(input => !_units.ContainsKey(input.Name));

    /// <summary>Starts a plan from a formula over named columns.</summary>
    /// <param name="id">The name of the plan.</param>
    /// <param name="formula">A formula from <see cref="Modeling.Formula.Binomial(string, string)"/>. Each category needs its own
    /// levels, so that every study uses the same ones.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text, or a category has no levels of its own or
    /// has levels that do not suit its coding.</exception>
    /// <exception cref="NotSupportedException">The formula has a part that a plan cannot hold.</exception>
    public static AnalysisPlan Create(string id, RegressionFormula formula)
    {
        PlanText.Require(id, nameof(id));
        ArgumentNullException.ThrowIfNull(formula);
        var description = formula.Describe();
        PlanFormat.CheckNames(description);
        return new AnalysisPlan(id, formula, description,
            ImmutableSortedDictionary.Create<string, string>(StringComparer.Ordinal), null, [], []);
    }

    /// <summary>Copies the plan with the unit of one numeric input.</summary>
    /// <param name="column">A numeric input of the formula, with no unit yet.</param>
    /// <param name="unit">The unit, such as <c>year</c>. Each study must declare the same text. Use <c>1</c> for a number with
    /// no unit.</param>
    /// <exception cref="ArgumentException">The formula has no such numeric input, the input has a unit already, or the unit is
    /// blank or is not valid text.</exception>
    public AnalysisPlan WithUnit(string column, string unit)
    {
        ArgumentNullException.ThrowIfNull(column);
        PlanText.Require(unit, nameof(unit));
        if (Description.Find(column) is not PlanNumber)
        {
            throw new ArgumentException($"The formula has no numeric input {PlanText.Show(column)}.", nameof(column));
        }

        return _units.ContainsKey(column)
            ? throw new ArgumentException($"The input {PlanText.Show(column)} has a unit already.", nameof(column))
            : new AnalysisPlan(Id, Formula, Description, _units.Add(column, unit), Sample, _estimands, _methods, Population);
    }

    /// <summary>Copies the plan with the rule for what each study must supply.</summary>
    /// <exception cref="ArgumentException">The formula uses the key column, or it does not use a column of the grid in the way
    /// that the rule needs.</exception>
    /// <exception cref="InvalidOperationException">The plan has a rule already.</exception>
    public AnalysisPlan WithSample(SampleRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (Sample is not null)
        {
            throw new InvalidOperationException("The plan has a sample rule already.");
        }

        if (Description.Uses(rule.KeyColumn))
        {
            throw new ArgumentException($"The formula uses {PlanText.Show(rule.KeyColumn)}, so it cannot be the key of a row.", nameof(rule));
        }

        if (rule.GroupColumn is { } group && Description.Find(group) is not PlanCategory { HasTextKeys: true })
        {
            throw new ArgumentException($"The grid needs a categorical input with text keys, and {PlanText.Show(group)} is not one.", nameof(rule));
        }

        if (rule.ValueColumn is { } value && Description.Find(value) is not PlanNumber)
        {
            throw new ArgumentException($"The grid needs a numeric input, and {PlanText.Show(value)} is not one.", nameof(rule));
        }

        return rule.TrialsColumn is { } trials && trials != Description.Response.Trials.Name
            ? throw new ArgumentException($"The formula does not read its trials from {PlanText.Show(trials)}.", nameof(rule))
            : new AnalysisPlan(Id, Formula, Description, _units, rule, _estimands, _methods, Population);
    }

    /// <summary>Copies the plan with one more quantity to estimate.</summary>
    /// <exception cref="ArgumentException">The plan has an estimand with this name, a profile does not give one suitable value to
    /// each input of the formula, or the two profiles are the same.</exception>
    public AnalysisPlan WithEstimand(Estimand quantity)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        return WithChecked([CheckEstimand(quantity, isNew: !_estimands.Any(estimand => estimand.Id == quantity.Id))]);
    }

    /// <summary>Copies the plan with estimands that <see cref="CheckEstimand"/> accepted.</summary>
    internal AnalysisPlan WithChecked(Estimand[] quantities) =>
        new(Id, Formula, Description, _units, Sample, _estimands.AddRange(quantities), _methods, Population);

    /// <summary>Checks an estimand and returns it.</summary>
    /// <param name="quantity">The estimand.</param>
    /// <param name="isNew">Whether its name is new. A file can have many estimands, so its reader keeps a set of the names.</param>
    internal Estimand CheckEstimand(Estimand quantity, bool isNew)
    {
        if (!isNew || Population?.Id == quantity.Id)
        {
            throw new ArgumentException($"The plan has an estimand {PlanText.Show(quantity.Id)} already.", nameof(quantity));
        }

        CheckProfile(quantity.First, "first", quantity.Id, nameof(quantity));
        CheckProfile(quantity.Second, "second", quantity.Id, nameof(quantity));
        return quantity.First.Matches(quantity.Second)
            ? throw new ArgumentException($"The two profiles of {PlanText.Show(quantity.Id)} are the same.", nameof(quantity))
            : quantity;
    }

    /// <summary>Copies the plan with one population quantity to predict.</summary>
    /// <exception cref="ArgumentException">The name is in use or a profile does not match the formula.</exception>
    /// <exception cref="InvalidOperationException">The plan has a population already.</exception>
    public AnalysisPlan WithPopulation(PopulationTarget population)
    {
        ArgumentNullException.ThrowIfNull(population);
        if (Population is not null)
        {
            throw new InvalidOperationException("The plan has a population already.");
        }

        if (_estimands.Any(estimand => estimand.Id == population.Id))
        {
            throw new ArgumentException($"The plan has an estimand {PlanText.Show(population.Id)} already.", nameof(population));
        }

        foreach (var cell in population.Cells)
        {
            CheckProfile(cell.Profile, "population", population.Id, nameof(population));
        }

        return new AnalysisPlan(Id, Formula, Description, _units, Sample, _estimands, _methods, population);
    }

    private void CheckProfile(Profile profile, string position, string id, string parameter)
    {
        foreach (var input in Description.Inputs)
        {
            var problem = profile.Find(input.Name) is { } value ? input.FindProblem(value) : "needs a value";
            if (problem is not null)
            {
                throw new ArgumentException($"The input {PlanText.Show(input.Name)} {problem} in the {position} profile of {PlanText.Show(id)}.",
                    parameter);
            }
        }

        if (profile.Names.FirstOrDefault(name => Description.Find(name) is null) is { } extra)
        {
            throw new ArgumentException($"The formula has no input {PlanText.Show(extra)}, which the {position} profile of {PlanText.Show(id)} has.",
                parameter);
        }
    }

    /// <summary>Copies the plan with one more method.</summary>
    /// <param name="method">A method that reports estimands added with <see cref="WithEstimand"/>. A population
    /// prediction is separate.</param>
    /// <exception cref="ArgumentException">The plan has a method with this name, or lacks an estimand that the method
    /// reports.</exception>
    public AnalysisPlan WithMethod(MethodSpec method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return WithChecked([CheckMethod(method, FindMethod(method.Id) is null, id => _estimands.Any(estimand => estimand.Id == id))]);
    }

    /// <summary>Copies the plan with methods that <see cref="CheckMethod"/> accepted.</summary>
    internal AnalysisPlan WithChecked(MethodSpec[] methods) =>
        new(Id, Formula, Description, _units, Sample, _estimands, _methods.AddRange(methods), Population);

    /// <summary>Checks a method and returns it.</summary>
    /// <param name="method">The method.</param>
    /// <param name="isNew">Whether its name is new.</param>
    /// <param name="hasEstimand">Whether the plan has an estimand with a name.</param>
    internal static MethodSpec CheckMethod(MethodSpec method, bool isNew, Func<string, bool> hasEstimand) =>
        !isNew ? throw new ArgumentException($"The plan has a method {PlanText.Show(method.Id)} already.", nameof(method))
        : method.EstimandIds.FirstOrDefault(id => !hasEstimand(id)) is { } missing
            ? throw new ArgumentException($"The plan has no estimand {PlanText.Show(missing)}. Add it before the method.", nameof(method))
        : method;

    internal MethodSpec? FindMethod(string id) => _methods.FirstOrDefault(method => method.Id == id);

    /// <summary>Checks the rows of a study, and fits nothing.</summary>
    /// <remarks>
    /// <para>
    /// A contrast is estimable if any two sets of coefficients that give the same linear
    /// predictors on the study rows also give the same contrast. Only rows with positive trial counts
    /// contribute to this check. Allowing extrapolation cannot make an unidentifiable contrast
    /// estimable.
    /// </para>
    /// The check compares the study with its planned grid before it looks at the design. If an issue stops binding by then, it
    /// stops, because the later answers would depend on rows that need correction. Otherwise it also decides whether the rows
    /// determine each contrast and the logit of each population cell, and whether each profile lies within the observed
    /// ranges. A method can need more than this, such as a design of full rank.
    /// <para>
    /// For a request from <see cref="RunRequest.Replicate"/>, the check also compares the study with the earlier run. For one from
    /// <see cref="RunRequest.Replay"/>, it requires the plan, the study and the rows of the record.
    /// </para>
    /// </remarks>
    /// <param name="data">The rows and units of the study.</param>
    /// <param name="request">The seed, and the grid if the plan needs one.</param>
    public PlanCheck Check(StudyData data, RunRequest request) => PlanBinder.Evaluate(this, data, request).Check;

    /// <summary>Checks the study and prepares the design, counts and requested comparisons without fitting a model.</summary>
    /// <param name="data">The rows and units of the study.</param>
    /// <param name="request">The seed, and the grid if the plan needs one.</param>
    /// <exception cref="InvalidOperationException">The check found an issue that stops the binding. The message can quote the
    /// study.</exception>
    public BoundAnalysis Bind(StudyData data, RunRequest request)
    {
        var (check, bound) = PlanBinder.Evaluate(this, data, request);
        check.ThrowIfInvalid();
        return bound!;
    }

    /// <summary>Writes the plan as readable JSON in UTF-8, and leaves the stream open.</summary>
    /// <remarks>The same plan gives the same bytes from any language, in any culture and on any system.</remarks>
    /// <param name="destination">Receives nothing if the plan cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults. The limits on the manifest, the
    /// file, nesting and columns apply.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PlanFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one plan to the end of a stream, checks all of it, and leaves the stream open.</summary>
    /// <remarks>
    /// Loading a plan runs no code from the file and opens no other file. Before calling <see cref="Check"/> or
    /// <see cref="Bind"/>, consider the number of columns, study rows, population cells and estimands. The designs and
    /// contrasts can need much more memory than the file. Use a lower <see cref="SavedFileLimits.MaxColumns"/> when
    /// loading a plan from someone else.
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format, version or field, does not describe a valid
    /// plan, or exceeds a limit.</exception>
    public static AnalysisPlan Load(Stream source, SavedFileLimits? limits = null) =>
        PlanFormat.Load(source, limits ?? SavedFileLimits.Default);
}
