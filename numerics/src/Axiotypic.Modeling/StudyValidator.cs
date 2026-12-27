// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>Checks one study against a plan and binds it if nothing prevents that.</summary>
/// <remarks>
/// Check and Bind share this class, so they cannot disagree. Each stage adds its issues in the order of the plan and then
/// of the rows, so the list depends only on the inputs.
/// </remarks>
internal sealed class StudyValidator(AnalysisPlan plan, StudyData data, RunRequest request)
{
    private readonly ImmutableArray<RunIssue>.Builder _issues = ImmutableArray.CreateBuilder<RunIssue>();

    // The columns that have the right name and type.
    private readonly Dictionary<string, StudyColumn> _columns = new(StringComparer.Ordinal);

    // The rows with a category that the plan does not list. The grid does not report them again.
    private readonly HashSet<int> _unexpected = [];

    // The numbers in these columns do not mean what the plan says, so they are not compared with anything.
    private readonly HashSet<string> _wrongUnits = new(StringComparer.Ordinal);

    public (PlanCheck Check, BoundAnalysis? Bound) Run()
    {
        var formula = plan.Description;
        CheckPlan();
        var before = _issues.Count;
        foreach (var predictor in formula.Predictors)
        {
            FindColumn(predictor.Name, predictor.ItemType, predictor.IsNumeric);
        }

        FindColumn(formula.Successes, formula.SuccessesType, true);
        FindColumn(formula.Trials, formula.TrialsType, true);
        CheckUnits();
        foreach (var predictor in formula.Predictors.Where(predictor => _columns.ContainsKey(predictor.Name)))
        {
            CheckValues(predictor);
        }

        CheckCounts();

        // Only an issue in a column that the formula reads prevents a design. A repeated ID or a wrong grid does not.
        var isReadable = _issues.Count == before;
        CheckRowIds();
        CheckGrid();
        var bound = isReadable ? BindDesign() : null;
        var issues = _issues.DrainToImmutable();
        return (new PlanCheck(issues), issues.Any(issue => issue.IsBlocking) ? null : bound?.Invoke(issues));
    }

    private void Add(RunIssueCode code, string path, string message, string? expected = null, string? observed = null,
        bool isBlocking = true) => _issues.Add(new RunIssue(code, path, message, expected, observed, isBlocking));

    private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Row(string column, int row) => string.Create(CultureInfo.InvariantCulture, $"data.{column}[{row}]");

    private void CheckPlan()
    {
        if (plan.Sample is null)
        {
            Add(RunIssueCode.SampleRuleRequired, "plan.sample", "Add a rule for the rows to the plan with WithSample.");
        }

        if (plan.Estimands.Count == 0)
        {
            Add(RunIssueCode.EstimandRequired, "plan.estimands", "Add a quantity to the plan with WithEstimand.");
        }

        foreach (var predictor in plan.Description.Predictors)
        {
            if (predictor.IsNumeric && plan.UnitOf(predictor.Name) is null)
            {
                Add(RunIssueCode.UnitRequired, $"plan.units.{predictor.Name}",
                    $"Add the unit of '{predictor.Name}' to the plan with WithUnit.");
            }
        }
    }

    private void FindColumn(string name, Type type, bool isNumeric)
    {
        var matches = data.Inputs.Where(input => input.Name == name).ToArray();
        if (matches.Length == 0)
        {
            Add(RunIssueCode.MissingColumn, $"data.{name}", $"The study has no column '{name}'.", StudyColumn.Label(type));
            return;
        }

        if (matches.Length > 1)
        {
            Add(RunIssueCode.DuplicateColumn, $"data.{name}", $"The study has more than one column '{name}'. Keep one.",
                "1", matches.Length.ToString(CultureInfo.InvariantCulture));
            return;
        }

        var input = matches[0];
        if (input.ItemType != type || input.Values is null)
        {
            Add(RunIssueCode.ColumnTypeMismatch, $"data.{name}", $"The column '{name}' does not have the type in the plan.",
                StudyColumn.Label(type), StudyColumn.Label(input.ItemType));
        }
        else if (isNumeric && input.IsCategorical)
        {
            Add(RunIssueCode.ColumnTypeMismatch, $"data.{name}",
                $"The column '{name}' has categories. Supply plain numbers.", StudyColumn.Label(type));
        }
        else
        {
            _columns.Add(name, input.Values);
        }
    }

