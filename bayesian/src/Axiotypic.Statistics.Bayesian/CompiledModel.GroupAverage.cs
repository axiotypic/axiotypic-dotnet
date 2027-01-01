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
            var mixtures = new GroupMixtures(plan);
            create = () => new GroupPairAverage(plan, spread, rows, mixtures);
        }

        var values = AverageDraws(source, inputs, plan, create, workers, cancellationToken);
        var groups = effects[0].Keys.Length;
        if (ScoringTarget.For(observed, plan.Map).FindUnitsWithoutTrials(groups) is { } withoutTrials)
        {
            // A group without trials has one possible outcome, so its average is exactly 1. Remove the rounding of the sum,
            // which would look like a likelihood that varies between draws.
            for (var i = 0; i < values.Length; i++)
            {
                if (withoutTrials[i % groups])
                {
                    values[i] = 0;
                }
            }
        }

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
                $"{firstFailed / source.Draws}, draw {firstFailed % source.Draws}. Its likelihood can have a jump, several " +
                "separate peaks, or a narrow peak on top of a much wider one.");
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
    /// Two more checks catch what the halving cannot see. Each grid holds the points of the one before, so a ripple that
    /// fits the steps would be missed by both. A shifted grid must therefore give the same sum. And under a very narrow
    /// peak, a wide part that is too low to look at can still hold a lot. <see cref="FirstWithWideTail"/> limits that.
    /// </para>
    /// <para>
    /// The search climbs from the draw to one peak. If the likelihood is a mixture, one of its parts can have a much
    /// narrower peak elsewhere. Every point can miss it, and then no comparison of sums shows an error. But the curve of
    /// that part alone falls steeply on both sides or has long tails, and the points do show that. See
    /// <see cref="MixtureParts"/>.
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
        // steps twice as large already has a relative error of 9e-7, just within the tolerance, and this one of 1e-25.
        private const double FirstStep = 0.58;

        // Stop where the function is below exp(-23), or 1e-10, of its peak.
        private const double Negligible = 23;

        // What lies beyond the last point on each side can be no more than this share of the average.
        private const double LeftOut = Tolerance / 4;

        // How far from its mean a new effect can be, in standard deviations. The probability of a value further away is
        // about 1e-15.
        private const double Farthest = 8;

        // How far to shift the grid that checks a sum, in steps. This is the golden ratio less one. It is irrational, so a
        // ripple cannot fit both grids, and it is far from every simple fraction.
        private const double Shift = 0.6180339887498949;

        // The number of looks at the peak that ask for a close fit.
        private const int CloseSearches = 5;

        private const int MaximumSearches = 100;

        // Enough steps on each side for a peak a thousand times as narrow as the one below it.
        private const int MaximumSteps = 16_000;
        private const int MaximumHalvings = 12;

        // The peaks of two rows can overlap if they are no further apart than this, in standard deviations of their
        // difference. Beyond it, their product is less than 1e-31 of what it is for equal peaks.
        private const double FarthestOverlap = 12;

        // Do not halve the steps of a sum with more points than this. A usual sum reaches the last halving first.
        private const int MaximumPoints = 200_000;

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
        private readonly MixtureParts? _parts;
        private readonly double[] _sumCenters;
        private readonly double[] _sumWidths;
        private readonly List<(int Group, double Center, double Width, double LogArea)> _missed = [];
        private readonly double[] _lowest;
        private readonly double[] _highest;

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
            _parts = MixtureParts.Find(plan.Steps, plan.Dependent, _offset, _keys, _workspace);
            _sumCenters = new double[groups];
            _sumWidths = new double[groups];
            _lowest = new double[groups];
            _highest = new double[groups];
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
            _found.AsSpan().Clear();
            var failed = FindPeaks(position);
            return failed >= 0 ? failed : Sum(position, result);
        }

        // Looks for a center near the peak of each group and a width that fits the curve there. Neither has to be exact,
        // because the sum does not depend on where the points start. Skips the groups that are already found. It can climb
        // the chosen part of a mixture instead of the whole curve.
        private int FindPeaks(double[] position, bool ofParts = false)
        {
            for (var search = 0; search < MaximumSearches; search++)
            {
                Look(-1, _left);
                Look(1, _right);
                for (var g = 0; g < _keys.Length; g++)
                {
                    (_starts[g], _reaches[g]) = (_centers[g], _widths[g]);
                    if (!_found[g])
                    {
                        Propose(g);
                    }
                }

                Look(0, _tried);
                var all = true;
                for (var g = 0; g < _keys.Length; g++)
                {
                    all &= _found[g] || (_found[g] = Accept(g, search < CloseSearches, ofParts));
                }

                if (all)
                {
                    return FirstInvalid(_peaks);
                }
            }

            return Array.IndexOf(_found, false);

            void Look(double steps, double[] result)
            {
                Score(position, steps, result);
                if (ofParts)
                {
                    _parts!.ReadChosen(result);
                }
            }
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
        private bool Accept(int g, bool close, bool ofPart)
        {
            var (left, peak, right, start, reach) = (_left[g], _peaks[g], _right[g], _starts[g], _reaches[g]);
            var drop = peak - left + (peak - right);
            // The tails of a Student t part have the same shape at every scale, so three points on them can fit a parabola
            // far too wide. But the curve is then much higher at the center of the fit than the parabola. A part of a
            // mixture must therefore have a close fit and the right height.
            if (ofPart && !(_tried[g] - peak <= ((right - left) * (right - left) / (8 * drop)) + 0.5))
            {
                drop = double.NaN;
            }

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
            var (ratio, distance) = close || ofPart ? (1.5, 0.5) : (4, 3);
            return drop > 0 && _widths[g] >= reach / ratio && _widths[g] <= reach * ratio
                && Math.Abs(_centers[g] - start) <= distance * reach;
        }

        private int Sum(double[] position, Span<double> result)
        {
            // Point k is k steps from the center. Every second point gives the sum with steps twice as long.
            for (var g = 0; g < _keys.Length; g++)
            {
                _steps[g] = _widths[g] *= FirstStep;
                _lowest[g] = _highest[g] = _centers[g];
            }

            int first, last, failed;
            bool again;
            do
            {
                if (_parts is not null)
                {
                    Score(position, 0, _peaks);
                    _parts.Start();
                }

                _peaks.CopyTo(_sums, 0);
                _peaks.CopyTo(_coarse, 0);
                (first, failed) = Extend(position, -1);
                if (failed >= 0)
                {
                    return failed;
                }

                (last, failed) = Extend(position, 1);
                if (failed >= 0)
                {
                    return failed;
                }

                (again, failed) = FindMissedPeaks(position);
                if (failed >= 0)
                {
                    return failed;
                }
            }
            while (again);

            for (var g = 0; g < _keys.Length; g++)
            {
                _coarse[g] += Math.Log(2);
            }

            for (var halving = 0; (failed = FirstInaccurate(_coarse)) >= 0
                || (failed = FirstInaccurateAfterShift(position, first, last, halving)) >= 0; halving++)
            {
                if (halving == MaximumHalvings || last - first > MaximumPoints)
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

        // Looks for the peaks of narrow parts between the points or beyond them. If any of them hold too much to leave out,
        // the group needs a new sum with steps that fit the narrowest and points that reach them all. Each new sum at least
        // halves the steps, so this cannot go on: in the end the points are close enough, or there are too many of them.
        private (bool Again, int Failed) FindMissedPeaks(double[] position)
        {
            if (_parts is null)
            {
                return (false, -1);
            }

            _missed.Clear();
            _centers.CopyTo(_sumCenters, 0);
            _widths.CopyTo(_sumWidths, 0);
            while (_parts.ChooseNarrowest())
            {
                for (var g = 0; g < _keys.Length; g++)
                {
                    if (_parts.IsChosen(g))
                    {
                        _centers[g] = _sumCenters[g] + (_parts.Tops[g] * _sumWidths[g]);
                        _widths[g] = _parts.Widths[g] * _sumWidths[g];
                    }
                }

                Score(position, 0, _right);
                _right.CopyTo(_peaks, 0);
                _parts.ReadChosen(_peaks);
                for (var g = 0; g < _keys.Length; g++)
                {
                    _found[g] = !_parts.IsChosen(g) || _parts.IsParabola(g);
                }

                // Only a part of another shape needs a search.
                if (_found.Contains(false))
                {
                    var failed = FindPeaks(position, ofParts: true);
                    if (failed >= 0)
                    {
                        return (false, failed);
                    }

                    Score(position, 0, _right);
                }

                for (var g = 0; g < _keys.Length; g++)
                {
                    // The search can show that a part with long tails is wide. The points do not miss such a part.
                    if (_parts.IsChosen(g) && !(_widths[g] >= _sumWidths[g] / 2))
                    {
                        // Only the part's own share of the height counts, because the points can see the rest.
                        _missed.Add((g, _centers[g], _widths[g], LogArea(g, _parts.LogShare(g))));
                        _parts.MarkMissed(g);
                    }
                }
            }

            if (_missed.Count > 0)
            {
                AddOverlaps(position);
                var failed = ClimbOverlaps(position);
                if (failed >= 0)
                {
                    return (false, failed);
                }
            }

            _sumCenters.CopyTo(_centers, 0);
            _sumWidths.CopyTo(_widths, 0);
            var again = false;
            foreach (var peaks in _missed.GroupBy(peak => peak.Group))
            {
                again |= ReachPeaks(peaks.Key, [.. peaks.OrderBy(peak => peak.LogArea)]);
            }

            return (again, -1);
        }

        // The area under a normal curve with the last height and width of a group, relative to its sum.
        private double LogArea(int g, double logShare) =>
            _right[g] - _sums[g] + logShare + s_logRootTwoPi + Math.Log(_widths[g] / _sumWidths[g]);

        // Looks where the missed peaks of different rows overlap. Their product can be far higher there than at the top of
        // either one. The product of two normal curves has its top between theirs, closer to the narrower one. Each peak goes
        // with the next two. If there are more rows around the same place, the climb after this finds the top.
        private void AddOverlaps(double[] position)
        {
            var pairs = _missed.GroupBy(peak => peak.Group).ToDictionary(peaks => peaks.Key, peaks =>
            {
                var sorted = peaks.OrderBy(peak => peak.Center).ToArray();
                return new Queue<(double Center, double Width, double Step)>(sorted.SelectMany((peak, i) =>
                    sorted.Skip(i + 1).Take(2).Select(next =>
                    {
                        var both = double.Hypot(peak.Width, next.Width);
                        var (distance, part) = (next.Center - peak.Center, peak.Width / both);
                        return (Distance: distance / both, Center: peak.Center + (distance * part * part), Width: part * next.Width,
                            Step: Math.Min(peak.Width, next.Width));
                    })
                    // At equal peaks, the height already includes both.
                    .Where(pair => pair.Distance is >= 0.1 and <= FarthestOverlap)
                    .Select(pair => (pair.Center, pair.Width, pair.Step))));
            });
            while (pairs.Values.Any(queue => queue.Count > 0))
            {
                _sumCenters.CopyTo(_centers, 0);
                foreach (var (g, queue) in pairs)
                {
                    if (queue.TryPeek(out var pair))
                    {
                        (_centers[g], _widths[g]) = (pair.Center, pair.Width);
                    }
                }

                Score(position, 0, _right);
                foreach (var (g, queue) in pairs)
                {
                    if (queue.TryDequeue(out var pair))
                    {
                        _missed.Add((g, pair.Center, pair.Step, LogArea(g, Math.Log(_parts!.MissedShares(g).Several))));
                    }
                }
            }
        }

        // Climbs the whole curve of each group from the largest missed peak. If the peaks of many rows overlap, their product
        // can have its top away from that of any two. If they hold little of the height, that cannot be.
        private int ClimbOverlaps(double[] position)
        {
            var largest = _missed.GroupBy(peak => peak.Group).Select(peaks => peaks.MaxBy(peak => peak.LogArea)).ToArray();
            _sumCenters.CopyTo(_centers, 0);
            Array.Fill(_found, true);
            foreach (var peak in largest)
            {
                (_centers[peak.Group], _widths[peak.Group]) = (peak.Center, peak.Width);
            }

            Score(position, 0, _peaks);
            foreach (var peak in largest)
            {
                _found[peak.Group] = !(_parts!.MissedShares(peak.Group).Any > 0.5);
            }

            if (!_found.Contains(false))
            {
                return -1;
            }

            var climbs = Array.FindAll(largest, peak => !_found[peak.Group]);
            var failed = FindPeaks(position);
            if (failed >= 0)
            {
                return failed;
            }

            Score(position, 0, _right);
            foreach (var peak in climbs)
            {
                _missed.Add((peak.Group, _centers[peak.Group], peak.Width, LogArea(peak.Group, Math.Log(_parts!.MissedShares(peak.Group).Any))));
            }

            return -1;
        }

        // Sets the points of a group for a sum that reaches the given peaks. Leaves out the smallest ones while they hold
        // too little to matter together. Returns whether any is left.
        private bool ReachPeaks(int g, (int Group, double Center, double Width, double LogArea)[] peaks)
        {
            // If many rows agree, an area can be too large for a double. The logarithm of the last sum is zero here.
            var logTotal = LogSumKernels.LogSumExp([0, .. peaks.Select(peak => peak.LogArea)]);
            var (small, leftOut) = (0, 0.0);
            while (small < peaks.Length && (leftOut += Math.Exp(peaks[small].LogArea - logTotal)) <= LeftOut)
            {
                small++;
            }

            if (small == peaks.Length)
            {
                return false;
            }

            if (Math.Exp(-logTotal) <= LeftOut)
            {
                // Everything that the last sum reached is too small to matter.
                (_lowest[g], _highest[g]) = (double.PositiveInfinity, double.NegativeInfinity);
            }

            var narrowest = peaks[small];
            foreach (var peak in peaks.AsSpan(small))
            {
                _lowest[g] = Math.Min(_lowest[g], peak.Center);
                _highest[g] = Math.Max(_highest[g], peak.Center);
                narrowest = peak.Width < narrowest.Width ? peak : narrowest;
            }

            // Several peaks can be about as narrow. Start from the one that holds the most, because the check of what lies
            // beyond the last point compares it with the sum so far. The peaks are in the order of what they hold.
            _centers[g] = Array.FindLast(peaks, peak => peak.Width <= 1.5 * narrowest.Width).Center;
            _steps[g] = _widths[g] = Math.Min(FirstStep * narrowest.Width, _widths[g] / 2);
            return true;
        }

        // The change from halving the steps is about the error of the longer steps, so it is a cautious limit for the
        // shorter ones. An estimate from two changes needs fewer points, but where the curve has corners, one change can be
        // small by luck, and that estimate then stops too early.
        private int FirstInaccurate(double[] other)
        {
            for (var g = 0; g < _keys.Length; g++)
            {
                if (!(Math.Abs(_sums[g] - other[g]) <= Tolerance))
                {
                    return g;
                }
            }

            return -1;
        }

        // Shifts the grid with steps twice as long, which has the fewest points, and compares its sum with the last one.
        private int FirstInaccurateAfterShift(double[] position, int first, int last, int halving)
        {
            Array.Fill(_left, double.NegativeInfinity);
            for (var k = first; k < last; k += 2)
            {
                Score(position, k + (2 * Shift), _right);
                LogSumKernels.LogAddExp(_left, _right, _left);
            }

            for (var g = 0; g < _keys.Length; g++)
            {
                // Like the other sums, in units of the first step.
                _left[g] += (1 - halving) * Math.Log(2);
            }

            return FirstInaccurate(_left);
        }

        // Adds points on one side until each group has passed its peaks and become negligible. If what lies beyond can still
        // matter, it is nearly always too wide to add up with these steps, so report a failure.
        private (int Last, int Failed) Extend(double[] position, int direction)
        {
            var pending = 0;
            for (var k = 1; k <= MaximumSteps; k++)
            {
                Score(position, direction * k, _right);
                _parts?.Add(direction * k);
                LogSumKernels.LogAddExp(_sums, _right, _sums);
                if (k % 2 == 0)
                {
                    LogSumKernels.LogAddExp(_coarse, _right, _coarse);
                }

                pending = -1;
                for (var g = 0; g < _keys.Length; g++)
                {
                    _peaks[g] = Math.Max(_peaks[g], _right[g]);
                    var passed = direction < 0 ? _points[g] <= _lowest[g] : _points[g] >= _highest[g];
                    if (pending < 0 && !(passed && _right[g] <= _peaks[g] - Negligible))
                    {
                        pending = g;
                    }
                }

                if (pending < 0)
                {
                    return (direction * k, FirstWithWideTail(position, direction * k));
                }
            }

            return (0, pending);
        }

        // Returns the first group where the part beyond the last point can matter, or -1. If the curve only falls there,
        // it fits under rectangles that start at the last point and are as high as the curve is at their near side.
        private int FirstWithWideTail(double[] position, int last)
        {
            for (var g = 0; g < _keys.Length; g++)
            {
                var reach = ((Farthest * _scales[g]) + Math.Abs(_centers[g] - _means[g])) / _widths[g];
                // One rectangle is enough, unless the peak is very narrow.
                _reaches[g] = Share(g, reach) <= LeftOut ? 0 : reach;
                _left[g] = 0;
            }

            // Each further rectangle is twice as wide as the one before, so even a very long tail needs few of them.
            for (double steps = last; _reaches.Max() > Math.Abs(steps); steps *= 2)
            {
                if (steps != last)
                {
                    Score(position, steps, _right);
                }

                for (var g = 0; g < _keys.Length; g++)
                {
                    // Beyond the reach of a group, the likelihood can be impossible to calculate.
                    if (_reaches[g] > Math.Abs(steps))
                    {
                        _left[g] += Share(g, Math.Abs(steps));
                    }
                }
            }

            return Array.FindIndex(_left, share => !(share <= LeftOut));

            // A rectangle as high as the last score and this many steps wide, as a share of the sum so far.
            double Share(int g, double width) => Math.Exp(_right[g] - _sums[g]) * width;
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
