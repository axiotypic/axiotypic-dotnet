// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Modeling;

public sealed class VaryingTests
{
    [Fact]
    public void SeriesNamedAndBuilderBindTheSameSchoolLines()
    {
        var age = ReadOnlySeries.Create([-1d, -1, 0, 1, 1, 0], name: "age10");
        var school = ReadOnlySeries.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: ReadOnlyCategorySet.CreateOrdered<string>("A", "B", "C"));
        var hits = ReadOnlySeries.Create([3, 4, 5, 7, 8, 5], name: "successes");
        var trials = ReadOnlySeries.Create([10, 10, 10, 10, 10, 10], name: "trials");
        ReadOnlyDataFrame frame = [hits, school, trials, age];
        var line = Intercept + age;
        var direct = Binomial(hits, trials).On(line + (line | school) + Varying(line, school));
        var namedLine = Formula.Intercept + Formula.Continuous<double>("age10");
        var named = Formula.Binomial("successes", "trials").On(namedLine + (namedLine | Formula.Group<string>("school")));
        var design = new DesignMatrixBuilder().Intercept().Continuous(age).Build();
        var fixedOnly = new RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit);
        var built = fixedOnly.WithVarying(GroupIndex.Create(school), design);
        Assert.Empty(fixedOnly.Varying);
        foreach (var spec in new[] { direct, named.Bind(frame), built })
        {
            var block = Assert.Single(spec.Varying);
            Assert.Equal(Covariance.Unstructured, block.Covariance);
            Assert.Equal(["A", "B", "C"], Assert.IsType<GroupIndex<string>>(block.Groups).Keys);
            Assert.Equal([1, 0, 2, 1, 2, 0], block.Groups.Codes.ToArray());
            Assert.Same(spec.Design.Schema.Inputs[0], block.Design.Schema.Inputs[0]);
            Assert.Equal(trials.AsReadOnlySpan().ToArray(), Assert.IsType<BinomialResponse>(spec.Response).Trials.ToArray());
            for (var i = 0; i < age.Length; i++)
            {
                Assert.Equal(design.RowSpan(i).ToArray(), block.Design.RowSpan(i).ToArray());
                Assert.Equal(design.RowSpan(i).ToArray(), spec.Design.RowSpan(i).ToArray());
            }
        }

        var reordered = ReadOnlySeries.Create(school.AsReadOnlySpan().ToArray(), name: "school",
            categories: ReadOnlyCategorySet.CreateOrdered<string>("C", "B", "A"));
        ReadOnlyDataFrame second = [age, hits, trials, reordered];
        Assert.Equal([1, 2, 0, 1, 0, 2], named.Bind(second).Varying[0].Groups.Codes.ToArray());
    }

    [Fact]
    public void TypedLookupPreservesAliasesUnusedKeysAndFittedOrder()
    {
        var source = Series.Create(["B", "A"], name: "school",
            categories: CategorySet.Create(new HashSet<string>(["C", "B", "A"], StringComparer.OrdinalIgnoreCase)));
        var index = GroupIndex.Create(source);
        source[0] = "C";
        Assert.Equal(["A", "B", "C"], index.Keys);
        Assert.Equal([1, 0], index.Codes.ToArray());
        Assert.Equal(3, index.Count);
        var mapped = index.Map(["c", "b", "c"]);
        Assert.True(index.SharesLevels(mapped));
        var separate = GroupIndex.Create(source);
        Assert.Equal(index.Keys, separate.Keys);
        Assert.False(index.SharesLevels(separate));
        Assert.Equal([2, 1, 2], mapped.Codes.ToArray());
        Assert.Throws<ArgumentException>(() => index.Map(["D"]));
        Assert.Throws<ArgumentException>(() => GroupIndex.Create(source, ["a", "A", "C"]));
        var plain = Series.Create([4, 3], name: "id");
        Assert.Throws<ArgumentException>(() => GroupIndex.Create(plain));
        Assert.Throws<ArgumentException>(() => GroupIndex.Create(plain, [4]));
        Assert.Throws<ArgumentException>(() => GroupIndex.Create(Series.Create([0d, double.NaN], name: "key"), [0d]));
        Assert.Equal([1, 0], GroupIndex.Create(plain, [3, 4]).Codes.ToArray());
    }

    [Fact]
    public void SeparateBlocksSurviveReductionReplacementAndRowSelection()
    {
        var x = Series.Create([1d, 3, 8], name: "x");
        var group = Series.Create([2, 1, 2], name: "g");
        var y = Series.Create([2, 0, 1], name: "y");
        var slope = Continuous(x, Center.Mean);
        var spec = Poisson(y).On(Intercept + slope + Varying(Intercept, group, levels: [1, 2, 3])
            + Varying(slope, group, Covariance.Diagonal, [1, 2, 3]), offset: Offset.LogExposure([1d, 2, 4]));
        x[0] = 100;
        group[0] = 1;
        var reduced = spec.Without(spec.Design.Schema.Term("x"));
        var changed = reduced.WithResponse(Response.Poisson([3, 1, 0]));
        var selected = changed.SelectRows([2, 0, 2]);
        Assert.Equal(1, selected.Design.ColumnCount);
        Assert.Equal(2, selected.Varying.Count);
        Assert.NotSame(spec.Varying[0], reduced.Varying[0]);
        Assert.Same(spec.Varying[1].Design.Schema, selected.Varying[1].Design.Schema);
        Assert.True(spec.Varying[0].Groups.SharesLevels(selected.Varying[1].Groups));
        Assert.All(selected.Varying, block => Assert.Equal(3, block.Groups.Count));
        Assert.Equal([1, 1, 1], selected.Varying[0].Groups.Codes.ToArray());
        Assert.Equal(Covariance.Diagonal, selected.Varying[1].Covariance);
        Assert.Equal(4, selected.Varying[1].Design[0, 0]);
        Assert.Equal(-3, selected.Varying[1].Design[1, 0]);
        Assert.Equal([0, 3, 0], Assert.IsType<PoissonResponse>(selected.Response).Counts.ToArray());
        Assert.Equal([Math.Log(4), 0, Math.Log(4)], selected.Offset!.Values.ToArray());
        var beta = selected.Design.Schema.BindCoefficients([1]);
        Assert.Throws<InvalidOperationException>(() => selected.LinearPredictor(beta));
        Assert.Throws<InvalidOperationException>(() => selected.PredictMean(beta));
    }

    [Fact]
    public void CrossedFactorsCanShareASlopeButBuilderInputsMustAgree()
    {
        var x = Series.Create([1d, 3, 5], name: "x");
        var a = Series.Create(["A", "A", "B"], name: "a");
        var b = Series.Create([1, 2, 1], name: "b");
        var response = Gaussian(Series.Create([0d, 1, 2], name: "y"));
        var spec = response.On(Intercept + Varying(Effect(x), a, levels: ["A", "B"])
            + Varying(Intercept + x, b, levels: [1, 2]));
        Assert.Equal([0, 0, 1], spec.Varying[0].Groups.Codes.ToArray());
        Assert.Equal([0, 1, 0], spec.Varying[1].Groups.Codes.ToArray());
        Assert.Same(spec.Varying[0].Design.Schema.Inputs[0], spec.Varying[1].Design.Schema.Inputs[0]);

        var fixedOnly = response.On(Intercept + x);
        var groups = GroupIndex.Create(b, [1, 2]);
        var wrongRows = new DesignMatrixBuilder().Continuous<double>("x", [1, 5, 3]).Build();
        var wrongCenter = new DesignMatrixBuilder().Continuous(x, Center.Mean).Build();
        Assert.Throws<ArgumentException>(() => fixedOnly.WithVarying(groups, wrongRows));
        Assert.Throws<ArgumentException>(() => fixedOnly.WithVarying(groups, wrongCenter));
    }

    [Fact]
    public void RepeatedGroupNamesRequireOneFittedLookupAndIdenticalCodes()
    {
        var school = Series.Create(["A", "B"], name: "school",
            categories: CategorySet.Create(new HashSet<string>(["A", "B"], StringComparer.OrdinalIgnoreCase)));
        var groups = GroupIndex.Create(school);
        var ordinal = GroupIndex.Create(Series.Create(["A", "B"], name: "school"), ["A", "B"]);
        var intercept = new DesignMatrixBuilder(2).Intercept().Build();
        var slope = new DesignMatrixBuilder().Continuous<double>("age", [-1, 1]).Build();
        var spec = new RegressionSpec(intercept, Response.Gaussian([1d, 2]), Link.Identity)
            .WithVarying(groups, intercept);
        Assert.Throws<ArgumentException>(() => spec.WithVarying(ordinal, slope));
        Assert.Throws<ArgumentException>(() => spec.WithVarying(GroupIndex.Create(school), slope));
        Assert.Throws<ArgumentException>(() => spec.WithVarying(groups.Map(["B", "A"]), slope));
        var paired = spec.WithVarying(groups.Map(["a", "b"]), slope);
        Assert.True(paired.Varying[0].Groups.SharesLevels(paired.Varying[1].Groups));
    }

    [Fact]
    public void GroupNamesAreCapturedBeforeTheSeriesIsRenamed()
    {
        var first = Series.Create([1, 2], name: "school");
        var second = Series.Create([2, 1], name: "class");
        var y = Gaussian(Series.Create([1d, 2], name: "y"));
        var terms = Intercept + Varying(Intercept, first, levels: [1, 2]) + Varying(Intercept, second, levels: [1, 2]);
        first.Name = "class";
        first[1] = 1;
        var bound = y.On(terms);
        Assert.Equal(["school", "class"], bound.Varying.Select(b => b.Groups.Name));
        Assert.Equal([0, 0], bound.Varying[0].Groups.Codes.ToArray());
        first.Name = null;
        Assert.Equal("school", y.On(terms).Varying[0].Groups.Name);
    }

    [Fact]
    public void FormulaRequiresOneSourcePerNameAcrossGroupingAndPredictorRoles()
    {
        var first = Series.Create(["A", "B"], name: "school", categories: new CategorySet<string>(["A", "B"]));
        var second = Series.Create(["A", "B"], name: "school", categories: new CategorySet<string>(["A", "B"]));
        var y = Gaussian(Series.Create([1d, 2], name: "y"));
        var block = Varying(Intercept, first);
        Assert.Single(y.On(Intercept + Categorical(first) + block).Varying);
        Assert.Throws<ArgumentException>(() => y.On(Intercept + Categorical(second) + block));
        Assert.Throws<ArgumentException>(() => y.On(Intercept + block + Categorical(second)));
        var x = Series.Create([1, 2], name: "x");
        var other = Series.Create([2, 1], name: "x");
        Assert.Throws<ArgumentException>(() => y.On(Intercept + Varying(Effect(x), other, levels: [1, 2])));
        Assert.Throws<ArgumentException>(() => Formula.Gaussian("y").On(Formula.Intercept +
            (Formula.Intercept | Formula.Group<int>("school")) + Formula.Categorical<string>("school")));
    }

    [Fact]
    public void BuilderChecksGroupingAgainstEncodedFactorsInObservationOrder()
    {
        var groups = GroupIndex.Create(Series.Create(["A", "B", "C"], name: "school"), ["C", "B", "A"]);
        var local = new DesignMatrixBuilder(3).Intercept().Build();
        foreach (var coding in new[] { Coding.Treatment("B"), Coding.Sum(), Coding.Indicators() })
        {
            var design = new DesignMatrixBuilder()
                .Categorical<string>("school", ["A", "B", "C"], ["A", "B", "C"], coding).Build();
            var spec = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity);
            Assert.Single(spec.WithVarying(groups, local).Varying);
            Assert.Throws<ArgumentException>(() => spec.WithVarying(groups.Map(["B", "A", "C"]), local));
            var wrongType = GroupIndex.Create(Series.Create([1, 2, 3], name: "school"), [1, 2, 3]);
            Assert.Throws<ArgumentException>(() => spec.WithVarying(wrongType, local));
        }
    }

    [Fact]
    public void GroupingMatchesTransformedLocalInputsAcrossBlocksInEitherOrder()
    {
        var school = GroupIndex.Create(Series.Create([1, 2], name: "school"), [1, 2]);
        var site = GroupIndex.Create(Series.Create([2, 1], name: "site"), [1, 2]);
        var intercept = new DesignMatrixBuilder(2).Intercept().Build();
        var slope = new DesignMatrixBuilder().Continuous<int>("school", [1, 2], Center.Mean, Scale.By(2)).Build();
        var spec = new RegressionSpec(intercept, Response.Gaussian([1d, 2]), Link.Identity);
        var reversed = school.Map([2, 1]);
        Assert.Single(spec.WithVarying(school, slope).Varying);
        Assert.Throws<ArgumentException>(() => spec.WithVarying(reversed, slope));
        Assert.Throws<ArgumentException>(() => spec.WithVarying(site, slope).WithVarying(reversed, intercept));
        Assert.Throws<ArgumentException>(() => spec.WithVarying(reversed, intercept).WithVarying(site, slope));
        Assert.Equal(2, spec.WithVarying(site, slope).WithVarying(school, intercept).Varying.Count);
    }

    [Fact]
    public void InvalidDeclarationsAreRejectedAndLocalMissingValuesAreReported()
    {
        var x = Series.Create([1d, double.NaN], name: "x");
        var y = Series.Create([1d, 3], name: "y");
        var g = Series.Create(["A", "A"], name: "school", categories: new CategorySet<string>(["A", "B"]));
        var slope = Varying(Effect(x), g);
        var spec = Gaussian(y).On(Intercept + slope);
        Assert.Equal(new MissingObservation("x", 1), Assert.Single(spec.Missing));
        Assert.Throws<InvalidOperationException>(() => spec.SelectRows([0]));
        Assert.Throws<ArgumentException>(() => Gaussian(y).On(slope));
        Assert.Throws<ArgumentException>(() => Gaussian(y).On(Intercept + slope + (Intercept + x | g)));
        Assert.Throws<ArgumentException>(() => Gaussian(y).On(Intercept + slope + Continuous(x, Center.At(1))));
        Assert.Throws<ArgumentException>(() => Varying(Effect(g), g));
        Assert.Throws<ArgumentException>(() => Varying(Effect(x) * Effect(y), g));
        Assert.Throws<ArgumentException>(() => Varying(slope, g));
        Assert.Throws<ArgumentOutOfRangeException>(() => Varying(Intercept, g, (Covariance)77));
        Assert.Throws<ArgumentException>(() => Formula.Gaussian("y").On(Formula.Intercept +
            (Formula.Intercept | Formula.Group<int>("y"))));
        var groups = GroupIndex.Create(g);
        Assert.Throws<ArgumentException>(() => spec.WithVarying(groups, new DesignMatrixBuilder(1).Intercept().Build()));
        Assert.Throws<ArgumentException>(() => spec.WithVarying(groups, new DesignMatrixBuilder().Categorical(g, Coding.Treatment("A")).Build()));
        Assert.Throws<ArgumentException>(() => spec.WithVarying(groups, spec.Varying[0].Design));
    }
}