    private void CheckValues(PredictorDescription predictor)
    {
        var column = _columns[predictor.Name];
        var levels = predictor.Levels.ToHashSet();
        for (var row = 0; row < column.Length; row++)
        {
            if (column.KeyAt(row) is not { } key)
            {
                Add(RunIssueCode.MissingValue, Row(predictor.Name, row), $"Row {row} has no value for '{predictor.Name}'.");
            }
            else if (!predictor.IsNumeric)
            {
                if (!levels.Contains(key))
                {
                    _unexpected.Add(row);
                    Add(RunIssueCode.UnexpectedLevel, Row(predictor.Name, row),
                        $"The '{predictor.Name}' in row {row} is not one of the levels in the plan.");
                }
            }
            else if (!double.IsFinite(column.NumberAt(row)))
            {
                Add(RunIssueCode.NonfiniteValue, Row(predictor.Name, row), $"The '{predictor.Name}' in row {row} is not finite.");
            }
        }
    }

    private void CheckCounts()
    {
        var successes = _columns.GetValueOrDefault(plan.Description.Successes);
        var trials = _columns.GetValueOrDefault(plan.Description.Trials);
        for (var row = 0; row < data.RowCount; row++)
        {
            // A row without trials has no information, but it would extend the range of ages that the study seems to cover.
            var count = ReadCount(successes, row, 0);
            var total = ReadCount(trials, row, 1);
            if (count > total)
            {
                Add(RunIssueCode.InvalidCount, Row(plan.Description.Successes, row),
                    $"Row {row} has more successes than trials.", $"at most {Text(total)}", Text(count));
            }
        }
    }

    // Returns NaN if there is no valid count. A comparison with NaN is false.
    private double ReadCount(StudyColumn? column, int row, int least)
    {
        if (column is null)
        {
            return double.NaN;
        }

        var value = column.NumberAt(row);
        if (double.IsNaN(value))
        {
            Add(RunIssueCode.MissingValue, Row(column.Name, row), $"Row {row} has no value for '{column.Name}'.");
            return double.NaN;
        }

        if (value < least || value > int.MaxValue || !double.IsInteger(value))
        {
            Add(RunIssueCode.InvalidCount, Row(column.Name, row),
                $"The '{column.Name}' in row {row} must be a whole number from {least} to {int.MaxValue}.",
                string.Create(CultureInfo.InvariantCulture, $"{least} to {int.MaxValue}"), Text(value));
            return double.NaN;
        }

        return value;
    }

    private void CheckUnits()
    {
        foreach (var predictor in plan.Description.Predictors)
        {
            // Do not report a unit for a column that is not there.
            if (plan.UnitOf(predictor.Name) is not { } expected || !data.Inputs.Any(input => input.Name == predictor.Name))
            {
                continue;
            }

            var observed = data.UnitOf(predictor.Name);
            if (observed != expected)
            {
                _wrongUnits.Add(predictor.Name);
                Add(RunIssueCode.UnitMismatch, $"data.units.{predictor.Name}", observed is null
                    ? $"State the unit of '{predictor.Name}' in the study with WithUnit."
                    : $"The unit of '{predictor.Name}' in the study is not the unit in the plan. Convert the values first.",
                    expected, observed);
            }
        }
    }

