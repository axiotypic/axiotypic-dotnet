// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Gets the priors in parameter order, even if the density has factors of the caller's own.</summary>
    internal IReadOnlyList<ParameterPrior> DeclaredPriors { get; init; } = [];

    /// <inheritdoc cref="Model.LogLikelihood(Posterior, string, string, CancellationToken)"/>
#pragma warning disable RS0026 // The type of the third argument separates the overloads. A bare `default` is a token, as before.
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name, string averageOver,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(averageOver);
        return AverageOver(source, name, [averageOver], 1, cancellationToken);
    }

    /// <inheritdoc cref="Model.LogLikelihood(Posterior, string, IReadOnlyList{string}, int, CancellationToken)"/>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name, IReadOnlyList<string> averageOver,
        int workers = 1, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(averageOver);
        string[] effects = [.. averageOver];
        if (effects.Length is 0 or > 2)
        {
            throw new ArgumentException($"Name one or two effects, not {effects.Length}. The number of points in the average " +
                "grows quickly with each effect.", nameof(averageOver));
        }

        if (Array.Exists(effects, string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("The name of an effect is missing.", nameof(averageOver));
        }

        // One name can stand for two parameters, so a repeated name can look like two effects later.
        if (effects.Length == 2 && effects[0] == effects[1])
        {
            throw new ArgumentException($"'{effects[0]}' is named twice. Name it once, or name two different effects.",
                nameof(averageOver));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        return AverageOver(source, name, effects, workers, cancellationToken);
    }

    private PointwiseLogLikelihood AverageOver(Posterior source, string name, string[] averageOver, int workers,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckTrainingData(source);
        CheckDensity(source);
        var observed = FindObserved(name);
        if (observed.Terms.Process is not null || observed.Terms.Multivariate is not null)
        {
            throw new ArgumentException($"The rows of '{name}' have one joint distribution for several values. " +
                "An average over an effect needs one value per row.", nameof(name));
        }

        var effects = FindEffects(observed, averageOver, cancellationToken);
        var inputs = Bind(source, cancellationToken);
        var plan = new GroupPlan(this, observed, effects);
        Func<DrawAverage> create;
        if (effects.Length == 1)
        {
            var widths = GroupAverage.Spread(source, inputs[effects[0].Parameter], effects[0].Keys);
            create = () => new GroupAverage(plan, widths);
        }
        else
        {
            var spread = GroupPairAverage.Spread(source, inputs, effects);
            var rows = new RowSchedule(plan);
            create = () => new GroupPairAverage(plan, spread, rows);
        }

        var values = AverageDraws(source, inputs, plan, create, workers, cancellationToken);
        return PointwiseLogLikelihood.ForGroups(source, observed, values, plan.Map, effects[0].Keys);
    }

    // Finds the parameters to average over and the element of each that belongs to each group. A new group has no answers of
    // its own, so its effects must have their declared prior. Refuse any model where something else depends on the effects.
    private GroupedEffect[] FindEffects(ObservedFactor observed, string[] averageOver, CancellationToken token)
    {
        var terms = observed.Terms.Unnamed;
        var order = Order([terms]);
        var parameters = FindNormalParameters(averageOver);
        var elements = new int[parameters.Length][];
        for (var i = 0; i < parameters.Length; i++)
        {
            var (parameter, name) = parameters[i];
            if (!ElementDependencies.Sources(order, Parameters[parameter].Offset).TryGetValue(terms, out var used))
            {
                throw new ArgumentException($"No row of '{observed.Name}' depends on '{name}'.", nameof(averageOver));
            }

            for (var row = 0; row < used.Length; row++)
            {
                if (used[row] < 0)
                {
                    throw new ArgumentException(used[row] == ElementDependencies.None
                        ? $"Row {row} of '{observed.Name}' does not depend on '{name}'" + (parameters.Length == 1
                            ? ", so it belongs to no group." : ". Each row needs one value of each effect.")
                        : $"Row {row} of '{observed.Name}' depends on more than one value of '{name}'. Each row needs one group.",
                        nameof(averageOver));
                }
            }

            elements[i] = used;
        }

        // The rows of a group share one value of each effect.
        var (map, keys) = PointwiseLogLikelihood.Partition(elements[0]);
        var effects = new GroupedEffect[parameters.Length];
        effects[0] = new GroupedEffect(parameters[0].Parameter, parameters[0].Name, map, keys);
        if (parameters.Length == 2)
        {
            var (otherMap, otherKeys) = PointwiseLogLikelihood.Partition(elements[1]);
            var row = map.AsSpan().CommonPrefixLength(otherMap);
            if (row < map.Length)
            {
                throw new ArgumentException($"Row {row} of '{observed.Name}' uses '{parameters[0].Name}[{elements[0][row]}]' and " +
                    $"'{parameters[1].Name}[{elements[1][row]}]', but an earlier row uses only one of them. Both effects must " +
                    "have the same groups.", nameof(averageOver));
            }

            effects[1] = new GroupedEffect(parameters[1].Parameter, parameters[1].Name, map, otherKeys);
        }

        CheckOtherEffects(ElementDependencies.Users(order, terms, map), observed, effects, nameof(averageOver), ReadsOwnValue);
        CheckPriors(observed, effects, nameof(averageOver));
        CheckOtherFactors(terms, observed, effects, nameof(averageOver));
        return effects;

        // Whether the rows of any group use the value that another effect has for that same group.
        bool ReadsOwnValue(Expr node, OtherEffect other, int[] groups)
        {
            foreach (var effect in effects)
            {
                for (var g = 0; g < effect.Keys.Length; g++)
                {
                    var element = FindSameGroup(Parameters[effect.Parameter].Dimension, effect.Keys[g], other.Groups);
                    if (element < 0)
                    {
                        continue;
                    }

                    // A set of proportions has one coordinate fewer than it has shares, so the last share uses the
                    // coordinate before it.
                    var start = Math.Min(element * other.Width, groups.Length - other.Width);
                    var own = groups.AsSpan(start, other.Width);
                    if (own.Contains(g))
                    {
                        return true;
                    }

                    // If several groups use the value, look at the rows of this group alone. In a sum over all groups, for
                    // example, each group also uses its own value.
                    token.ThrowIfCancellationRequested();
                    if (own.Contains(ElementDependencies.Several) && ElementDependencies.Users(order, terms,
                        Array.ConvertAll(map, group => group == g ? g : ElementDependencies.None))[node].AsSpan(start, other.Width).Contains(g))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    // Finds what a node holds if it can have separate values for the groups and is not an effect to average over. Proportions
    // by group list the categories of each group. Effects that add up to zero are a calculation, and no parameter of theirs
    // belongs to one group.
    private OtherEffect? FindOther(Expr node, GroupedEffect[] effects)
    {
        if (node.Operation != Operation.Parameter)
        {
            return Outputs.FirstOrDefault(output => output.IsZeroSum && output.Expression.Unnamed == node) is { } output
                ? new OtherEffect(output.Name, output.Dimension, 1, IsZeroSum: true) : null;
        }

        if (IsEffect(node, effects))
        {
            return null;
        }

        var parameter = Parameters.First(block => block.Offset == node.Offset);
        return parameter.ProportionGroups is { } groups
            ? new OtherEffect(parameter.Name, Dimension.ForGroups(groups), parameter.Length / groups.Count)
            : new OtherEffect(parameter.Name, parameter.Dimension, 1);
    }

    // Finds the element of another dimension for the same group, or -1. The dimensions need the same name and length. The
    // keys of the groups can have another order.
    private static int FindSameGroup(Dimension? dimension, int element, Dimension? other)
    {
        if (!HasSameGroups(dimension, other))
        {
            return -1;
        }

        if (dimension!.ElementLabel(element) is not { } label || other!.ElementLabel(element) is not { } same || same == label)
        {
            return element;
        }

        return Enumerable.Range(0, other.Length).FirstOrDefault(i => other.ElementLabel(i) == label, -1);
    }

    private static bool HasSameGroups(Dimension? first, Dimension? second) =>
        first is not null && second is not null && first.Name == second.Name && first.Length == second.Length;

    // Each name can be a parameter itself or a calculation, such as a standard deviation times a standard normal value.
    // Averaging over the parameters gives the same result for both. A calculation can also need two parameters. If a level
    // and a slope are correlated, the slope can depend on the standard normal values of both.
    private (int Parameter, string Name)[] FindNormalParameters(string[] averageOver)
    {
        var parameters = new List<(int Parameter, string Name)>();
        foreach (var name in averageOver)
        {
            var found = Enumerable.Range(0, Parameters.Count).Where(i => Parameters[i].Name == name).ToArray();
            if (found.Length == 0)
            {
                var output = Outputs.FirstOrDefault(output => output.Name == name)
                    ?? throw new ArgumentException($"The model has no parameter or calculation named '{name}'.", nameof(averageOver));
                var expression = output.Expression.Unnamed;
                var order = Order([expression]);
                // Each value of the calculation must have its own element. Other parameters can add the same number to several.
                found = [.. Enumerable.Range(0, Parameters.Count).Where(i => Parameters[i].Length > 1
                    && ElementDependencies.Sources(order, Parameters[i].Offset).TryGetValue(expression, out var elements)
                    && elements.All(element => element >= 0) && elements.Distinct().Count() == elements.Length)];
                if (found.Length == 0)
                {
                    throw new ArgumentException($"'{name}' does not have a value of its own for each group. Name the parameter " +
                        "to average over.", nameof(averageOver));
                }

                if (found.Length > averageOver.Length)
                {
                    throw new ArgumentException($"'{name}' has several values for each group: {Quote(found.Select(i => Parameters[i].Name))}. " +
                        (averageOver.Length == 1 && found.Length == 2 ? "Name both effects to average over them together."
                            : "The average can use one or two effects with one value for each group."), nameof(averageOver));
                }
            }

            // Name an effect as the caller did, unless that name covers two.
            int[] added = [.. found.Where(i => !parameters.Exists(known => known.Parameter == i))];
            foreach (var i in added)
            {
                var label = added.Length == 1 ? name : Parameters[i].Name;
                if (Parameters[i].Length == 1)
                {
                    throw new ArgumentException($"'{label}' is a single value. Name an effect with one value for each group.", nameof(averageOver));
                }

                if (DeclaredPriors[i].Distribution is not Normal)
                {
                    throw new ArgumentException($"'{Parameters[i].Name}' does not have a normal prior.", nameof(averageOver));
                }

                parameters.Add((i, label));
            }
        }

        // The first effect gives each group its number. In the order of the model, that does not depend on the order of the names.
        return parameters.Count == averageOver.Length ? [.. parameters.OrderBy(p => p.Parameter)] : throw new ArgumentException(parameters.Count == 1
            ? $"{Quote(averageOver)} are the same effect. Name it once, or name two different effects."
            : $"{Quote(averageOver)} use more than two values for each group: {Quote(parameters.Select(p => Parameters[p.Parameter].Name))}. " +
                "The average can use one or two effects with one value for each group.", nameof(averageOver));

        static string Quote(IEnumerable<string> names) => string.Join(", ", names.Select(name => $"'{name}'"));
    }

    // A new group would also need a new value of any other effect that has separate values for the groups. There are two
    // signs of that. Each value is used by one group only. Or the other effect has the same dimension. The second
    // sign also works if just one group has rows, or if a total over all groups makes each group use every value. If the
    // labels show which effect belongs to which group, the second sign alone decides for effects that add up to zero. Each
    // person can rate one other, for example, and then each value is used by one group but is not its own.
    private void CheckOtherEffects(Dictionary<Expr, int[]> users, ObservedFactor observed, GroupedEffect[] effects,
        string argument, Func<Expr, OtherEffect, int[], bool> hasSameGroups)
    {
        foreach (var (node, groups) in users)
        {
            if (FindOther(node, effects) is not { } other)
            {
                continue;
            }

            var isSplit = !groups.Contains(ElementDependencies.Several) && groups.Where(group => group >= 0).Distinct().Skip(1).Any();
            if ((isSplit && !(other.IsZeroSum && HasLabelsOf(effects, other.Groups))) || hasSameGroups(node, other, groups))
            {
                throw new ArgumentException($"'{observed.Name}' also depends on '{other.Name}', which has " + (other.IsZeroSum
                    ? $"effects that add up to zero over the groups of {Describe(effects)}. A new group has no such effect. Use " +
                        "independent effects for groups that are a sample."
                    : $"separate values for the groups of {Describe(effects)}. " + (effects.Length == 1 ? "Name both effects to average over them together."
                        : "The average can use one or two effects with one value for each group.")), argument);
            }
        }
    }

    // Whether labels show which element of another dimension belongs to each group.
    private bool HasLabelsOf(GroupedEffect[] effects, Dimension? other) => Array.TrueForAll(effects, effect =>
    {
        var dimension = Parameters[effect.Parameter].Dimension;
        return HasSameGroups(dimension, other) && Array.TrueForAll(effect.Keys, key =>
            dimension!.ElementLabel(key) is { } label && Enumerable.Range(0, other!.Length).Any(i => other.ElementLabel(i) == label));
    });

    // The prior of one effect can depend on the other effect of the same group, as in a normal distribution with a
    // correlation. It cannot depend on the effects of other groups, or on a third parameter that a new group would need.
    private void CheckPriors(ObservedFactor observed, GroupedEffect[] effects, string argument)
    {
        foreach (var effect in effects)
        {
            // A group without rows gets a number of its own, after the others. The prior must also be independent for that one.
            var groups = GroupOfElement(effect);
            var next = effect.Keys.Length;
            for (var i = 0; i < groups.Length; i++)
            {
                groups[i] = groups[i] == ElementDependencies.None ? next++ : groups[i];
            }

            var prior = (Normal)DeclaredPriors[effect.Parameter].Distribution!;
            foreach (var input in (ReadOnlySpan<Expr>)[prior.Mean.Unnamed, prior.StandardDeviation.Unnamed])
            {
                // An input with one value is common to all groups.
                int[] labels = input.Length == groups.Length ? groups : [ElementDependencies.Several];
                var users = ElementDependencies.Users(Order([input]), input, labels);
                CheckOtherEffects(users, observed, effects, argument, (_, other, _) =>
                    effects.Any(known => HasSameGroups(Parameters[known.Parameter].Dimension, other.Groups)));
                foreach (var (node, used) in users.Where(user => IsEffect(user.Key, effects)))
                {
                    var other = effects.First(other => Parameters[other.Parameter].Offset == node.Offset);
                    var own = GroupOfElement(other);
                    for (var i = 0; i < own.Length; i++)
                    {
                        var bothWithoutRows = own[i] == ElementDependencies.None && used[i] >= effect.Keys.Length;
                        if (used[i] != ElementDependencies.None && used[i] != own[i] && !bothWithoutRows)
                        {
                            throw new ArgumentException($"The prior of '{effect.Name}' for one group depends on '{other.Name}[{i}]', " +
                                "which belongs to another group. The average needs groups that are independent.", argument);
                        }
                    }
                }
            }
        }

        int[] GroupOfElement(GroupedEffect effect)
        {
            var groups = new int[Parameters[effect.Parameter].Length];
            Array.Fill(groups, ElementDependencies.None);
            for (var g = 0; g < effect.Keys.Length; g++)
            {
                groups[effect.Keys[g]] = g;
            }

            return groups;
        }
    }

    // The density adds up its factors. Only the priors of the effects and this response can depend on the effects.
    private void CheckOtherFactors(Expr terms, ObservedFactor observed, GroupedEffect[] effects, string argument)
    {
        var root = _steps[^1].Node;
        var order = Order([root]);
        var dependent = Dependent(order, effects);
        var priors = Array.ConvertAll(effects, effect => DeclaredPriors[effect.Parameter].Density!.Unnamed);
        var pending = new Stack<Expr>([root]);
        while (pending.TryPop(out var factor))
        {
            if (!dependent.Contains(factor) || priors.Contains(factor)
                || (factor.Operation == Operation.Sum && factor.Left == terms))
            {
                continue;
            }

            if (factor.Operation != Operation.Add)
            {
                throw new ArgumentException($"Another response, prior or factor of the density also depends on {Describe(effects)}. " +
                    $"The average over a new group would leave that out, so it is wrong for '{observed.Name}'.", argument);
            }

            pending.Push(factor.Left!);
            pending.Push(factor.Right!);
        }
    }

    private static string Describe(GroupedEffect[] effects) => string.Join(" and ", effects.Select(effect => $"'{effect.Name}'"));

    private bool IsEffect(Expr node, GroupedEffect[] effects) =>
        node.Operation == Operation.Parameter && Array.Exists(effects, effect => Parameters[effect.Parameter].Offset == node.Offset);

    private HashSet<Expr> Dependent(IEnumerable<Expr> order, GroupedEffect[] effects)
    {
        var dependent = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        foreach (var node in order)
        {
            if (IsEffect(node, effects)
                || (node.Left is { } left && dependent.Contains(left)) || (node.Right is { } right && dependent.Contains(right)))
            {
                dependent.Add(node);
            }
        }

        return dependent;
    }

    // Averages every draw. Each worker takes one draw at a time, and no draw uses the result of another, so the values have
    // the same bits for any number of workers.
    private double[] AverageDraws(Posterior source, VariableDraws[] inputs, GroupPlan plan, Func<DrawAverage> create,
        int workers, CancellationToken token)
    {
        var groups = plan.Effects[0].Keys.Length;
        var draws = checked(source.Chains * source.Draws);
        var values = new double[checked(draws * groups)];
        var gate = new Lock();
        var taken = 0;
        var firstFailed = draws;
        var failedGroup = -1;
        workers = Math.Min(workers, draws);
        if (workers == 1)
        {
            Work();
        }
        else
        {
            var options = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = token };
            Parallel.For(0, workers, options, _ => Work());
        }

        if (firstFailed < draws)
        {
            var where = string.Join(" and ", plan.Effects.Select(effect =>
                $"'{Parameters[effect.Parameter].Name}[{effect.Keys[failedGroup]}]'"));
            throw new ArithmeticException($"The average of '{plan.Observed.Name}' over {where} did not settle at chain " +
                $"{firstFailed / source.Draws}, draw {firstFailed % source.Draws}. Its likelihood can have a jump or several " +
                "separate peaks.");
        }

        return values;

        void Work()
        {
            DrawAverage? average = null;
            var position = new double[CoordinateCount];
            // The draws are taken in order. So when one fails, another worker has already taken every earlier draw, and the
            // error always names the first that fails.
            for (var draw = Take(); draw < Volatile.Read(ref firstFailed); draw = Take())
            {
                token.ThrowIfCancellationRequested();
                average ??= create();
                RestorePosition(inputs, position, draw / source.Draws, draw % source.Draws);
                var failed = average.Average(position, values.AsSpan(draw * groups, groups), token);
                if (failed >= 0)
                {
                    lock (gate)
                    {
                        if (draw < firstFailed)
                        {
                            failedGroup = failed;
                            Volatile.Write(ref firstFailed, draw);
                        }
                    }
                }
            }
        }

        int Take() => Interlocked.Increment(ref taken) - 1;
    }

    /// <summary>An effect with one value for each group.</summary>
    /// <param name="Parameter">The position of the effect in the parameters.</param>
    /// <param name="Name">The name that messages use.</param>
    /// <param name="Map">The position of the group of each row in the keys.</param>
    /// <param name="Keys">The element of the effect for each group with rows, in the order of their first rows.</param>
    private sealed record GroupedEffect(int Parameter, string Name, int[] Map, int[] Keys);

    /// <summary>Values that can belong to the groups and that the caller did not name.</summary>
    /// <param name="Name">The name of the parameter or calculation.</param>
    /// <param name="Groups">The dimension of the groups that have separate values, if any.</param>
    /// <param name="Width">The number of values for each group.</param>
    /// <param name="IsZeroSum">Whether the values of all groups add up to zero.</param>
    private sealed record OtherEffect(string Name, Dimension? Groups, int Width, bool IsZeroSum = false);

    /// <summary>What the averages of all draws share. It does not change after construction, so all workers can use it.</summary>
    private sealed class GroupPlan
    {
        internal GroupPlan(CompiledModel model, ObservedFactor observed, GroupedEffect[] effects)
        {
            Observed = observed;
            Effects = effects;
            Offsets = Array.ConvertAll(effects, effect => model.Parameters[effect.Parameter].Offset);
            Priors = Array.ConvertAll(effects, effect => (Normal)model.DeclaredPriors[effect.Parameter].Distribution!);
            Roots = [observed.Terms.Unnamed, .. Priors.SelectMany(prior => (Expr[])[prior.Mean.Unnamed, prior.StandardDeviation.Unnamed])];
            Steps = CompileSteps(Roots, out var size, out _, out var results);
            (Size, Results) = (size, results);
            var dependent = model.Dependent(Steps.Select(step => step.Node), effects);
            Dependent = [.. Steps.Where(step => dependent.Contains(step.Node))];
        }

        internal ObservedFactor Observed { get; }
        internal GroupedEffect[] Effects { get; }

        /// <summary>Gets the position of the group of each row in the keys of an effect.</summary>
        internal int[] Map => Effects[0].Map;

        /// <summary>Gets the first coordinate of each effect.</summary>
        internal int[] Offsets { get; }

        internal Normal[] Priors { get; }

        /// <summary>Gets the terms of the rows, and then the mean and the standard deviation of each effect.</summary>
        internal Expr[] Roots { get; }

        internal Step[] Steps { get; }

        /// <summary>Gets the steps that need another run when an effect changes.</summary>
        internal Step[] Dependent { get; }

        /// <summary>Gets the length of the workspace.</summary>
        internal int Size { get; }

        /// <summary>Gets where the workspace holds the values of each root.</summary>
        internal int[] Results { get; }
    }

    /// <summary>The averages of all groups at one draw. Each worker has its own.</summary>
    private abstract class DrawAverage
    {
        /// <summary>Writes the logarithm of each average. Returns the first group without an accurate result, or -1.</summary>
        internal abstract int Average(double[] position, Span<double> result, CancellationToken token);
    }

    /// <summary>Averages the likelihood of all rows of each group over a normal effect, one draw at a time.</summary>
    /// <remarks>
    /// <para>
    /// The integral over the effect becomes a sum at equal steps on both sides of the peak. For a smooth function that
    /// falls to zero on both sides, the error of this sum falls exponentially as the steps get smaller. See Trefethen and
    /// Weideman (2014), https://doi.org/10.1137/130932132. The calculation halves the steps until that changes the
    /// logarithm by no more than <see cref="Tolerance"/>. So it needs no number of points from the caller, and it can say
    /// when it failed.
    /// </para>
    /// <para>
    /// No row depends on two groups. One pass over the rows can therefore give every group a point of its own.
    /// </para>
    /// </remarks>
    private sealed class GroupAverage : DrawAverage
    {
        // Halve the steps until that changes the logarithm by no more than this.
        private const double Tolerance = 1e-6;

        // The first step, in standard deviations of a normal curve with the same peak. For a normal curve, the sum with
        // steps twice as large already has a relative error of 2e-6, and this one of 3e-24.
        private const double FirstStep = 0.6;

        // Stop where the function is below exp(-23), or 1e-10, of its peak.
        private const double Negligible = 23;

        // The number of looks at the peak that ask for a close fit.
        private const int CloseSearches = 5;

        private const int MaximumSearches = 100;
        private const int MaximumSteps = 2000;
        private const int MaximumHalvings = 12;

        private static readonly double s_logRootTwoPi = 0.5 * Math.Log(2 * Math.PI);

        private readonly GroupPlan _plan;
        private readonly int[] _map;
        private readonly int[] _keys;
        private readonly int _offset;
        private readonly double[] _workspace;
        private readonly double[] _firstWidths;

        private readonly double[] _means;
        private readonly double[] _scales;
        private readonly double[] _constants;
        private readonly double[] _centers;
        private readonly double[] _widths;
        private readonly double[] _steps;
        private readonly double[] _peaks;
        private readonly double[] _starts;
        private readonly double[] _reaches;
        private readonly double[] _tried;
        private readonly double[] _points;
        private readonly double[] _left;
        private readonly double[] _right;
        private readonly double[] _sums;
        private readonly double[] _coarse;
        private readonly bool[] _found;

        internal GroupAverage(GroupPlan plan, double[] firstWidths)
        {
            _plan = plan;
            _map = plan.Map;
            _keys = plan.Effects[0].Keys;
            _offset = plan.Offsets[0];
            _workspace = new double[plan.Size];
            _firstWidths = firstWidths;
            var groups = _keys.Length;
            _means = new double[groups];
            _scales = new double[groups];
            _constants = new double[groups];
            _centers = new double[groups];
            _widths = new double[groups];
            _steps = new double[groups];
            _peaks = new double[groups];
            _starts = new double[groups];
            _reaches = new double[groups];
            _tried = new double[groups];
            _points = new double[groups];
            _left = new double[groups];
            _right = new double[groups];
            _sums = new double[groups];
            _coarse = new double[groups];
            _found = new bool[groups];
        }

        internal override int Average(double[] position, Span<double> result, CancellationToken token)
        {
            // The draw itself is a value that the answers of the group make plausible, so the search starts there.
            Run(_plan.Steps, position, _workspace);
            var means = _workspace.AsSpan(_plan.Results[1], _plan.Roots[1].Length);
            var scales = _workspace.AsSpan(_plan.Results[2], _plan.Roots[2].Length);
            for (var g = 0; g < _keys.Length; g++)
            {
                _means[g] = means[means.Length == 1 ? 0 : _keys[g]];
                _scales[g] = scales[scales.Length == 1 ? 0 : _keys[g]];
                _constants[g] = Math.Log(_scales[g]) + s_logRootTwoPi;
                _centers[g] = position[_offset + _keys[g]];
                _widths[g] = _firstWidths[g] > 0 ? _firstWidths[g] : _scales[g];
            }

            AddRows(_centers, _peaks);
            var failed = FindPeaks(position);
            return failed >= 0 ? failed : Sum(position, result);
        }

        // Looks for a center near the peak of each group and a width that fits the curve there. Neither has to be exact,
        // because the sum does not depend on where the points start.
        private int FindPeaks(double[] position)
        {
            _found.AsSpan().Clear();
            for (var search = 0; search < MaximumSearches; search++)
            {
                Score(position, -1, _left);
                Score(position, 1, _right);
                for (var g = 0; g < _keys.Length; g++)
                {
                    (_starts[g], _reaches[g]) = (_centers[g], _widths[g]);
                    if (!_found[g])
                    {
                        Propose(g);
                    }
                }

                Score(position, 0, _tried);
                var all = true;
                for (var g = 0; g < _keys.Length; g++)
                {
                    all &= _found[g] || (_found[g] = Accept(g, search < CloseSearches));
                }

                if (all)
                {
                    return FirstInvalid(_peaks);
                }
            }

            return Array.IndexOf(_found, false);
        }

        // Fits a parabola through three points. Its top becomes the center and its curvature gives the width.
        private void Propose(int g)
        {
            var (left, peak, right, width) = (_left[g], _peaks[g], _right[g], _widths[g]);
            var drop = peak - left + (peak - right);
            if (drop > 0 && double.IsFinite(drop))
            {
                _widths[g] = width / Math.Sqrt(drop);
                _centers[g] += Math.Clamp(width * (right - left) / (2 * drop), -4 * width, 4 * width);
            }
            else if (left > peak || right > peak)
            {
                // The curve bends upward here. Climb with longer steps.
                _centers[g] += left > right ? -width : width;
                _widths[g] = 2 * width;
            }
            else
            {
                // A point outside the possible values, or with a likelihood of NaN, says nothing about the curve near the
                // center, so look closer. A flat curve needs a wider look.
                _widths[g] = drop == 0 ? 2 * width : width / 4;
            }
        }

        // Moves to the proposed center unless one of the three points is higher. So every move climbs, and the search
        // cannot go back and forth where the curve is far from a parabola. Returns whether the fit is good enough.
        private bool Accept(int g, bool close)
        {
            var (left, peak, right, start, reach) = (_left[g], _peaks[g], _right[g], _starts[g], _reaches[g]);
            _peaks[g] = _tried[g];
            if (!(_tried[g] >= peak))
            {
                (_peaks[g], _centers[g]) = (peak, start);
            }

            if (left > _peaks[g])
            {
                (_peaks[g], _centers[g]) = (left, start - reach);
            }

            if (right > _peaks[g])
            {
                (_peaks[g], _centers[g]) = (right, start + reach);
            }

            // Points far from the peak of a skewed curve give a width that is too large, and long steps then need a halving,
            // which costs more than another look. At a corner the fit may never come this close, so after a few looks accept
            // a rougher one.
            var (ratio, distance) = close ? (1.5, 0.5) : (4, 3);
            return peak - left + (peak - right) > 0 && _widths[g] >= reach / ratio && _widths[g] <= reach * ratio
                && Math.Abs(_centers[g] - start) <= distance * reach;
        }

        private int Sum(double[] position, Span<double> result)
        {
            // Point k is k steps from the center. Every second point gives the sum with steps twice as long.
            for (var g = 0; g < _keys.Length; g++)
            {
                _steps[g] = _widths[g] *= FirstStep;
                _sums[g] = _coarse[g] = _peaks[g];
            }

            var (first, failed) = Extend(position, -1);
            if (failed >= 0)
            {
                return failed;
            }

            (var last, failed) = Extend(position, 1);
            if (failed >= 0)
            {
                return failed;
            }

            for (var g = 0; g < _keys.Length; g++)
            {
                _coarse[g] += Math.Log(2);
            }

            for (var halving = 0; (failed = FirstInaccurate()) >= 0; halving++)
            {
                if (halving == MaximumHalvings)
                {
                    return failed;
                }

                // Add the points halfway between the others. Every point then stands for half as much as before. The sums
                // already count each older point in units of the first step, so scale the new ones to match.
                _sums.CopyTo(_coarse, 0);
                for (var k = first; k < last; k++)
                {
                    Score(position, k + 0.5, _right);
                    for (var g = 0; g < _keys.Length; g++)
                    {
                        _right[g] -= halving * Math.Log(2);
                    }

                    LogSumKernels.LogAddExp(_sums, _right, _sums);
                }

                for (var g = 0; g < _keys.Length; g++)
                {
                    _sums[g] -= Math.Log(2);
                    // Keep the centers on the finer grid: point k moves to 2k.
                    _widths[g] /= 2;
                }

                first *= 2;
                last *= 2;
            }

            for (var g = 0; g < _keys.Length; g++)
            {
                // The sums are in units of the first step, whatever the number of halvings.
                var value = _sums[g] + Math.Log(_steps[g]);
                // Rounding can put the average of probabilities just above one.
                result[g] = _plan.Observed.Kind == LikelihoodKind.Probability ? Math.Min(value, 0) : value;
            }

            return FirstInvalid(result);
        }

        // The change from halving the steps is about the error of the longer steps, so it is a cautious limit for the
        // shorter ones. An estimate from two changes needs fewer points, but where the curve has corners, one change can be
        // small by luck, and that estimate then stops too early.
        private int FirstInaccurate()
        {
            for (var g = 0; g < _keys.Length; g++)
            {
                if (!(Math.Abs(_sums[g] - _coarse[g]) <= Tolerance))
                {
                    return g;
                }
            }

            return -1;
        }

        // Adds points on one side until each group has passed its peak and become negligible.
        private (int Last, int Failed) Extend(double[] position, int direction)
        {
            var pending = 0;
            for (var k = 1; k <= MaximumSteps; k++)
            {
                Score(position, direction * k, _right);
                LogSumKernels.LogAddExp(_sums, _right, _sums);
                if (k % 2 == 0)
                {
                    LogSumKernels.LogAddExp(_coarse, _right, _coarse);
                }

                pending = -1;
                for (var g = 0; g < _keys.Length; g++)
                {
                    _peaks[g] = Math.Max(_peaks[g], _right[g]);
                    if (pending < 0 && !(_right[g] <= _peaks[g] - Negligible))
                    {
                        pending = g;
                    }
                }

                if (pending < 0)
                {
                    return (direction * k, -1);
                }
            }

            return (0, pending);
        }

        // Evaluates every group at its own point, the given number of widths from its center.
        private void Score(double[] position, double steps, double[] result)
        {
            for (var g = 0; g < _keys.Length; g++)
            {
                _points[g] = _centers[g] + (steps * _widths[g]);
                position[_offset + _keys[g]] = _points[g];
            }

            Run(_plan.Dependent, position, _workspace);
            AddRows(_points, result);
        }

        // Adds the log likelihoods of the rows of each group and the log density of the prior at the given points.
        private void AddRows(ReadOnlySpan<double> points, Span<double> result)
        {
            for (var g = 0; g < result.Length; g++)
            {
                var z = (points[g] - _means[g]) / _scales[g];
                // Halve before squaring, because a density that fits can have a square that overflows.
                result[g] = (-0.5 * z * z) - _constants[g];
            }

            var terms = _workspace.AsSpan(_plan.Results[0], _map.Length);
            for (var row = 0; row < terms.Length; row++)
            {
                result[_map[row]] += terms[row];
            }
        }

        private static int FirstInvalid(ReadOnlySpan<double> values)
        {
            for (var g = 0; g < values.Length; g++)
            {
                if (!double.IsFinite(values[g]))
                {
                    return g;
                }
            }

            return -1;
        }

        // The standard deviation of the draws of each group, as a first guess of how far its values spread.
        internal static double[] Spread(Posterior source, VariableDraws draws, int[] keys)
        {
            var values = new double[draws.Length];
            var means = new double[keys.Length];
            var squares = new double[keys.Length];
            var count = 0;
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    draws.RestorePosition(chain, draw, values);
                    count++;
                    for (var g = 0; g < keys.Length; g++)
                    {
                        var difference = values[keys[g]] - means[g];
                        means[g] += difference / count;
                        squares[g] += difference * (values[keys[g]] - means[g]);
                    }
                }
            }

            return Array.ConvertAll(squares, sum => Math.Sqrt(sum / count));
        }
    }
}
