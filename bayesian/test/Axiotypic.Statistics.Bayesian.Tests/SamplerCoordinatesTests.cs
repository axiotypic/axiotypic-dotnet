// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SamplerCoordinatesTests
{
    private const ParameterCoordinates Values = ParameterCoordinates.Values;
    private const ParameterCoordinates Standardized = ParameterCoordinates.Standardized;

    private static readonly double[] s_age = [-1, -1, 0, 1, 1, 0];
    private static readonly double[] s_study = [-1, 1, 1, 1, -1, -1];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Declarations =>
    [
        "normal", "normal by element", "student", "student by element", "chain", "coefficients",
        "intercepts", "intercepts and slopes", "correlated slopes", "three correlated columns", "slope without a population value",
        "effects", "table",
    ];

    // Each name stands for one model that can declare its values in both forms.
    private static Model Declare(string name, ParameterCoordinates form) => name switch
    {
        "normal" or "normal by element" or "student" or "student by element" =>
            Levels(name.StartsWith("student", StringComparison.Ordinal), name.EndsWith("element", StringComparison.Ordinal), form),
        "chain" => Chain(form),
        "coefficients" => Slopes(form),
        "effects" => Effects(form),
        "table" => Table(form),
        "intercepts" => Schools(1, correlated: false, population: true, form),
        "intercepts and slopes" => Schools(2, correlated: false, population: true, form),
        "correlated slopes" => Schools(2, correlated: true, population: true, form),
        "three correlated columns" => Schools(3, correlated: true, population: true, form),
        _ => Schools(3, correlated: true, population: false, form),
    };

    private static Model Levels(bool student, bool byElement, ParameterCoordinates form)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 2));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var location = byElement ? mean * Expr.Constant([0.5, -1, 2, 0]) : mean;
        var scale = byElement ? spread * Expr.Constant([1, 2, 0.5, 3]) : spread;
        var level = model.Parameter("level",
            student ? new StudentT(model.Parameter("freedom", new Gamma(6, 1)), location, scale) : new Normal(location, scale),
            new Dimension("site", 4), form);
        model.Observe("y", new Normal(level, 0.5), [1.2, -0.3, 0.4, 2.5]);
        return model;
    }

    // The location of the last values reads values that change too.
    private static Model Chain(ParameterCoordinates form)
    {
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var first = model.Parameter("first", new Normal(0, spread), new Dimension("site", 2), form);
        var second = model.Parameter("second", new Normal(first[1], Functions.Exp(first[0])), new Dimension("plot", 3), form);
        model.Observe("y", new Normal(second, 0.5), [1.2, -0.3, 0.4]);
        return model;
    }

    private static Model Slopes(ParameterCoordinates form)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("age", s_age).Continuous<double>("study", s_study).Build();
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, Functions.Concat(5, spread, spread)), form);
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([1.2, -0.3, 0.4, 2.5, 0.1, -1]), Link.Identity), beta, standardDeviation: 1);
        return model;
    }

    private static Model Effects(ParameterCoordinates form)
    {
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var effects = model.ZeroSumEffects("effect", spread, new Dimension("site", 4),
            form == Values ? ZeroSumCoordinates.EffectScale : ZeroSumCoordinates.StandardNormal);
        model.Observe("y", new Normal(effects, 0.5), [1.2, -0.3, 0.4, 2.5]);
        return model;
    }

    private static Model Table(ParameterCoordinates form)
    {
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var table = model.ZeroSumTable("cell", spread, new Dimension("row", 2), new Dimension("column", 3),
            form == Values ? ZeroSumCoordinates.EffectScale : ZeroSumCoordinates.StandardNormal);
        model.Observe("y", new Normal(table.Values, 0.5), [1.2, -0.3, 0.4, 2.5, 0.1, -1]);
        return model;
    }

    // As in GroupCoordinatesTests. Without a population value, the third column varies around zero.
    private static Model Schools(int columns, bool correlated, bool population, ParameterCoordinates? form)
    {
        var age = Series.Create(s_age, name: "age");
        var study = Series.Create(s_study, name: "study");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school", categories: new CategorySet<string>(["A", "B", "C", "D"]));
        var line = columns == 1 ? Intercept : columns == 2 ? Intercept + age : Intercept + age + study;
        var spec = Binomial(Series.Create([3, 4, 5, 7, 8, 5], name: "y"), 10).On((population ? Intercept + study + age : Intercept + age)
            + Varying(line, school, correlated ? Covariance.Unstructured : Covariance.Diagonal));
        HalfNormal[] scales = [.. Enumerable.Range(0, columns).Select(i => new HalfNormal(i == 0 ? 1 : 0.5))];
        var prior = correlated ? GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2)) : GaussianGroupPrior.Diagonal(scales);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = form is not { } choice ? model.GroupEffects("school", spec.Varying[0], prior)
            : model.GroupEffects("school", spec.Varying[0], prior, beta, choice == Values ? GroupCoordinates.GroupMeans : GroupCoordinates.StandardNormal);
        model.Observe("y", spec, beta, varying: [effects]);
        return model;
    }

    [Theory]
    [MemberData(nameof(Declarations))]
    public void TheSamplerSeesTheModelInItsOtherForm(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Compare(Declare(name, Values), Declare(name, Standardized));
        Compare(Declare(name, Standardized), Declare(name, Values));
    }

    // The regression says which coefficients the group means lie around.
    [Fact]
    public void GroupEffectsFindTheirPopulationValuesInTheRegression() =>
        Compare(Schools(3, correlated: true, population: true, form: null), Schools(3, correlated: true, population: true, Values));

    // Without a population value for any column, the group means vary around zero, as in the model that declares them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GroupEffectsWithoutPopulationValuesVaryAroundZero(bool correlated)
    {
        Compare(Declare(null), Declare(GroupCoordinates.GroupMeans));
        Compare(Declare(GroupCoordinates.GroupMeans), Declare(null));

        Model Declare(GroupCoordinates? form)
        {
            var (age, study) = (Series.Create(s_age, name: "age"), Series.Create(s_study, name: "study"));
            var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school", categories: new CategorySet<string>(["A", "B", "C"]));
            var spec = Gaussian(Series.Create([1.2, -0.3, 0.4, 2.5, 0.1, -1], name: "y")).On(Intercept
                + Varying(age + study, school, correlated ? Covariance.Unstructured : Covariance.Diagonal));
            HalfNormal[] scales = [new(1), new(0.5)];
            var prior = correlated ? GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2)) : GaussianGroupPrior.Diagonal(scales);
            var model = new Model();
            var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
            var effects = form is { } choice ? model.GroupEffects("school", spec.Varying[0], prior, beta, choice)
                : model.GroupEffects("school", spec.Varying[0], prior);
            model.Observe("y", spec, beta, 1, varying: [effects]);
            return model;
        }
    }

    // The position, the log density and its gradient all match those of the model that declares the other form.
    private static void Compare(Model declared, Model other)
    {
        var (model, expected) = (declared.Compile(), other.Compile());
        Assert.NotEmpty(model.CoordinateChoices);
        var changed = new SamplerCoordinates(model, model.CoordinateChoices);
        var (first, second) = (new double[model.CoordinateCount], new double[model.CoordinateCount]);
        var random = new Philox(7);
        for (var i = 0; i < 20; i++)
        {
            double[] position = [.. first.Select(_ => (4 * random.NextDouble()) - 2)];
            var density = changed.Evaluate(position, first);
            Assert.Equal(expected.Evaluate(position, second), density, 1e-9 * Math.Max(1, Math.Abs(density)));
            var size = Math.Max(1, second.Max(Math.Abs));
            Assert.All(first.Zip(second), pair => Assert.Equal(pair.Second, pair.First, 1e-9 * size));

            // The draws keep the position and the log density of the model.
            var converted = position.ToArray();
            var difference = changed.ToModel(converted);
            Assert.Equal(model.Evaluate(converted, second), density - difference, 1e-9 * Math.Max(1, Math.Abs(density)));
        }
    }

    [Fact]
    public void OnlyValuesWithAnEstimatedLocationOrScaleHaveAnotherForm()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var fixedForm = model.Parameter("fixed", new Normal(1, 2), new Dimension("a", 2), Standardized);
        var around = model.Parameter("around", new Normal(mean, 2));
        var wide = model.Parameter("wide", new StudentT(4, 0, scale), new Dimension("b", 2), Standardized);
        var positive = model.Parameter("positive", new LogNormal(mean, scale));
        var written = mean + (scale * model.Parameter("z", new Normal(0, 1), new Dimension("c", 2)));
        model.Observe("y", new Normal(fixedForm + around + wide + positive + written, 1), [1, 2]);
        var choices = model.Compile().CoordinateChoices;
        Assert.Equal([("around", false), ("wide", true)], choices.Select(choice => (choice.Name, choice.IsStandardized)));
    }

    // The model refuses a scale below zero, and so must the sampler in its other form.
    [Theory]
    [InlineData(Values)]
    [InlineData(Standardized)]
    public void AScaleBelowZeroIsRefused(ParameterCoordinates form)
    {
        var model = new Model();
        var scale = model.Parameter("scale", new Normal(1, 1));
        model.Observe("y", new Normal(model.Parameter("x", new Normal(0, scale), dimension: null, form), 1), [0.5]);
        var compiled = model.Compile();
        var changed = new SamplerCoordinates(compiled, compiled.CoordinateChoices);
        var gradient = new double[2];
        Assert.True(double.IsFinite(changed.Evaluate([0.5, 0.3], gradient)));
        Assert.Equal(double.NegativeInfinity, changed.Evaluate([-0.5, 0.3], gradient, out var rejection));
        Assert.False(rejection.FiniteDensity);
        Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-0.5, 0.3], gradient));
    }

    // The supplied values have the form of the model. The sampler draws the others in its own form.
    [Theory]
    [InlineData(Values, false)]
    [InlineData(Values, true)]
    [InlineData(Standardized, false)]
    [InlineData(Standardized, true)]
    public void StartingValuesKeepTheirMeaning(ParameterCoordinates form, bool everything)
    {
        var model = Chain(form).Compile();
        var changed = new SamplerCoordinates(model, model.CoordinateChoices);
        double[] supplied = [-0.4, 0.3, double.NaN, 0.7, -1.2, 0.25];
        if (everything)
        {
            supplied[2] = 1.1;
        }

        double[] position = [.. supplied.Select(value => double.IsNaN(value) ? 0.6 : value)];
        changed.PlaceStart(position, supplied);
        if (!everything)
        {
            Assert.Equal(0.6, position[2]);
        }

        changed.ToModel(position);
        Assert.All(supplied.Zip(position), pair => Assert.True(double.IsNaN(pair.First) || Math.Abs(pair.First - pair.Second) < 1e-12));
    }

    [Theory]
    [InlineData(Values)]
    [InlineData(Standardized)]
    public void ARunKeepsItsDrawsInTheFormOfTheModel(ParameterCoordinates form)
    {
        var model = Levels(student: false, byElement: true, form).Compile();
        var options = new NutsOptions(3) { Warmup = 100, Draws = 20 };
        var start = new double[][] { [0.5, 0.2, 1, -0.3, double.NaN, 2] };
        var fit = NutsSampler.SampleChanged(new SamplerCoordinates(model, model.CoordinateChoices), options, [.. Enumerable.Repeat(start[0], 4)], Token)
            .ToPosterior(Token);
        var gradient = new double[model.CoordinateCount];
        for (var draw = 0; draw < options.Draws; draw++)
        {
            double[] position = [Draw("mean"), Math.Log(Draw("spread")), .. Enumerable.Range(0, 4).Select(i => Draw(form == Values ? "level" : "level.z", i))];
            Assert.Equal(model.Evaluate(position, gradient), fit.Statistics(1)[draw].LogDensity, 1e-9);

            double Draw(string name, int element = 0) => fit[name].ToChainArrays(element)[1][draw];
        }
    }

    [Fact]
    public void WithoutAChangeTheDrawsAreThoseOfAnOrdinaryFit()
    {
        var model = Levels(student: false, byElement: false, Values).Compile();
        var options = new NutsOptions(3) { Warmup = 100, Draws = 20 };
        var expected = model.Sample(options, cancellationToken: Token);
        var fit = NutsSampler.SampleChanged(new SamplerCoordinates(model, []), options, null, Token).ToPosterior(Token);
        Assert.Equal(expected["level"].ToArray(3), fit["level"].ToArray(3));
        Assert.Equal(expected.Statistics(2).ToArray(), fit.Statistics(2).ToArray());
    }

    [Fact]
    public void TheNumberOfWorkersDoesNotChangeTheResult()
    {
        const int Rows = 20_000;
        var model = new Model();
        var level = model.Parameter("level", new Normal(model.Parameter("mean", new Normal(0, 1)), model.Parameter("spread", new HalfNormal(1))),
            new Dimension("site", 50));
        int[] site = [.. Enumerable.Range(0, Rows).Select(i => i % 50)];
        model.Observe("y", new Normal(level[site], 1), [.. site.Select(i => i / 25.0)]);
        var compiled = model.Compile();
        var changed = new SamplerCoordinates(compiled, compiled.CoordinateChoices);
        Assert.True(changed.RepaysWorkers);
        double[] position = [.. Enumerable.Range(0, compiled.CoordinateCount).Select(i => (i % 7 * 0.3) - 1)];
        var (first, second) = (new double[position.Length], new double[position.Length]);
        Assert.Equal(changed.Evaluate(position, first, 1, out _), changed.Evaluate(position, second, 4, out _));
        Assert.Equal(first, second);
    }

    [Fact]
    public void AnEvaluationAllocatesNothing()
    {
        var model = Declare("three correlated columns", Standardized).Compile();
        var changed = new SamplerCoordinates(model, model.CoordinateChoices);
        var (position, gradient) = (new double[model.CoordinateCount], new double[model.CoordinateCount]);
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            changed.Evaluate(position, gradient);
            return gradient;
        }));
    }

    [Fact]
    public void ALimitStopsARunThatWouldPassIt()
    {
        var model = Levels(student: false, byElement: false, Values).Compile();
        var target = new SamplerCoordinates(model, model.CoordinateChoices, limit: 2);
        var (position, gradient) = (new double[model.CoordinateCount], new double[model.CoordinateCount]);
        target.Evaluate(position, gradient);
        target.Evaluate(position, gradient);
        Assert.Throws<WorkLimitException>(() => target.Evaluate(position, gradient));
        Assert.Equal(2, target.Evaluations);
    }
}