    private void CheckRowIds()
    {
        if (plan.Sample is not { KeyColumn: var name })
        {
            return;
        }

        FindColumn(name, typeof(string), false);
        if (!_columns.TryGetValue(name, out var column))
        {
            return;
        }

        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var row = 0; row < column.Length; row++)
        {
            if (column.KeyAt(row) is not string id || string.IsNullOrWhiteSpace(id))
            {
                Add(RunIssueCode.MissingRowId, Row(name, row), $"Row {row} has no ID.");
            }
            else if (!first.TryAdd(id, row))
            {
                Add(RunIssueCode.DuplicateRowId, Row(name, row), $"Rows {first[id]} and {row} have the same ID.");
            }
        }
    }

    private void CheckGrid()
    {
        if (plan.Sample?.Grid is not { } names)
        {
            if (request.ExpectedGrid is not null && plan.Sample is not null)
            {
                Add(RunIssueCode.UnexpectedGrid, "request.grid",
                    "The plan does not say which columns the grid describes. Add RequireBinomialGrid to its sample rule.");
            }

            return;
        }

        if (request.ExpectedGrid is not { } grid)
        {
            Add(RunIssueCode.ExpectedGridRequired, "request.grid",
                "Add the grid from the protocol of the study with WithExpectedGrid.");
            return;
        }

        var levels = plan.Description.Find(names.Group)!.Levels;
        foreach (var label in grid.Groups.Where(label => !levels.Contains(label)))
        {
            Add(RunIssueCode.UnexpectedLevel, $"request.grid.{label}", $"The grid has a group '{label}' that the plan does not list.");
        }

        if (!_columns.TryGetValue(names.Group, out var groups) || !_columns.TryGetValue(names.Age, out var ages) ||
            _wrongUnits.Contains(names.Age))
        {
            return;
        }

        // The value is the first row with the pair, or -1.
        var cells = grid.Cells().ToDictionary(cell => cell, _ => -1);
        var trials = _columns.GetValueOrDefault(names.Trials);
        for (var row = 0; row < data.RowCount; row++)
        {
            var age = ages.NumberAt(row);
            if (groups.KeyAt(row) is not string label || !double.IsFinite(age) || _unexpected.Contains(row))
            {
                continue;
            }

            var cell = (label, age);
            if (!cells.TryGetValue(cell, out var first))
            {
                Add(RunIssueCode.UnexpectedCell, $"data[{row}]", $"Row {row} has a pair of group and age that is not in the grid.",
                    observed: $"{names.Age} = {Text(age)}");
                continue;
            }

            if (first >= 0)
            {
                Add(RunIssueCode.DuplicateCell, $"data[{row}]", $"Rows {first} and {row} have the same group and age.",
                    observed: Describe(cell));
            }
            else
            {
                cells[cell] = row;
            }

            // CheckCounts reports a missing number.
            var count = trials?.NumberAt(row) ?? double.NaN;
            if (!double.IsNaN(count) && count != grid.TrialsPerCell)
            {
                Add(RunIssueCode.TrialCountMismatch, Row(names.Trials, row),
                    $"Row {row} ({Describe(cell)}) does not have the number of trials in the grid.",
                    grid.TrialsPerCell.ToString(CultureInfo.InvariantCulture), Text(count));
            }
        }

        foreach (var cell in grid.Cells().Where(cell => cells[cell] < 0))
        {
            Add(RunIssueCode.MissingCell, "data", $"The study has no row for {Describe(cell)}.", Describe(cell));
        }

        string Describe((string Group, double Age) cell) => $"{names.Group} = {cell.Group}, {names.Age} = {Text(cell.Age)}";
    }

    // Returns a function that completes the binding when the list of issues is final, or null if there is no design.
    private Func<ImmutableArray<RunIssue>, BoundAnalysis>? BindDesign()
    {
        RegressionSpec specification;
        try
        {
            // The snapshot has no categories, so only the levels in the plan decide the coding.
            ReadOnlyDataFrame frame = [.. plan.Description.Predictors.Select(predictor => predictor.Name)
                .Append(plan.Description.Successes).Append(plan.Description.Trials).Select(name => _columns[name].Series)];
            specification = plan.Formula.Bind(frame);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            Add(RunIssueCode.DesignUndefined, "plan.formula", $"The formula cannot be applied to the study. {e.Message}");
            return null;
        }

        var design = Estimability.Find(specification.Design);
        var estimands = ImmutableArray.CreateBuilder<BoundEstimand>();
        for (var i = 0; i < plan.Estimands.Count; i++)
        {
            if (BindEstimand(plan.Estimands[i], specification.Design, design) is { } quantity)
            {
                estimands.Add(quantity);
            }
        }

        return issues => new BoundAnalysis(plan, data, request, specification, design.Rank, estimands.DrainToImmutable(), issues);
    }

    private BoundEstimand? BindEstimand(Estimand quantity, DesignMatrix matrix, Estimability design)
    {
        var path = $"plan.estimands.{quantity.Id}";
        (string Part, Profile Profile, int[] Rows)[] sides =
        [
            ("first", quantity.First, FindRows(quantity.First)),
            ("second", quantity.Second, FindRows(quantity.Second)),
        ];

        // A prior or a straight line can give a number for a group that is not in the study. That is not evidence about it,
        // so this check comes first and no option turns it off.
        var hasGroups = true;
        foreach (var (part, profile, rows) in sides)
        {
            if (rows.Length == 0)
            {
                hasGroups = false;
                Add(RunIssueCode.MissingGroup, $"{path}.{part}", $"The study has no rows in the group of the profile ({profile}).");
            }
        }

        if (!hasGroups)
        {
            return null;
        }

        Contrast contrast;
        try
        {
            ReadOnlyDataFrame profiles = [.. plan.Description.Predictors.Select(predictor =>
                quantity.First.Find(predictor.Name)!.Append(quantity.Second.Find(predictor.Name)!).Series)];
            contrast = Contrast.Difference(matrix.Schema.Transform(profiles), 0, 1, quantity.Id);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        {
            Add(RunIssueCode.DesignUndefined, path, $"The formula cannot be applied to the profiles. {e.Message}");
            return null;
        }

        var weights = contrast.RowSpan(0);
        if (weights.IndexOfAnyExcept(0d) < 0 || !design.Contains(weights))
        {
            Add(RunIssueCode.EstimandUnsupported, path, string.Create(CultureInfo.InvariantCulture,
                $"The rows of the study cannot estimate '{quantity.Id}'. Only {design.Rank} of the {matrix.ColumnCount} ") +
                "columns of the design are independent. Permission to extrapolate does not change this.");
            return null;
        }

        var support = ImmutableArray.CreateBuilder<ProfileSupport>();
        foreach (var (part, profile, rows) in sides)
        {
            foreach (var predictor in plan.Description.Predictors.Where(predictor => predictor.IsNumeric))
            {
                var column = _columns[predictor.Name];
                var item = new ProfileSupport(profile, predictor.Name, profile.Find(predictor.Name)!.NumberAt(0),
                    rows.Min(column.NumberAt), rows.Max(column.NumberAt));
                support.Add(item);
                if (item.IsExtrapolated)
                {
                    var range = $"{Text(item.Minimum)} to {Text(item.Maximum)}";
                    Add(RunIssueCode.OutsideObservedRange, $"{path}.{part}.{predictor.Name}",
                        $"The profile ({profile}) is outside the range of '{predictor.Name}' in its group, which is {range}. " +
                        (quantity.AllowsExtrapolation ? "The plan permits this. Report it with the result."
                            : "Only a plan that uses AllowExtrapolation permits this."),
                        range, Text(item.Value), !quantity.AllowsExtrapolation);
                }
            }
        }

        return new BoundEstimand(quantity, contrast, support.DrainToImmutable());
    }

    // The rows with the same categories as the profile. If the formula has no category, that is every row.
    private int[] FindRows(Profile profile)
    {
        var categories = plan.Description.Predictors.Where(predictor => !predictor.IsNumeric)
            .Select(predictor => (Column: _columns[predictor.Name], Key: profile.Find(predictor.Name)!.KeyAt(0)!)).ToArray();
        return [.. Enumerable.Range(0, data.RowCount).Where(row =>
            Array.TrueForAll(categories, category => category.Key.Equals(category.Column.KeyAt(row))))];
    }
}
