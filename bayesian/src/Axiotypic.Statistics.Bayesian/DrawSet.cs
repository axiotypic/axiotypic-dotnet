// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What the position of a row says about the rows near it.</summary>
internal enum RowOrder
{
    /// <summary>The rows of a chain are the steps of its sampler, in order.</summary>
    Steps,

    /// <summary>Each chain selected from its own draws. R-hat can compare the chains, but copies need not be neighbors.</summary>
    SelectedWithinChains,

    /// <summary>The selection ran across all chains, so they can share ancestors.</summary>
    SelectedAcrossChains,
}

/// <summary>Named variables with a common set of joint chain and draw indices.</summary>
/// <remarks>
/// A draw is one set of values for all variables. A chain is a sequence of draws.
/// With four chains of 1,000 draws, <see cref="DrawsPerChain"/> is 1,000 and
/// <see cref="TotalDraws"/> is 4,000. Use <see cref="GetDraw"/> to keep related quantities
/// together, or look up one variable by name to summarize it across draws.
/// </remarks>
public closed class DrawSet
{
    private readonly Dictionary<string, VariableDraws> _lookup;
    private IReadOnlyList<ElementDraws>? _quantities;

    internal ImportanceWeights? Importance { get; }

    internal RowOrder Order { get; }

    internal bool ParticleRows => Order != RowOrder.Steps;

    // F# ignores closed, so only the constructor keeps other assemblies from deriving there.
    private protected DrawSet(VariableDraws[] variables, ImportanceWeights? importance = null, RowOrder order = RowOrder.Steps)
    {
        Importance = importance;
        Order = order;
        if (importance is not null || ParticleRows)
        {
            variables = Array.ConvertAll(variables, v => v.WithEstimation(importance?.Normalized, order));
        }

        Variables = Array.AsReadOnly(variables);
        _lookup = variables.ToDictionary(v => v.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the number of chains, one for independent prior draws.</summary>
    public int Chains => Variables[0].Chains;
    /// <summary>Gets the number of retained draws in each chain.</summary>
    public int DrawsPerChain => Variables[0].DrawsPerChain;
    /// <summary>Gets the number of joint draws across all chains, regardless of the number of variables.</summary>
    public long TotalDraws => Variables[0].TotalDraws;
    /// <summary>Gets the number of draws per chain. Use <see cref="DrawsPerChain"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public int Draws => DrawsPerChain;
    /// <summary>Gets whether the draws carry importance weights, which can differ from draw to draw.</summary>
    /// <remarks>
    /// This is true after an update or a reweighting, even if the weights turn out equal, and for predictions from such
    /// draws. A plain average of the values would then ignore the weights. Use <see cref="Summary()"/> or
    /// <see cref="VariableDraws.Mean()"/>. It is false after resampling, because every row then counts equally.
    /// </remarks>
    public bool HasImportanceWeights => Importance is not null;
    /// <summary>Gets the variables in declaration order within each kind.</summary>
    public IReadOnlyList<VariableDraws> Variables { get; }
    /// <summary>Gets each element of each variable, in the order of <see cref="Summary(double)"/>.</summary>
    /// <remarks>
    /// Use <see cref="GetQuantity(string, int)"/> or <see cref="GetQuantity(string, string)"/> for one of them. Choose
    /// several with LINQ in C# or <c>Seq</c> in F#. The first call makes the list, and every call returns the
    /// same objects.
    /// </remarks>
    public IReadOnlyList<ElementDraws> Quantities => LazyInitializer.EnsureInitialized(ref _quantities, ListQuantities);
    /// <summary>Gets a named variable using ordinal matching.</summary>
    /// <remarks>If the draws may not have the variable, use <see cref="TryGetVariable"/>.</remarks>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="KeyNotFoundException">There is no variable with this name.</exception>
    public VariableDraws this[string name] => _lookup[name];

    /// <summary>Finds a variable by name, and returns whether these draws have it.</summary>
    /// <param name="name">The exact name. Matching is ordinal, as for the indexer, so case matters.</param>
    /// <param name="variable">The same object as the indexer returns, or null if there is no such variable.</param>
    /// <remarks>
    /// Use it when a variable can be missing, for example after <see cref="Posterior.Keep"/> or in a file from someone else.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// model.Parameter("rate", new Beta(2, 2));
    /// var draws = model.SamplePrior(1_000, 42);
    /// Console.WriteLine(draws.TryGetVariable("rate", out var rate) ? $"{rate.Mean()}" : "no rate");
    /// Console.WriteLine(draws.TryGetVariable("Rate", out _)); // False, because case matters
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// model.Parameter("rate", Beta(2., 2.)) |&gt; ignore
    /// let draws = model.SamplePrior(1_000, 42UL)
    ///
    /// match draws.TryGetVariable "rate" with
    /// | true, NonNull rate -&gt; printfn "%f" (rate.Mean())
    /// | _ -&gt; printfn "no rate"
    /// </code>
    /// </example>
    public bool TryGetVariable(string name, [NotNullWhen(true)] out VariableDraws? variable)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _lookup.TryGetValue(name, out variable);
    }

    /// <summary>Gets the quantity for a scalar variable, such as a mean or a standard deviation.</summary>
    /// <remarks>It is the same object as in <see cref="Quantities"/>, as for the other overloads.</remarks>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="KeyNotFoundException">There is no variable with this name.</exception>
    /// <exception cref="ArgumentException">The variable has more than one element.</exception>
    public ElementDraws GetQuantity(string name) => ScalarQuantity(this[name], nameof(name));

    /// <summary>Gets one element of a variable by its position, which starts at zero.</summary>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="KeyNotFoundException">There is no variable with this name.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public ElementDraws GetQuantity(string name, int element)
    {
        var variable = this[name];
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, variable.Length);
        return QuantityAt(variable, element);
    }

    /// <summary>Gets one element of a variable by its declared label, using ordinal matching.</summary>
    /// <remarks>
    /// The label is the name of a design column, the key of a group or a name from <see cref="Dimension.ElementNames"/>.
    /// A summary shows it in brackets, so <c>GetQuantity("rate", "South")</c> finds <c>rate[South]</c>. For a prediction
    /// that has a value for each of several categories, it is the row and the category, such as <c>1, sometimes</c>.
    /// The key of a group has the same text in every culture, and a date has its ISO 8601 form. A position is never a
    /// label. For groups with the keys 3 and 5, the label "3" finds the first group. To choose by position, pass an integer.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The name or the label is null.</exception>
    /// <exception cref="KeyNotFoundException">There is no variable with this name, or no element with this label.</exception>
    /// <exception cref="ArgumentException">
    /// The elements have no labels, or more than one has this label. Choose by position instead.
    /// </exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// model.Parameter("rate", new Beta(2, 2), new Dimension("region", ["North", "South"]));
    /// var draws = model.SamplePrior(1_000, 42);
    /// var south = draws.GetQuantity("rate", "South");
    /// Console.WriteLine(south.Summary().Mean);
    /// Console.WriteLine(south.Probability(rate =&gt; rate &gt; 0.5));
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// model.Parameter("rate", Beta(2., 2.), Dimension("region", [| "North"; "South" |])) |&gt; ignore
    /// let draws = model.SamplePrior(1_000, 42UL)
    /// let south = draws.GetQuantity("rate", "South")
    /// printfn "%f" (south.Summary().Mean)
    /// printfn "%f" (south.Probability(fun rate -&gt; rate &gt; 0.5))
    /// </code>
    /// </example>
    public ElementDraws GetQuantity(string name, string label)
    {
        var variable = this[name];
        ArgumentNullException.ThrowIfNull(label);
        var element = variable.FindLabel(label, nameof(label));
        return element >= 0 ? QuantityAt(variable, element)
            : throw new KeyNotFoundException($"'{name}' has no element with the label '{label}'.");
    }

    /// <summary>Finds the quantity for a scalar variable, and returns whether these draws have the variable.</summary>
    /// <param name="name">The exact name of the variable. Case matters.</param>
    /// <param name="quantity">
    /// The same object as <see cref="GetQuantity(string)"/> returns, or null if there is no such variable.
    /// </param>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The variable has more than one element, so the name does not choose one.</exception>
    public bool TryGetQuantity(string name, [NotNullWhen(true)] out ElementDraws? quantity)
    {
        quantity = TryGetVariable(name, out var variable) ? ScalarQuantity(variable, nameof(name)) : null;
        return quantity is not null;
    }

    /// <summary>Finds one element of a variable by its position, and returns whether these draws have it.</summary>
    /// <param name="name">The exact name of the variable. Case matters.</param>
    /// <param name="element">The position, which starts at zero.</param>
    /// <param name="quantity">
    /// The same object as <see cref="GetQuantity(string, int)"/> returns, or null if there is no such variable or the
    /// variable has too few elements.
    /// </param>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The position is negative.</exception>
    public bool TryGetQuantity(string name, int element, [NotNullWhen(true)] out ElementDraws? quantity)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        quantity = TryGetVariable(name, out var variable) && element < variable.Length ? QuantityAt(variable, element) : null;
        return quantity is not null;
    }

    /// <summary>Finds one element of a variable by its declared label, and returns whether these draws have it.</summary>
    /// <param name="name">The exact name of the variable. Case matters.</param>
    /// <param name="label">The exact label, as for <see cref="GetQuantity(string, string)"/>. Case matters.</param>
    /// <param name="quantity">
    /// The same object as <see cref="GetQuantity(string, string)"/> returns, or null if there is no such variable or no
    /// element with this label.
    /// </param>
    /// <exception cref="ArgumentNullException">The name or the label is null.</exception>
    /// <exception cref="ArgumentException">
    /// The variable exists, but its elements have no labels or more than one has this label. Choose by position instead.
    /// </exception>
    public bool TryGetQuantity(string name, string label, [NotNullWhen(true)] out ElementDraws? quantity)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(label);
        quantity = TryGetVariable(name, out var variable) && variable.FindLabel(label, nameof(label)) is >= 0 and var element
            ? QuantityAt(variable, element) : null;
        return quantity is not null;
    }

    private ElementDraws ScalarQuantity(VariableDraws variable, string parameter) =>
        variable.Length == 1 ? QuantityAt(variable, 0)
        : throw new ArgumentException(
            $"'{variable.Name}' has {variable.Length} elements. Give the position or the label of one.", parameter);

    // Callers compare quantities by reference, so return the one in the list and never make another.
    private ElementDraws QuantityAt(VariableDraws variable, int element)
    {
        var start = 0;
        foreach (var other in Variables)
        {
            if (ReferenceEquals(other, variable))
            {
                break;
            }

            start += other.Length;
        }

        return Quantities[start + element];
    }

    private IReadOnlyList<ElementDraws> ListQuantities()
    {
        var quantities = new List<ElementDraws>(Variables.Sum(variable => variable.ElementCount));
        foreach (var variable in Variables)
        {
            for (var element = 0; element < variable.ElementCount; element++)
            {
                quantities.Add(new ElementDraws(this, variable, element));
            }
        }

        return quantities.AsReadOnly();
    }

    internal VariableDraws? FindVariable(string name) => _lookup.GetValueOrDefault(name);

    private protected VariableDraws[] Select(string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length == 0 || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new ArgumentException("Select one or more distinct variable names.", nameof(names));
        }

        return Array.ConvertAll(names, name => this[name]);
    }

    /// <summary>Gets the paired values at one retained chain and draw index.</summary>
    public JointDraw GetDraw(int chain, int draw)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Chains);
        ArgumentOutOfRangeException.ThrowIfNegative(draw);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(draw, DrawsPerChain);
        return new JointDraw(this, chain, draw);
    }

    /// <summary>Estimates the probability of a joint event without losing within-draw dependence.</summary>
    /// <remarks>
    /// For ordinary draws this is the fraction for which the predicate is true.
    /// For weighted draws it adds their normalized weights, skipping zero-weight rows.
    /// Sorting each variable separately before comparing them would break the pairing.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <example>
    /// Suppose two groups have independent uniform priors. The probability that B exceeds
    /// A by more than 0.2 is the area of a triangle with legs 0.8 in the unit square.
    /// The estimate should be near 0.8 × 0.8 / 2 = 0.32.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// model.Parameter("A", new Beta(1, 1));
    /// model.Parameter("B", new Beta(1, 1));
    /// var draws = model.SamplePrior(10_000, 42);
    /// double chance = draws.Probability(row =&gt; row["B"] - row["A"] &gt; 0.2);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// model.Parameter("A", Beta(1., 1.)) |&gt; ignore
    /// model.Parameter("B", Beta(1., 1.)) |&gt; ignore
    /// let draws = model.SamplePrior(10_000, 42UL)
    /// let chance = draws.Probability(fun row -&gt; row["B"] - row["A"] &gt; 0.2)
    /// </code>
    /// </example>
    public double Probability(Func<JointDraw, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var weights = Importance?.Normalized;
        var chains = Chains;
        var draws = DrawsPerChain;
        var mass = new EventMass(weights?.Length ?? 0);
        long count = 0;
        for (var c = 0; c < chains; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                if (weights is null)
                {
                    count += predicate(new JointDraw(this, c, d)) ? 1 : 0;
                }
                else
                {
                    var weight = weights[c * draws + d];
                    if (weight > 0)
                    {
                        mass.Add(weight, predicate(new JointDraw(this, c, d)));
                    }
                }
            }
        }

        return weights is null ? count / ((double)chains * draws) : mass.Probability;
    }

    /// <summary>Summarizes all elements with central 90% intervals and diagnostics for the current weights.</summary>
    public SummaryTable Summary() => Summary(new SummaryOptions());

    /// <summary>Summarizes all elements with central intervals at the requested level.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public SummaryTable Summary(double level) => Summary(new SummaryOptions(level));

    /// <summary>Summarizes all elements in declaration order with the requested intervals.</summary>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    public SummaryTable Summary(SummaryOptions options) => Summary(options, CancellationToken.None);

    /// <summary>Summarizes all elements with central 90% intervals, checking for cancellation during the work.</summary>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SummaryTable Summary(CancellationToken cancellationToken) => Summary(new SummaryOptions(), cancellationToken);

    /// <summary>Computes central intervals at the requested level, checking for cancellation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SummaryTable Summary(double level, CancellationToken cancellationToken) =>
        Summary(new SummaryOptions(level), cancellationToken);

    /// <summary>Summarizes all elements in declaration order with the requested intervals.</summary>
    /// <remarks>
    /// Checks between quantities and between steps of the diagnostics and interval calculations. A sort in progress
    /// can finish. Cancellation leaves the draws unchanged and returns no partial table.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SummaryTable Summary(SummaryOptions options, CancellationToken cancellationToken) =>
        SummaryCore(options, new SummaryCancellation(cancellationToken));

    internal SummaryTable SummaryCore(SummaryOptions options, SummaryCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellation.Start(SummaryPhase.Setup);
        // Every element has the same draw order and count, so all can share one workspace.
        var workspace = Variables[0].CreateRankWorkspace();
        var table = new SummaryTable(Variables.SelectMany(v => v.Summaries(options, workspace, cancellation)), options, Chains == 1 ? _ => true : null);
        cancellation.Check();
        return table;
    }

    /// <summary>Copies the normalized weights into a new array, one chain after another.</summary>
    public double[] Weights()
    {
        if (Importance is not null)
        {
            return Importance.Normalized.ToArray();
        }

        var weights = new double[checked((int)TotalDraws)];
        Array.Fill(weights, 1.0 / weights.Length);
        return weights;
    }

    /// <summary>Writes normalized weights to a [chain, draw] tensor.</summary>
    public void CopyWeightsTo(TensorSpan<double> destination)
    {
        VariableDraws.ValidateDestination(destination, [Chains, DrawsPerChain]);
        var weight = 1.0 / TotalDraws;
        for (var i = 0; i < Chains; i++)
        {
            for (var j = 0; j < DrawsPerChain; j++)
            {
                destination[i, j] = Importance?.Normalized[i * DrawsPerChain + j] ?? weight;
            }
        }
    }
}
