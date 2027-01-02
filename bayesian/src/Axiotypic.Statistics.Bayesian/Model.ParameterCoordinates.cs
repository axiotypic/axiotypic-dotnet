// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    // The declarations that the sampler can move in two forms, in the order of the model.
    private readonly List<CoordinateChoice> _choices = [];

    /// <summary>Declares one parameter or a vector of parameters, and chooses what the sampler moves.</summary>
    /// <param name="name">
    /// The name of the values. <see cref="ParameterCoordinates.Standardized"/> adds <c>.z</c> to it for the sampled values.
    /// </param>
    /// <param name="prior">
    /// The distribution. Only <see cref="Normal"/> and <see cref="StudentT"/> have a standardized form. Its inputs can
    /// depend on parameters that are already declared.
    /// </param>
    /// <param name="dimension">The elements, or null for one value.</param>
    /// <param name="coordinates">The values that the sampler moves.</param>
    /// <returns>The values, on the scale of the prior. They have the same distribution in either form.</returns>
    /// <remarks>
    /// Both forms describe the same model. Take a value θ whose prior has location m and scale s.
    /// <see cref="ParameterCoordinates.Values"/> samples θ, as <see cref="Parameter(string, RealDistribution, Dimension?)"/>
    /// does. <see cref="ParameterCoordinates.Standardized"/> samples z from the same distribution with location zero and
    /// scale one, and θ is m + s z.
    /// <para>
    /// If the data fix each θ closely, they do not fix how it splits into m, s and z. The sampler then moves faster along θ.
    /// If the data say little about each θ, s decides how far the θ can spread, and z is easier to sample.
    /// </para>
    /// <para>
    /// In the standardized form θ is a calculation. Its name, its elements and its place in the rest of the model stay the
    /// same. A starting value and <see cref="LogPrior"/> use the sampled values and their name. A saved posterior needs a
    /// model in the form of its fit, and the model refuses draws from the other form.
    /// </para>
    /// <para>
    /// <see cref="Sensitivity"/> raises the prior of the sampled values to a power. The prior of θ and the prior of z change
    /// in different ways, so the scores can differ a lot between the forms. Name the priors of m and s to compare them.
    /// </para>
    /// <para>
    /// A calculation can give a scale that is not positive or a location that is not finite. In both forms, the density then
    /// rejects the position, <see cref="FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/> does not
    /// return it, and a prior draw throws <see cref="ArithmeticException"/>. A best fit does not check these inputs for
    /// <see cref="Parameter(string, RealDistribution, Dimension?)"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Eight schools each have an estimated effect of coaching on a test score, and the standard error of the estimate. One
    /// school says little about its own effect, so the sampler moves standardized values. At the default target acceptance of
    /// 0.9, 2 of 40 seeds gave a few divergences. At 0.95 none did.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// var mean = model.Parameter("mean", new Normal(0, 10));
    /// var spread = model.Parameter("spread", new HalfNormal(10));
    /// var schools = new Dimension("school", ["A", "B", "C", "D", "E", "F", "G", "H"]);
    /// var effect = model.Parameter("effect", new Normal(mean, spread), schools, ParameterCoordinates.Standardized);
    /// model.Observe("estimate", new Normal(effect, Expr.Constant([15, 10, 16, 11, 9, 11, 10, 18])), [28, 8, -3, 7, -1, 1, 18, 12]);
    /// var fit = model.Sample(new NutsOptions(1) { TargetAcceptance = 0.95 });
    /// System.Console.WriteLine(fit["effect"].Summary());
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let mean = model.Parameter("mean", Normal(0., 10.))
    /// let spread = model.Parameter("spread", HalfNormal 10.)
    /// let schools = Dimension("school", [| "A"; "B"; "C"; "D"; "E"; "F"; "G"; "H" |])
    /// let effect = model.Parameter("effect", Normal(mean, spread), schools, ParameterCoordinates.Standardized)
    /// let errors = Expr.Constant([| 15.; 10.; 16.; 11.; 9.; 11.; 10.; 18. |])
    /// model.Observe("estimate", Normal(effect, errors), [| 28.; 8.; -3.; 7.; -1.; 1.; 18.; 12. |])
    /// let fit = model.Sample(NutsOptions(1UL, TargetAcceptance = 0.95))
    /// printfn "%O" (fit["effect"].Summary())
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, an input of the prior does not fit, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    public Expr Parameter(string name, RealDistribution prior, Dimension? dimension, ParameterCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(prior);
        if (!Enum.IsDefined(coordinates))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinates), coordinates, "Choose one of the defined coordinates.");
        }

        if (coordinates == ParameterCoordinates.Standardized)
        {
            return DeclareStandardized(name, prior, dimension, dimension);
        }

        var values = Parameter(name, prior, dimension);
        CheckInBestFit(prior);
        return values;
    }

    /// <summary>Declares one value per group, and chooses what the sampler moves.</summary>
    /// <param name="name">
    /// The name of the values. <see cref="ParameterCoordinates.Standardized"/> adds <c>.z</c> to it for the sampled values.
    /// </param>
    /// <param name="prior">
    /// The distribution. Only <see cref="Normal"/> and <see cref="StudentT"/> have a standardized form. Each input is one
    /// value for all groups or one for each.
    /// </param>
    /// <param name="groups">The grouping. Its keys give the order of the values and their names in a summary.</param>
    /// <param name="coordinates">The values that the sampler moves.</param>
    /// <returns>The values, on the scale of the prior. Index them with the grouping to get one value per row.</returns>
    /// <remarks>
    /// This is <see cref="Parameter(string, RealDistribution, Dimension?, ParameterCoordinates)"/> with
    /// <see cref="Dimension.ForGroups"/>. A declared group without rows has a value too.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The prior or the grouping is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, an input of the prior does not fit, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    public Expr ParameterBy(string name, RealDistribution prior, GroupIndex groups, ParameterCoordinates coordinates) =>
        Parameter(name, prior, Dimension.ForGroups(groups), coordinates);

    /// <summary>Declares one coefficient for each column of a design, and chooses what the sampler moves.</summary>
    /// <param name="name">
    /// The name of the coefficients. <see cref="ParameterCoordinates.Standardized"/> adds <c>.z</c> to it for the sampled
    /// values.
    /// </param>
    /// <param name="schema">The design. The coefficients have the order of its columns.</param>
    /// <param name="prior">
    /// The distribution. Only <see cref="Normal"/> and <see cref="StudentT"/> have a standardized form. Each input is one
    /// value for all coefficients or one for each. Inputs pair with the columns by position, even if they have names.
    /// </param>
    /// <param name="coordinates">The values that the sampler moves.</param>
    /// <returns>The coefficients, on the scale of the prior.</returns>
    /// <remarks>
    /// <para>
    /// The choice matters if the model estimates the scale of the coefficients, for example to pull many slopes toward
    /// zero by an amount that the data decide. It does not change the model. With fixed numbers for the location and the
    /// scale, z is only the coefficient in other units, and warm-up already adapts to the units.
    /// </para>
    /// <para>
    /// <see cref="ParameterCoordinates.Values"/> samples the coefficients, as
    /// <see cref="Coefficients(string, DesignSchema, RealDistribution)"/> does.
    /// <see cref="ParameterCoordinates.Standardized"/> samples the distance of each coefficient from the location, divided
    /// by the scale, and calculates the coefficients from it. They keep their name and their columns. Starting values then
    /// belong to <c>name.z</c>. Both forms refuse an invalid location or scale, as
    /// <see cref="Parameter(string, RealDistribution, Dimension?, ParameterCoordinates)"/> does.
    /// </para>
    /// <para>
    /// A prior for slopes with an estimated scale rarely suits the intercept. Give the prior one scale for each column, and
    /// let the one for the intercept be a fixed number. A model that reads saved draws must use the same form.
    /// </para>
    /// </remarks>
    /// <example>
    /// Eight readings with three predictors say little about how far the slopes spread. With standardized values, 40 of 40
    /// seeds passed <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/>. With the coefficients themselves every
    /// seed gave divergences.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var design = new DesignMatrixBuilder().Intercept()
    ///     .Continuous&lt;double&gt;("sleep", [-1.2, 0.4, 0.9, -0.3, 1.5, -0.8, 0.1, -0.6])
    ///     .Continuous&lt;double&gt;("practice", [0.3, -1.1, 1.4, 0.2, -0.5, 1.0, -1.6, 0.3])
    ///     .Continuous&lt;double&gt;("noise", [0.7, 1.2, -0.4, -1.5, 0.1, 0.6, -0.9, 0.2]).Build();
    /// var model = new Model();
    /// var spread = model.Parameter("spread", new HalfNormal(1));
    /// var prior = new Normal(0, Functions.Concat(5, spread, spread, spread)); // the intercept has a fixed scale
    /// var beta = model.Coefficients("beta", design.Schema, prior, ParameterCoordinates.Standardized);
    /// var scores = Response.Gaussian([-0.1, -0.4, 2.3, 0.9, 0.8, 1.1, -1.2, 0.2]);
    /// model.Observe("score", new RegressionSpec(design, scores, Link.Identity), beta, standardDeviation: 1);
    /// var fit = model.Sample(new NutsOptions(1));
    /// System.Console.WriteLine(fit["beta"].Summary(1)); // the slope of sleep
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let design =
    ///     DesignMatrixBuilder().Intercept()
    ///         .Continuous&lt;float&gt;("sleep", [| -1.2; 0.4; 0.9; -0.3; 1.5; -0.8; 0.1; -0.6 |])
    ///         .Continuous&lt;float&gt;("practice", [| 0.3; -1.1; 1.4; 0.2; -0.5; 1.0; -1.6; 0.3 |])
    ///         .Continuous&lt;float&gt;("noise", [| 0.7; 1.2; -0.4; -1.5; 0.1; 0.6; -0.9; 0.2 |]).Build()
    /// let model = Model()
    /// let spread = model.Parameter("spread", HalfNormal 1.)
    /// let prior = Normal(0., Functions.Concat(Expr.FromDouble 5., spread, spread, spread))
    /// let beta = model.Coefficients("beta", design.Schema, prior, ParameterCoordinates.Standardized)
    /// let scores = Response.Gaussian([| -0.1; -0.4; 2.3; 0.9; 0.8; 1.1; -1.2; 0.2 |])
    /// model.Observe("score", RegressionSpec(design, scores, Link.Identity), beta, standardDeviation = Expr.FromDouble 1.)
    /// let fit = model.Sample(NutsOptions 1UL)
    /// printfn "%O" (fit["beta"].Summary 1)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The design or the prior is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, an input of the prior does not fit, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    public CoefficientExpr Coefficients(string name, DesignSchema schema, RealDistribution prior,
        ParameterCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(prior);
        if (!Enum.IsDefined(coordinates))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinates), coordinates, "Choose one of the defined coordinates.");
        }

        if (coordinates == ParameterCoordinates.Values)
        {
            var coefficients = Coefficients(name, schema, prior);
            CheckInBestFit(prior);
            return coefficients;
        }

        var values = DeclareStandardized(name, prior, new Dimension("coefficient", schema.ColumnCount), NameColumns(schema));
        _outputs[^1] = _outputs[^1] with { Schema = schema };

        // Sampled coefficients have the design and no element names, so these do not keep the names of the sampled values.
        return new CoefficientExpr(schema, values.WithoutDimension());
    }

    // The standardized values are not coefficients, so they take the names of the columns and not the design. A dimension
    // refuses a repeated name, which two columns can have. Their positions then tell them apart.
    private static Dimension NameColumns(DesignSchema schema)
    {
        string[] names = [.. schema.Columns.Select(column => column.DisplayName)];
        return names.Distinct(StringComparer.Ordinal).Count() == names.Length && !Array.Exists(names, string.IsNullOrWhiteSpace)
            ? new Dimension("coefficient", names) : new Dimension("coefficient", names.Length);
    }

    // The sampled values can have a dimension of their own, with the same length.
    private Expr DeclareStandardized(string name, RealDistribution prior, Dimension? dimension, Dimension? sampledDimension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (prior.Standardize() is not var (standard, location, scale))
        {
            throw new ArgumentException($"A {prior.Name} prior has no location and scale to take out. Use Normal or StudentT, or " +
                $"choose {nameof(ParameterCoordinates)}.{nameof(ParameterCoordinates.Values)}.", nameof(prior));
        }

        // Check everything before the model changes.
        prior.Validate(_owner, dimension?.Length ?? 1, nameof(prior), dimension);
        var sampled = name + ".z";
        CheckAvailable(name);
        CheckAvailable(sampled);

        _ = RefuseUnlessPositive(ref scale);
        if (ZeroIfFinite(location) is { } check)
        {
            // The density does not read values that only a prediction uses.
            AddPrior(Functions.Sum(check));
            AddInputCheck(check);
        }

        // The values have the groups and names of their own dimension, as a sampled parameter does, and not those of the inputs.
        var standardized = Parameter(sampled, standard, sampledDimension);
        AddChoice(name, CoordinateKind.Parameter, standardized: true, standardized, location, scale);
        var values = scale.WithoutDimension() * standardized;
        if (location is not { Operation: Operation.Constant, Length: 1 } || location.Data![0] != 0)
        {
            values = location.WithoutDimension() + values;
        }

        return Deterministic(name, values, dimension);
    }

    // Group effects only use their name as a prefix, so a variable or other group effects can have the same one.
    private CoordinateChoice GiveOwnName(CoordinateChoice choice) =>
        choice.OwnName is { } own && (_names.Contains(choice.Name) || _choices.Count(other => other.Name == choice.Name) > 1)
            ? choice with { Name = own } : choice;

    // If both inputs are numbers, the two forms differ only in their units, which warm-up learns anyway.
    private void AddChoice(string name, CoordinateKind kind, bool standardized, Expr sampled, Expr location, Expr scale)
    {
        if (location.Operation != Operation.Constant || scale.Operation != Operation.Constant)
        {
            _choices.Add(new CoordinateChoice(name, kind, standardized) { Parts = [new(sampled, location, scale)] });
        }
    }

    // The density reads the location and the scale of sampled values. A best fit leaves the density of a prior out.
    private void CheckInBestFit(RealDistribution prior)
    {
        if (prior.Standardize() is var (_, location, scale))
        {
            AddInputCheck(ZeroIfFinite(location));
            AddInputCheck(scale.Operation == Operation.Constant ? null : ZeroIfPositive(scale));
        }
    }

    private void AddInputCheck(Expr? check)
    {
        if (check is not null)
        {
            _inputChecks.Add(check);
        }
    }

    // Zero times a value is zero if the value is finite and NaN otherwise. A constant and a coordinate are always finite.
    private static Expr? ZeroIfFinite(Expr value) =>
        value.Operation is Operation.Constant or Operation.Parameter ? null : 0 * value;
}
