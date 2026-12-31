// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Checks one study against a plan, and binds it if nothing is wrong.</summary>
internal sealed class PlanBinder
{
    // A grid can come from a file. Its cells are the product of two lists, and each message repeats a name, so a small file
    // could ask for more text than the memory can hold. This is enough for about 2,000 cells with short names.
    private const int MostListedText = 100_000;

    // PlanDifference.Find gives them all.
    private const int MostListedDifferences = 5;

    private readonly AnalysisPlan _plan;
    private readonly StudyData _data;
    private readonly RunRequest _request;
    private readonly Lazy<StudyFingerprint> _fingerprint;
    private readonly List<RunIssue> _issues = [];

    // The columns that the plan uses and the study has with the right type. A count or a level can have a mark in place of a
    // value. See CountColumn and PlanCategory.
    private readonly Dictionary<string, ReadOnlySeries> _columns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double[]> _numbers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int[]> _levels = new(StringComparer.Ordinal);
    private int[]? _successes;
    private int[]? _trials;
    private string?[]? _keys;
    private IReadOnlyList<PlanDifference> _planDifferences = [];

    // Every estimand asks about the same rows, and the factors take most of the time.
    private RowSpace? _rowSpace;

    private PlanBinder(AnalysisPlan plan, StudyData data, RunRequest request)
    {
        _plan = plan;
        _data = data;
        _request = request;
        _fingerprint = StudyFingerprint.For(plan, data);
    }

    private PlanFormula Formula => _plan.Description;

    private bool IsBlocked => _issues.Exists(issue => issue.StopsBinding);

