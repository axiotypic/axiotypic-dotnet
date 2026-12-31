// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Modeling;

public sealed class FormulaTests
{
    [Fact]
    public void RawSeriesOperatorsRequireTheFormulaImport()
    {
        const string Source = """
            using Axiotypic.DataFrames;
            static class Consumer
            {
                public static void Declare(Series<double> a, Series<double> b)
                {
                    _ = a + b;
                    _ = a * b;
                }
            }
            """;
        var token = TestContext.Current.CancellationToken;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Consumer", references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        string[] Errors(string import) => compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
            import + Source, cancellationToken: token)).GetDiagnostics(token)
            .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id).ToArray();

        Assert.Equal(["CS0019", "CS0019"], Errors(""));
        Assert.Empty(Errors("using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;"));
    }

    [Fact]
    public void ImpossibleDeclarationsFailBeforeReadingAFrame()
    {
        var y = Formula.Gaussian("y");
        var x = Formula.Continuous<double>("x");
        var full = Formula.Categorical<string>("g", Coding.Indicators());
        Assert.Throws<ArgumentException>(() => y.On(Formula.Intercept + full));
        Assert.Throws<ArgumentException>(() => y.On(full * x));
        Assert.Throws<ArgumentException>(() => y.On(full + Formula.Categorical<int>("h", Coding.Indicators())));
        Assert.Throws<ArgumentException>(() => y.On(Formula.Continuous<double>("y")));
        Assert.Throws<ArgumentException>(() => y.On(x, offset: Formula.FixedOffset("x")));
        Assert.Throws<ArgumentException>(() => y.On(x, offset: Formula.FixedOffset("y")));
        var scores = Series.Create([1d, 2], name: "y");
        var groups = Series.Create(["A", "B"], name: "g");
        var indicators = Categorical(groups, Coding.Indicators(), levels: ["A", "B"]);
        Assert.Throws<ArgumentException>(() => Gaussian(scores).On(Intercept + indicators));
        Assert.Equal(2, Gaussian(scores).On(indicators + indicators).Design.ColumnCount);
    }

    [Fact]
    public void UndeclaredCategoriesIdentifyTheInputAndHowToFixIt()
    {
        var scores = Series.Create([1d, 2], name: "y");
        var groups = Series.Create(["A", "B"], name: "group");
        DataFrame frame = [scores, groups];
        var formula = Formula.Gaussian("y").On(Formula.Categorical<string>("group", Coding.Treatment("A")));
        var named = Assert.Throws<ArgumentException>(() => formula.Bind(frame));
        var direct = Assert.Throws<ArgumentException>(() => Gaussian(scores).On(Categorical(groups)));
        Assert.Equal(named.Message, direct.Message);
        Assert.Contains("'group'", named.Message, StringComparison.Ordinal);
        Assert.Contains("explicit levels", named.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BothFormulaPathsReproduceEveryReferenceColumn()
    {
        var age = Series.Create(GroupExample.Ages.ToArray(), name: "age");
        var group = Series.Create(GroupExample.Groups.ToArray().Select(c => c.ToString()).ToArray(), name: "group",
            categories: new CategorySet<string>(["C", "B", "A"]));
        var y = Series.Create(new double[9], name: "score");
        DataFrame frame = [age, group, y];
        var named = Formula.Gaussian("score").On(Formula.Intercept
            + (Formula.Continuous<double>("age", Center.Mean) * Formula.Categorical<string>("group")));
        var direct = Gaussian(y).On(Intercept + (Continuous(age, Center.Mean) * Effect(group)));
        foreach (var spec in new[] { named.Bind(frame), direct })
        {
            Assert.Equal(GroupExample.Terms.ToArray(), spec.Design.Schema.Columns.Select(c => c.TermId));
            for (var row = 0; row < 9; row++)
            {
                Assert.Equal(GroupExample.Row(row).ToArray(), spec.Design.RowSpan(row).ToArray());
            }

            var schema = spec.Design.Schema;
            Assert.Equal([4, 5], schema.Interaction("group", "age").ColumnIndices);
            var beta = schema.BindCoefficients(GroupExample.Beta);
            Assert.Equal([2], Contrast.Difference(spec.Design, 5, 2).Evaluate(beta));
        }
    }

    [Fact]
    public void NumericSeriesCrossRatherThanMultiplyElementwise()
    {
        var age = Series.Create([2d], name: "age");
        var income = Series.Create([3], name: "income");
        var readAge = ReadOnlySeries.Create([2d], name: "age");
        var readIncome = ReadOnlySeries.Create([3], name: "income");
        var response = Gaussian(Series.Create([9d], name: "y"));
        foreach (var terms in new[] { age * income, readAge * readIncome, readAge * income, age * readIncome,
            Cross(age, income), Effect(age) * Effect(income), age + income + Interaction(age, income) })
        {
            var spec = response.On(terms);
            Assert.Equal([2, 3, 6], spec.Design.RowSpan(0).ToArray());
        }

        Assert.Equal([1, 2, 3], response.On(Intercept + age + income).Design.RowSpan(0).ToArray());
        Assert.Equal([1, 2, 3, 6], response.On(age + Intercept + (age * income)).Design.RowSpan(0).ToArray());
        Assert.Equal([2], response.On(age).Design.RowSpan(0).ToArray());
    }

    [Fact]
    public void InteractionOrderAndHierarchyAreResolvedOnTheCompleteFormula()
    {
        var x = Formula.Continuous<double>("x");
        var z = Formula.Continuous<int>("z");
        var y = Formula.Gaussian("y");
        var product = Formula.Interaction(z, x);
        Assert.Throws<ArgumentException>(() => y.On(x + product));
        Assert.Throws<ArgumentException>(() => y.On(x * x));
        var complete = y.On(product + x + z + (x * z) + Formula.Intercept + Formula.Intercept);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x"), ReadOnlySeries.Create([3], name: "z"),
            ReadOnlySeries.Create([4d], name: "y")];
        var spec = complete.Bind(frame);
        var schema = spec.Design.Schema;
        Assert.Equal([1, 6, 2, 3], spec.Design.RowSpan(0).ToArray());
        Assert.Equal("z:x", schema.Interaction("x", "z").Name);
        Assert.Equal([1, 2, 3], spec.Without(schema.Interaction("z", "x")).Design.RowSpan(0).ToArray());
        var additive = Formula.Include(Formula.Intercept, x + z);
        Assert.Equal([1, 2, 3], y.On(additive).Bind(frame).Design.RowSpan(0).ToArray());
        Assert.Equal([1], y.On(Formula.Intercept).Bind(frame).Design.RowSpan(0).ToArray());
    }

    [Fact]
    public void InterleavedInteractionsUseTheirOwnColumnsForTrainingPredictionAndReduction()
    {
        var a = Formula.Continuous<double>("a");
        var b = Formula.Continuous<int>("b");
        var g = Formula.Categorical<string>("g", Coding.Treatment("A"), ["A", "B", "C"]);
        var terms = Formula.Interaction(g, b) + (a * g) + b + (b * g);
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([3d], name: "a"), ReadOnlySeries.Create([5], name: "b"),
            ReadOnlySeries.Create(["C"], name: "g"), ReadOnlySeries.Create([7d], name: "y"),
        ];
        var spec = Formula.Gaussian("y").On(terms).Bind(frame);
        Assert.Equal([0, 5, 3, 0, 1, 0, 3, 5], spec.Design.RowSpan(0).ToArray());
        var schema = spec.Design.Schema;
        ReadOnlyDataFrame test =
        [
            ReadOnlySeries.Create([7d], name: "a"), ReadOnlySeries.Create([2], name: "b"),
            ReadOnlySeries.Create(["B"], name: "g"),
        ];
        Assert.Equal([2, 0, 7, 1, 0, 7, 0, 2], schema.Transform(test).RowSpan(0).ToArray());
        var reduced = spec.Without(schema.Interaction("g", "a"));
        Assert.Equal([2, 0, 7, 1, 0, 2], reduced.Design.Schema.Transform(test).RowSpan(0).ToArray());
    }

    [Fact]
    public void BindRejectsAmbiguousColumnsAndMissingTrainingDataCannotPoisonLaterBinds()
    {
        var formula = Formula.Gaussian("y").On(Formula.Continuous<double>("x", Center.Mean));
        var x = ReadOnlySeries.Create([1d, 3], name: "x");
        var y = ReadOnlySeries.Create([4d, 5], name: "y");
        ReadOnlyDataFrame duplicate = [x, x, y];
        ReadOnlyDataFrame twoResponses = [x, y, y];
        ReadOnlyDataFrame missing = [ReadOnlySeries.Create([1d, double.NaN], name: "x"), y];
        Assert.Throws<ArgumentException>(() => formula.Bind(duplicate));
        Assert.Throws<ArgumentException>(() => formula.Bind(twoResponses));
        Assert.Throws<ArgumentException>(() => formula.Bind(missing));
        ReadOnlyDataFrame valid = [x, y];
        Assert.Equal([-1], formula.Bind(valid).Design.RowSpan(0).ToArray());
    }

    [Fact]
    public void RebindingLearnsFreshTransformsAndOffsetsAndPredictionKeepsTheTrainingRules()
    {
        var formula = Formula.Gaussian<int>("score").On(Formula.Intercept + Formula.Continuous<double>("age", Center.Mean),
            offset: Formula.FixedOffset<float>("base"));
        var age = Series.Create([1d, 3], name: "age");
        var score = Series.Create([3, 4], name: "score");
        var shifts = Series.Create([2f, 1], name: "base");
        DataFrame first = [age, score, shifts];
        var a = formula.Bind(first);
        age[0] = 5;
        score[0] = 7;
        shifts[0] = 6;
        var b = formula.Bind(first);
        Assert.NotSame(a.Design.Schema, b.Design.Schema);
        Assert.Equal([1, -1], a.Design.RowSpan(0).ToArray());
        Assert.Equal([1, 1], b.Design.RowSpan(0).ToArray());
        Assert.Equal(3, Assert.IsType<GaussianResponse>(a.Response).Values[0]);
        Assert.Equal(7, Assert.IsType<GaussianResponse>(b.Response).Values[0]);
        Assert.Equal(2, a.Offset!.Values[0]);
        Assert.Equal(6, b.Offset!.Values[0]);
        ReadOnlyDataFrame fresh = [ReadOnlySeries.Create([6d], name: "age")];
        Assert.Equal([1, 4], a.Design.Schema.Transform(fresh).RowSpan(0).ToArray());
        Assert.Equal([1, 2], b.Design.Schema.Transform(fresh).RowSpan(0).ToArray());
    }

    [Fact]
    public void ReusingAFactorDoesNotCopyOrBoxItsLevelsAtOn()
    {
        const int Count = 4096;
        var factor = Formula.Categorical<int>("group", levels: [.. Enumerable.Range(0, Count)]);
        var terms = Formula.Intercept + factor * Formula.Continuous<double>("x");
        var response = Formula.Gaussian("y");
        _ = response.On(terms);

        var before = Axiotypic.Testing.AllocationCounter.Start();
        var formula = response.On(terms);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(formula);
        Assert.True(allocated < Count * sizeof(int), $"Binding the terms allocated {allocated} bytes.");
    }

    [Fact]
    public void DeclaredLevelOrderIsCopiedAndConflictsNeverDisappearInNormalization()
    {
        var response = Formula.Gaussian("y");
        string[] levels = ["B", "A"];
        var x = Formula.Categorical("g", Coding.Treatment("B"), levels);
        var recipe = response.On(x + Formula.Categorical<string>("g", Coding.Treatment("B"), ["B", "A"]));
        levels[0] = "changed";
        ReadOnlyDataFrame data = [ReadOnlySeries.Create(["A"], name: "g"), ReadOnlySeries.Create([1d], name: "y")];
        Assert.Equal([1], recipe.Bind(data).Design.RowSpan(0).ToArray());
        Assert.Throws<ArgumentException>(() => response.On(x + Formula.Categorical<string>("g", Coding.Treatment("B"), ["A", "B"])));
        Assert.Throws<ArgumentException>(() => response.On(x + Formula.Categorical<string>("g", Coding.Sum())));
        var a = Formula.Continuous<double>("a");
        Assert.Throws<ArgumentException>(() => response.On(a + Formula.Continuous<double>("a", Center.Mean)));
        Assert.Throws<ArgumentException>(() => response.On(a + Formula.Continuous<double>("a", scale: Scale.By(2))));
        Assert.Throws<ArgumentException>(() => response.On(a + Formula.Continuous<int>("a")));
        Assert.Throws<ArgumentException>(() => response.On(a + Formula.Categorical<double>("a", Coding.Sum())));
        Assert.Throws<ArgumentException>(() => response.On(a, (Link)99));
        Assert.Throws<ArgumentException>(() => response.On(a).Bind(data));
        Assert.Throws<ArgumentException>(() => response.On(Formula.Continuous<int>("g")).Bind(data));
    }

    [Fact]
    public void SeriesAreReadAtOnAndSnapshotsRetainComparersAndUnusedLevels()
    {
        var age = Series.Create([1d, 2], name: "age");
        var categories = CategorySet.Create(new SortedSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase));
        var group = Series.Create(["A", "B"], name: "group", categories: categories);
        var y = Series.Create([2, 3], name: "y");
        var outcome = Gaussian(y);
        var terms = Intercept + age * group;
        age[1] = 5;
        y[1] = 7;
        var spec = outcome.On(terms, offset: Offset.Fixed([2d, 1]));
        age[1] = 9;
        y[1] = 11;
        categories.Clear();
        Assert.Equal(7, Assert.IsType<GaussianResponse>(spec.Response).Values[1]);
        Assert.Equal([1, 5, 1, 0, 5, 0], spec.Design.RowSpan(1).ToArray());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["c"], name: "group"), ReadOnlySeries.Create([4d], name: "age")];
        Assert.Equal([1, 4, 0, 1, 0, 4], spec.Design.Schema.Transform(frame).RowSpan(0).ToArray());
    }

    [Fact]
    public void MetadataOverridesNumericStorageAndAmbiguousInputsAreRejected()
    {
        var y = Gaussian(ReadOnlySeries.Create([3, 4], name: "y"));
        var codes = Series.Create([7, 3], name: "x", categories: CategorySet.CreateOrdered<int>(7, 5, 3));
        var spec = y.On(Intercept + codes);
        Assert.Equal([1, 0, 1], spec.Design.RowSpan(1).ToArray());
        Assert.Throws<ArgumentException>(() => y.On(Intercept + codes + Series.Create([7, 3], name: "x")));
        Assert.Throws<ArgumentException>(() => y.On(Series.Create([1], name: "age")));
        Assert.Throws<ArgumentException>(() => y.On(Series.Create([1, 2])));
        Assert.Throws<ArgumentException>(() => y.On(Series.Create(["A", "B"], name: "label")));
        Assert.Throws<ArgumentException>(() => y.On(Continuous(codes)));
    }
}