    /// <returns>The check, and the binding if no issue stops it.</returns>
    public static (PlanCheck Check, BoundAnalysis? Bound) Evaluate(AnalysisPlan plan, StudyData data, RunRequest request)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);
        var binder = new PlanBinder(plan, data, request);
        var bound = binder.Bind();
        return (new PlanCheck([.. binder._issues]), bound);
    }

    private BoundAnalysis? Bind()
    {
        CheckPlan();
        CheckRequest();
        CheckReplay();
        CheckReanalysis();
        CheckParent();
        ReadColumns();
        CheckUnits();
        CheckKeys();
        CheckCounts();
        CheckInputs();
        CheckGrid();
        if (!IsBlocked)
        {
            CheckReplayedRows();
            CheckReanalyzedRows();
        }

        if (IsBlocked || BindFormula() is not { } specification)
        {
            return null;
        }

        ReportTransforms(specification);
        // A row with no trials says nothing about the model.
        var rows = Enumerable.Range(0, _data.RowCount).Where(row => _trials![row] > 0).ToArray();
        var groups = new RowGroups(Formula, rows, _levels, _numbers);
        var estimands = ResolveEstimands(specification, rows, groups);
        var population = _plan.Population is { } target ? ResolvePopulation(target, specification, rows, groups) : null;
        if (IsBlocked)
        {
            return null;
        }

        CheckReuse();
        return new BoundAnalysis(_plan, _data, _request, specification, [.. _keys!.Select(key => key!)], estimands, population, [.. _issues], _fingerprint);
    }

    private void CheckPlan()
    {
        foreach (var input in _plan.InputsWithoutUnit)
        {
            Add(new RunIssue(RunIssueCode.PlanIncomplete,
                $"The plan has no unit for '{input.Name}'. Add one with WithUnit, or \"1\" if the number has no unit.")
            { Column = input.Name });
        }

        if (_plan.Sample is null)
        {
            Add(new RunIssue(RunIssueCode.PlanIncomplete, "The plan has no sample rule. Add one with WithSample."));
        }

        if (_plan.Estimands.Count == 0 && _plan.Population is null)
        {
            Add(new RunIssue(RunIssueCode.PlanIncomplete, "The plan has no estimand. Add one with WithEstimand or WithPopulation."));
        }
    }

    private void CheckRequest()
    {
        var needsGrid = _plan.Sample?.GroupColumn is not null;
        if (needsGrid && _request.ExpectedGrid is null)
        {
            Add(new RunIssue(RunIssueCode.ExpectedGridRequired,
                "The plan needs the grid that this study planned. Add it to the request with WithExpectedGrid."));
        }
        else if (!needsGrid && _request.ExpectedGrid is not null)
        {
            Add(new RunIssue(RunIssueCode.ExpectedGridUnused,
                "The request has a grid, and the plan has no rule that uses it. Add RequireBinomialGrid to the plan, or remove the grid."));
        }
    }

    /// <summary>Compares the plan, the name of the study and the random streams with those of the earlier run.</summary>
    private void CheckParent()
    {
        if (_request.Parent is not { } parent)
        {
            return;
        }

        _planDifferences = PlanDifference.Find(parent.Plan, _plan);
        if (_planDifferences.Count == 0 && parent.PlanChange is not null)
        {
            Add(new RunIssue(RunIssueCode.PlanUnchanged,
                $"The request says why the plan was changed, and the plan is that of '{parent.StudyId}'. Leave out WithPlanChange."));
        }
        else if (_planDifferences.Count > 0)
        {
            var list = List(_planDifferences);
            Add(parent.PlanChange is null
                ? new RunIssue(RunIssueCode.PlanChangeUnexplained,
                    $"The study '{parent.StudyId}' that this one replicates had another plan. Use the plan in its record, or say why it was " +
                    $"changed with WithPlanChange. The differences: {list}.")
                : new RunIssue(RunIssueCode.PlanChanged,
                    $"The plan differs from that of '{parent.StudyId}', which the study replicates. Find out whether the two still answer " +
                    $"the same question before you compare them. The differences: {list}."));
        }

        if (_data.StudyId == parent.StudyId)
        {
            Add(new RunIssue(RunIssueCode.SameStudy,
                $"The study has the same name as the one that it replicates, '{parent.StudyId}'. Give a new study its own name. " +
                "For another version of the same study, use RunRequest.Original."));
        }

        // Many methods can repeat these two names, and a file can give them any length.
        var study = PlanText.Shorten(parent.StudyId);
        foreach (var (method, earlier, code) in parent.FindStreamIssues(_plan, _request.Seed))
        {
            var other = PlanText.Shorten(earlier.Id);
            Add(new RunIssue(code, code == RunIssueCode.StreamOverlap
                ? Invariant($"The method '{method.Id}' would draw some of the same random numbers as '{other}' did for '{study}', because both have the seed {parent.Seed}. Use another seed.")
                : $"The check cannot tell whether the method '{method.Id}' would draw some of the same random numbers as '{other}' did for " +
                  $"'{study}', because {WhyUnknown(method, earlier)}.")
            { MethodId = method.Id });
        }

        static string WhyUnknown(MethodSpec method, MethodSpec earlier) =>
            method.IsRandomized != earlier.IsRandomized ? "only one of the two plans says that this method draws any"
            : method.Streams is null ? "the plan does not say which ones it draws"
            : "the earlier plan does not say which ones that method drew";
    }

    internal static string List(IReadOnlyList<PlanDifference> differences)
    {
        var shown = string.Join("; ", differences.Take(MostListedDifferences));
        var more = differences.Count - MostListedDifferences;
        return more > 0 ? Invariant($"{shown}; and {more} more") : shown;
    }

    /// <summary>Compares the plan and the names of the study with those of the run that a replay repeats.</summary>
    private void CheckReplay()
    {
        if (_request.Replayed is not { } replayed)
        {
            return;
        }

        if (PlanDifference.Find(replayed.Plan, _plan) is { Count: > 0 } differences)
        {
            Add(new RunIssue(RunIssueCode.ReplayPlanChanged,
                $"A replay needs the plan in the record, and this one differs. The differences: {List(differences)}."));
        }

        if (_data.StudyId != replayed.StudyId || _data.Revision != replayed.Revision)
        {
            Add(new RunIssue(RunIssueCode.ReplayStudyChanged,
                $"A replay needs version '{replayed.Revision}' of the study '{replayed.StudyId}', and this is version '{_data.Revision}' of '{_data.StudyId}'."));
        }
    }

    /// <summary>Compares the rows with those of the run that a replay repeats. Each column has passed its checks.</summary>
    private void CheckReplayedRows()
    {
        if (_request.Replayed is { } replayed && _fingerprint.Value != replayed.Fingerprint)
        {
            var hasSameCells = replayed.Fingerprint.ObservedCells is { } cells && _fingerprint.Value.ObservedCells == cells;
            Add(new RunIssue(RunIssueCode.ReplayRowsChanged, hasSameCells
                ? "The grid counts match. Check for rows with other row keys, a different order or changes outside the grid."
                : "The rows are not those in the record. A replay needs the same values and row keys in the same order."));
        }
    }

    /// <summary>Compares the study, the plan and the seed with those of the run that a reanalysis follows.</summary>
    private void CheckReanalysis()
    {
        // A replay of a reanalysis repeats its record, which has passed these checks.
        if (_request is not { Reanalyzed: { } earlier, IsReplay: false })
        {
            return;
        }

        if (_data.StudyId != earlier.StudyId || _data.Revision != earlier.Revision)
        {
            Add(new RunIssue(RunIssueCode.ReanalysisStudyChanged,
                $"A reanalysis needs version '{earlier.Revision}' of the study '{earlier.StudyId}', and this is version '{_data.Revision}' of " +
                $"'{_data.StudyId}'. Use RunRequest.Replicate for an independent study, or RunRequest.Original for another version of the data."));
        }

        if (_request.Seed == earlier.Seed && PlanDifference.Find(earlier.Plan, _plan).Count == 0)
        {
            Add(new RunIssue(RunIssueCode.ReanalysisUnchanged,
                "The plan and the seed are those of the earlier run. Use RunRequest.Replay to repeat it, or change one of them."));
        }
    }

    /// <summary>Compares the rows with those of each run that a reanalysis follows, in the columns of the plan of that run.</summary>
    private void CheckReanalyzedRows()
    {
        if (_request is not { Reanalyzed: { } reanalyzed, IsReplay: false })
        {
            return;
        }

        foreach (var (plan, fingerprint) in reanalyzed.AllRows)
        {
            if (FindChange(plan, fingerprint) is { } change)
            {
                Add(new RunIssue(RunIssueCode.ReanalysisRowsChanged, change));
                return;
            }
        }

        string? FindChange(AnalysisPlan earlier, string fingerprint)
        {
            // A file can give the earlier plan names of any length.
            var name = PlanText.Shorten(earlier.Id);
            var rows = StudyFingerprint.HasSameColumns(earlier, _plan) ? _fingerprint.Value.Rows : StudyFingerprint.FindRows(earlier, _data);
            if (rows is null)
            {
                return $"A column that the earlier plan '{name}' used is missing, has a missing value or has another type, so the check cannot tell " +
                    "whether the rows are the same. Keep every column of the earlier plans in the study.";
            }

            if (rows != fingerprint)
            {
                return $"The rows are not those of the earlier run with the plan '{name}'. A reanalysis needs the same values and row keys in the same order.";
            }

            // The hash has the keys of the earlier column. The new plan can take its keys from another one.
            var (before, now) = (earlier.Sample!.KeyColumn, _plan.Sample!.KeyColumn);
            return before == now || StudyFingerprint.Labels(_data, before).SequenceEqual(_keys!, StringComparer.Ordinal) ? null
                : $"The row keys in '{now}' are not those that the earlier run with the plan '{name}' took from '{PlanText.Shorten(before)}'. A reanalysis needs the " +
                  "same row keys in the same order.";
        }
    }

    /// <summary>Compares the counts with those of the earlier study.</summary>
    private void CheckReuse()
    {
        if (_request.Parent is not { } parent)
        {
            return;
        }

        switch (parent.FindReuse(_fingerprint.Value.Rows, _fingerprint.Value.ObservedCells,
            ParentRun.CanCompareCells(_plan, _planDifferences)))
        {
            case RunIssueCode.SuspectedReuse:
                Add(new RunIssue(RunIssueCode.SuspectedReuse,
                    $"The study has the same counts as '{parent.StudyId}', which it replicates. It can be a copy, or the counts " +
                    "can be equal by chance. Find out which before you compare the two as independent studies."));
                break;
            case RunIssueCode.ReuseNotChecked:
                Add(new RunIssue(RunIssueCode.ReuseNotChecked,
                    _planDifferences.Count == 0
                        ? $"The plan has no grid, so the check cannot find a copy of '{parent.StudyId}' that has other row keys or another order."
                        : $"The two plans do not describe the same grid, so the check can miss a copy of '{parent.StudyId}'.",
                    isBlocking: false));
                break;
        }
    }

    private void ReadColumns()
    {
        if (_plan.Sample is { } sample && Find(sample.KeyColumn) is { } key)
        {
            _keys = SavedKeyType.TryReadLabels(key);
            if (_keys is null)
            {
                AddWrongType(sample.KeyColumn, "text, whole numbers or Boolean values");
            }
        }

        _successes = ReadCounts(Formula.Response.Successes);
        _trials = ReadCounts(Formula.Response.Trials);
        foreach (var input in Formula.Inputs)
        {
            if (Find(input.Name, isNumber: input is PlanNumber) is not { } series)
            {
                continue;
            }

            if (input is PlanNumber number && number.TryRead(series) is { } values)
            {
                _numbers.Add(input.Name, values);
            }
            else if (input is PlanCategory category && category.TryRead(series) is { } levels)
            {
                _levels.Add(input.Name, levels);
            }
            else
            {
                AddWrongType(input.Name, $"values of type {input.TypeName}");
            }
        }
    }

    private int[]? ReadCounts(CountColumn column)
    {
        if (Find(column.Name, isNumber: true) is not { } series)
        {
            return null;
        }

        var counts = column.TryRead(series);
        if (counts is null)
        {
            AddWrongType(column.Name, $"values of type {column.TypeName}");
        }

        return counts;
    }

    // A numeric column with a category set holds codes, and the formula would refuse it. The copy no longer has the set.
    private ReadOnlySeries? Find(string name, bool isNumber = false)
    {
        var found = _data.Find(name).ToArray();
        var problem = found.Length switch
        {
            0 => "The study has no column",
            1 when found[0].Values is null => "The study has a type that no plan can use in the column",
            1 when isNumber && found[0].WasCategorical => "The plan needs numbers, and the study has categories in the column",
            1 => null,
            _ => "The study has more than one column",
        };
        if (problem is not null)
        {
            Add(new RunIssue(RunIssueCode.ColumnUnavailable, $"{problem} '{name}'.") { Column = name });
            return null;
        }

        _columns[name] = found[0].Values!;
        return found[0].Values;
    }

    private void AddWrongType(string name, string expected) =>
        Add(new RunIssue(RunIssueCode.ColumnUnavailable,
            $"The plan needs {expected} in the column '{name}', and the study has {_columns[name].ItemType.Name}.")
        { Column = name });

    private void CheckUnits()
    {
        foreach (var (column, expected) in _plan.Units)
        {
            if (!_data.Units.TryGetValue(column, out var actual))
            {
                Add(new RunIssue(RunIssueCode.UnitMismatch,
                    $"The plan has '{column}' in {PlanText.Show(expected)}, and the study gives no unit. Declare it with WithUnit.")
                { Column = column });
            }
            else if (actual != expected)
            {
                Add(new RunIssue(RunIssueCode.UnitMismatch,
                    $"The plan has '{column}' in {PlanText.Show(expected)}, and the study has it in {PlanText.Show(actual)}. " +
                    "Convert the values before you create the study data.")
                { Column = column });
            }
        }
    }

    private void CheckKeys()
    {
        if (_keys is null)
        {
            return;
        }

        var column = _plan.Sample!.KeyColumn;
        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var row = 0; row < _keys.Length; row++)
        {
            if (_keys[row] is not { } key)
            {
                AddMissing(column, row);
            }
            else if (string.IsNullOrWhiteSpace(key))
            {
                // An empty cell in a text file often means that the key is missing.
                Add(new RunIssue(RunIssueCode.InvalidValue, Invariant($"Row {row} has a blank key in '{PlanText.Shorten(column)}'."))
                { Column = column, Row = row });
            }
            else if (!first.TryAdd(key, row))
            {
                Add(new RunIssue(RunIssueCode.DuplicateRowKey, Invariant(
                    $"Row {row} has the same key in '{PlanText.Shorten(column)}' as row {first[key]}."))
                { Column = column, Row = row });
            }
        }
    }

    private void CheckCounts()
    {
        CheckCounts(Formula.Response.Successes.Name, _successes);
        CheckCounts(Formula.Response.Trials.Name, _trials);
        for (var row = 0; _successes is not null && _trials is not null && row < _data.RowCount; row++)
        {
            if (_trials[row] >= 0 && _successes[row] > _trials[row])
            {
                Add(new RunIssue(RunIssueCode.InvalidValue, Invariant(
                    $"Row {row} has {_successes[row]} successes in {_trials[row]} trials."))
                { Column = Formula.Response.Successes.Name, Row = row });
            }
        }
    }

    private void CheckCounts(string column, int[]? counts)
    {
        for (var row = 0; row < counts?.Length; row++)
        {
            if (counts[row] == CountColumn.Missing)
            {
                AddMissing(column, row);
            }
            else if (counts[row] == CountColumn.Invalid)
            {
                Add(new RunIssue(RunIssueCode.InvalidValue, Invariant(
                    $"Row {row} needs a whole number from 0 to {int.MaxValue} in '{PlanText.Shorten(column)}'."))
                { Column = column, Row = row });
            }
        }
    }

    private void CheckInputs()
    {
        foreach (var input in Formula.Inputs)
        {
            if (_numbers.TryGetValue(input.Name, out var numbers))
            {
                for (var row = 0; row < numbers.Length; row++)
                {
                    if (double.IsNaN(numbers[row]))
                    {
                        AddMissing(input.Name, row);
                    }
                    else if (double.IsInfinity(numbers[row]))
                    {
                        Add(new RunIssue(RunIssueCode.InvalidValue, Invariant($"Row {row} needs a finite number in '{PlanText.Shorten(input.Name)}'."))
                        { Column = input.Name, Row = row });
                    }
                }
            }
            else if (_levels.TryGetValue(input.Name, out var levels))
            {
                for (var row = 0; row < levels.Length; row++)
                {
                    if (levels[row] == PlanCategory.Missing)
                    {
                        AddMissing(input.Name, row);
                    }
                    else if (levels[row] == PlanCategory.Unknown)
                    {
                        // Do not quote it. Text in the wrong column can be a name.
                        Add(new RunIssue(RunIssueCode.UnexpectedLevel, Invariant(
                            $"Row {row} has a value in '{PlanText.Shorten(input.Name)}' that is not a level in the plan."))
                        { Column = input.Name, Row = row });
                    }
                }
            }
        }
    }

    /// <summary>Compares the rows with the grid by group and value, in any order of the rows.</summary>
    private void CheckGrid()
    {
        if (_request.ExpectedGrid is not { } grid ||
            _plan.Sample is not { GroupColumn: { } groupColumn, ValueColumn: { } valueColumn, TrialsColumn: { } trialsColumn })
        {
            return;
        }

        var category = (PlanCategory)Formula.Find(groupColumn)!;
        var groups = new Dictionary<int, int>();
        var (listed, omitted) = (0L, 0);
        for (var i = 0; i < grid.Groups.Count; i++)
        {
            var level = category.FindText(grid.Groups[i]);
            if (level >= 0)
            {
                groups.Add(level, i);
            }
            else if (listed < MostListedText)
            {
                var issue = new RunIssue(RunIssueCode.UnexpectedLevel,
                    $"The expected grid has the group {PlanText.Show(grid.Groups[i])}, which is not a level of '{groupColumn}' in the plan.")
                { Column = groupColumn };
                Add(issue);
                listed += issue.Message.Length;
            }
            else
            {
                omitted++;
            }
        }

        if (omitted > 0)
        {
            Add(new RunIssue(RunIssueCode.UnexpectedLevel, Invariant(
                $"More groups of the expected grid are not levels of '{groupColumn}' in the plan. This list leaves out {omitted} of them."))
            { Column = groupColumn });
        }

        if (!_levels.TryGetValue(groupColumn, out var levels) || !_numbers.TryGetValue(valueColumn, out var numbers))
        {
            return;
        }

        // Compare with what the column can hold. If it holds the same number for two values of the grid, the first one takes
        // the rows and the second is a missing cell.
        var number = (PlanNumber)Formula.Find(valueColumn)!;
        var values = new Dictionary<double, int>(SeededEqualityComparer<double>.Instance);
        for (var i = 0; i < grid.Values.Count; i++)
        {
            // A large integer in a row can round to a double outside the range of its column.
            if (number.GridValue(grid.Values[i]) is { } value)
            {
                values.TryAdd(value, i);
            }
        }

        var firstRows = new Dictionary<(int Group, int Value), int>();
        for (var row = 0; row < levels.Length; row++)
        {
            // Another issue already covers a row with no usable group or value.
            if (levels[row] < 0 || !double.IsFinite(numbers[row]))
            {
                continue;
            }

            if (!groups.TryGetValue(levels[row], out var group) || !values.TryGetValue(numbers[row], out var value))
            {
                Add(new RunIssue(RunIssueCode.UnexpectedCell, Invariant(
                    $"Row {row} has {Cell(category.Show(levels[row]), numbers[row])}, which the expected grid does not have."))
                { Row = row });
                continue;
            }

            if (!firstRows.TryAdd((group, value), row))
            {
                Add(new RunIssue(RunIssueCode.DuplicateCell, Invariant(
                    $"Row {row} has {Cell(category.Show(levels[row]), numbers[row])}, and so does row {firstRows[(group, value)]}."))
                { Row = row });
            }

            if (_trials is not null && _trials[row] >= 0 && _trials[row] != grid.TrialsPerCell)
            {
                Add(new RunIssue(RunIssueCode.TrialCountMismatch, Invariant(
                    $"Row {row} has {_trials[row]} trials, and the expected grid has {grid.TrialsPerCell} in each cell."))
                { Column = trialsColumn, Row = row });
            }
        }

        listed = 0;
        var missing = ((long)grid.Groups.Count * grid.Values.Count) - firstRows.Count;
        for (var i = 0; i < grid.Groups.Count && missing > 0; i++)
        {
            for (var j = 0; j < grid.Values.Count && missing > 0; j++)
            {
                if (firstRows.ContainsKey((i, j)))
                {
                    continue;
                }

                if (listed >= MostListedText)
                {
                    Add(new RunIssue(RunIssueCode.MissingCell, Invariant(
                        $"More cells of the expected grid have no row. This list leaves out {missing} of them.")));
                    return;
                }

                var issue = new RunIssue(RunIssueCode.MissingCell, $"No row has {Cell(PlanText.Show(grid.Groups[i]), grid.Values[j])}.");
                Add(issue);
                listed += issue.Message.Length;
                missing--;
            }
        }

        string Cell(string group, double value) =>
            $"'{PlanText.Shorten(groupColumn)}' = {group} and '{PlanText.Shorten(valueColumn)}' = {PlanText.Show(value)}";
    }

    private RegressionSpec? BindFormula()
    {
        try
        {
            return _plan.Formula.Bind(ReadOnlyDataFrame.Create(
                Formula.Inputs.Select(input => input.Name).Append(Formula.Response.Successes.Name).Append(Formula.Response.Trials.Name)
                    .Select(name => _columns[name]).ToArray()));
        }
        catch (Exception exception) when (exception is ArgumentException or OverflowException)
        {
            // The checks above leave little to go wrong. One case is a divisor learned from a column that does not vary.
            Add(new RunIssue(RunIssueCode.DesignUnavailable,
                $"The columns of the model cannot be calculated from this study. {exception.Message}"));
            return null;
        }
    }

    private void ReportTransforms(RegressionSpec specification)
    {
        var inputs = specification.Design.Schema.Inputs;
        for (var i = 0; i < inputs.Count; i++)
        {
            if (Formula.Inputs[i] is not PlanNumber { IsLearned: true } number)
            {
                continue;
            }

            var (center, divisor) = number.FindTransform(inputs[i]);
            var learned = !number.Scale.Learn ? $"center of '{number.Name}' from each study, and this one gives {PlanText.Show(center)}"
                : !number.Center.Learn ? $"divisor of '{number.Name}' from each study, and this one gives {PlanText.Show(divisor)}"
                : $"center and divisor of '{number.Name}' from each study, and this one gives {PlanText.Show(center)} and {PlanText.Show(divisor)}";
            Add(new RunIssue(RunIssueCode.TransformLearned,
                $"The plan learns the {learned}. A coefficient can mean something else in another study. The estimands keep their " +
                "meaning, but the same prior on the coefficients can be another prior on them. Compare their UnitPriorVariance.",
                isBlocking: false)
            { Column = number.Name });
        }
    }

    private BoundPopulation? ResolvePopulation(PopulationTarget target, RegressionSpec specification, int[] rows, RowGroups groups)
    {
        try
        {
            var columns = Formula.Inputs.Select(input => input.CreateColumn(
                target.Cells.Select(cell => cell.Profile.Find(input.Name)!).ToArray())).ToArray();
            // An intercept-only formula still needs a row for every cell.
            if (columns.Length == 0)
            {
                columns = [ReadOnlySeries.Create(new int[target.Cells.Count], "cell")];
            }

            var design = specification.Design.Schema.Transform(ReadOnlyDataFrame.Create(columns));
            _rowSpace ??= new RowSpace(specification.Design, rows);
            var support = new ProfileSupport[target.Cells.Count];
            for (var i = 0; i < support.Length; i++)
            {
                support[i] = groups.Find(target.Cells[i].Profile);
                ReportSupport(target.Id, target.AllowsExtrapolation, Invariant($"cell {i + 1}"), support[i]);

                // The logit of a zero design row is known exactly, even for a rank-deficient fit.
                var row = design.RowSpan(i);
                if (row.ContainsAnyExcept(0.0) && !_rowSpace.Contains(Contrast.Linear(design.Schema, row)))
                {
                    Add(new RunIssue(RunIssueCode.EstimandUnsupported,
                        Invariant($"The rows do not determine the logit of cell {i + 1} of '{PlanText.Shorten(target.Id)}'."))
                    { EstimandId = target.Id });
                }
            }

            return new BoundPopulation(_plan, specification, design, support);
        }
        catch (Exception exception) when (exception is ArgumentException or OverflowException)
        {
            Add(new RunIssue(RunIssueCode.EstimandUnsupported,
                $"The profiles of {PlanText.Show(target.Id)} cannot be expressed in the design. {exception.Message}")
            { EstimandId = target.Id });
            return null;
        }
    }

    private BoundEstimand[] ResolveEstimands(RegressionSpec specification, int[] rows, RowGroups groups)
    {
        var observed = _levels.ToDictionary(item => item.Key, item => rows.Select(row => item.Value[row]).ToHashSet(), StringComparer.Ordinal);
        var resolved = new List<BoundEstimand>();
        foreach (var estimand in _plan.Estimands)
        {
            if (AllGroupsObserved(estimand, observed) && FindContrast(estimand, specification, rows) is { } contrast)
            {
                var bound = new BoundEstimand(estimand, contrast, groups.Find(estimand.First), groups.Find(estimand.Second));
                ReportSupport(estimand.Id, estimand.AllowsExtrapolation, "first", bound.First);
                ReportSupport(estimand.Id, estimand.AllowsExtrapolation, "second", bound.Second);
                resolved.Add(bound);
            }
        }

        return [.. resolved];
    }

    private bool AllGroupsObserved(Estimand estimand, Dictionary<string, HashSet<int>> observed)
    {
        var complete = true;
        foreach (var category in Formula.Inputs.OfType<PlanCategory>())
        {
            int[] needed = [category.LevelOf(estimand.First.Find(category.Name)!), category.LevelOf(estimand.Second.Find(category.Name)!)];
            foreach (var level in needed.Distinct().Where(level => !observed[category.Name].Contains(level)))
            {
                complete = false;
                Add(new RunIssue(RunIssueCode.RequiredGroupMissing,
                    $"No row with trials has '{PlanText.Shorten(category.Name)}' = {category.Show(level)}, " +
                    $"which the estimand '{PlanText.Shorten(estimand.Id)}' needs.")
                { Column = category.Name, EstimandId = estimand.Id });
            }
        }

        return complete;
    }

    private Contrast? FindContrast(Estimand estimand, RegressionSpec specification, int[] rows)
    {
        try
        {
            var profiles = specification.Design.Schema.Transform(ReadOnlyDataFrame.Create(
                Formula.Inputs.Select(input => input.CreateColumn(estimand.First.Find(input.Name)!, estimand.Second.Find(input.Name)!)).ToArray()));
            var contrast = Contrast.Difference(profiles, 0, 1, estimand.Id);
            _rowSpace ??= new RowSpace(specification.Design, rows);
            if (_rowSpace.Contains(contrast))
            {
                return contrast;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or OverflowException)
        {
            Add(new RunIssue(RunIssueCode.EstimandUnsupported,
                $"The profiles of the estimand '{estimand.Id}' are too large for the design. {exception.Message}")
            { EstimandId = estimand.Id });
            return null;
        }

        Add(new RunIssue(RunIssueCode.EstimandUnsupported,
            $"The rows do not determine the estimand '{estimand.Id}'. Other values of the coefficients fit the rows equally well and " +
            "give another estimate.")
        { EstimandId = estimand.Id });
        return null;
    }

    private void ReportSupport(string id, bool allowsExtrapolation, string position, ProfileSupport support)
    {
        var decision = allowsExtrapolation ? "The plan allows this." : "The plan does not allow this.";
        if (support.RowCount == 0)
        {
            Add(new RunIssue(RunIssueCode.OutsideObservedRange,
                $"No row with trials has every category of the {position} profile of '{PlanText.Shorten(id)}', which is {support.Profile}. {decision}",
                !allowsExtrapolation)
            { EstimandId = id });
        }

        foreach (var range in support.Ranges.Where(range => !range.IsObserved))
        {
            Add(new RunIssue(RunIssueCode.OutsideObservedRange,
                $"The {position} profile of '{PlanText.Shorten(id)}' has '{PlanText.Shorten(range.Column)}' = {PlanText.Show(range.Value)}. " +
                $"The rows with its categories go from {PlanText.Show(range.Minimum)} to {PlanText.Show(range.Maximum)}. {decision}", !allowsExtrapolation)
            { Column = range.Column, EstimandId = id });
        }
    }

    // A plan can supply a long name once. Keep it in the issue, but avoid copying it into a message for every row or cell.
    private void AddMissing(string column, int row) =>
        Add(new RunIssue(RunIssueCode.MissingValue, Invariant($"Row {row} has no value in '{PlanText.Shorten(column)}'."))
        { Column = column, Row = row });

    private void Add(RunIssue issue) => _issues.Add(issue);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
