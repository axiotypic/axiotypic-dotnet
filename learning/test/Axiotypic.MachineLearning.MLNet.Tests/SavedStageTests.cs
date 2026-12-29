// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.IO.Compression;
using System.Numerics.Tensors;
using System.Text;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Finds out which combinations of ML.NET stages and an Axiotypic regression survive a save and a load.</summary>
/// <remarks>
/// <see cref="ALoadInANewProcessGivesTheSameScores"/> runs <see cref="Write"/> and <see cref="Read"/> in a process each,
/// so nothing passes between them except the files. Run alone, each test does both halves in its own folder.
/// The scores must be equal, bit for bit. Neither format rounds a number.
/// </remarks>
public sealed class SavedStageTests
{
    private const string FolderVariable = "AXIOTYPIC_MLNET_STAGES";
    private const string FromFile = "axiotypic.test.regressionFile";
    private const string FromText = "axiotypic.test.regressionText";

    // Every seventh row has no kind, which gives it no slot. Otherwise the slots would add up to 1 in each row, and least
    // squares, which has an intercept, would refuse them.
    private static readonly House[] s_rows = [.. Enumerable.Range(0, 30).Select(row => new House
    {
        Size = (row * 7 % 13) - 4.5f,
        Kind = row % 7 == 6 ? "" : "k" + (row % 6),
        Label = (row * 5 % 17) + (row % 6),
    })];

    // The mappings below have no way to receive a path from ML.NET. Only the tests of this class use it, one at a time.
    private static string s_folder = "";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AStageWorksInAnMLNetPipeline()
    {
        var context = new MLContext(seed: 1);
        var rows = context.Data.LoadFromEnumerable(s_rows);
        var plan = Transforms(context).Append(new RegressionStage<FittedPipeline<RidgeRegressionModel>>(Example.Plan))
            .Append(context.Transforms.CopyColumns("Prediction", "Score"));

        var fitted = plan.Fit(rows);

        var scores = Example.Column<float>(fitted.Transform(rows), "Prediction");
        var features = Transforms(context).Fit(rows).Transform(rows);
        Assert.Equal(Example.Plan.Fit(features, cancellationToken: Token).Predict(features, cancellationToken: Token)
            .Select(score => (float)score), scores);

        // This scores one object at a time, through the row mapper of each stage.
        using var engine = context.Model.CreatePredictionEngine<House, Scored>(fitted);
        Assert.Equal(scores, s_rows.Select(row => engine.Predict(row).Prediction));
        Assert.Equal(3, context.Regression.CrossValidate(rows, plan, 3).Count);

        var stage = new RegressionStage<FittedPipeline<RidgeRegressionModel>>(Example.Plan);
        Assert.Throws<ArgumentException>(() => stage.GetOutputSchema(new SchemaShape([])));
    }

    [Fact]
    public void Write() => InFolder(WriteAll);

    [Fact]
    public void Read() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            WriteAll(folder);
        }

        // One file from ML.NET and one from Axiotypic, which the program puts together again.
        CheckTwoFiles<RidgeRegressionModel>("ridge");
        CheckTwoFiles<OrdinaryLeastSquaresRegressionModel>("leastSquares");
        CheckTwoFiles<MeanRegressionModel>("mean");

        // One file from ML.NET, where a mapping finds the Axiotypic file or text by itself.
        CheckMapping("mappingWithFile");
        CheckMapping("stageWithText");

        void CheckTwoFiles<TModel>(string name) where TModel : IRegressionModel
        {
            var context = new MLContext(seed: 1);
            var transforms = context.Model.Load(Path.Combine(folder, "transforms.zip"), out var schema);
            Assert.Equal(["Size", "Kind", "Label"], schema.Select(column => column.Name));
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var stage = new FittedRegressionStage(Pipeline.Load<TModel>(file));
            CheckScores(name, context, transforms.Append(stage), "Score");
        }

        void CheckMapping(string name)
        {
            // The file names the assembly of the mapping, and ML.NET loads it. This program need not register it.
            var path = Path.Combine(folder, name + ".zip");
            var context = new MLContext(seed: 1);
            var loaded = context.Model.Load(path, out _);
            Assert.DoesNotContain(Stages(loaded), stage => stage is TextStage or FittedRegressionStage);
            CheckScores("ridge", context, loaded, "Prediction");

            // The program needs an assembly of the same name, and of the same version or a newer one.
            var assembly = typeof(SavedStageTests).Assembly.GetName();
            var version = $"Version={assembly.Version}";
            CheckNotFound(path, assembly.Name!, assembly.Name![..^1] + "X");
            CheckNotFound(path, version, WithDigits(version, '9'));
            using var older = ReplaceInModel(path, version, WithDigits(version, '0'));
            CheckScores("ridge", context, context.Model.Load(older, out _), "Prediction");
        }

        static void CheckNotFound(string path, string text, string replacement)
        {
            // Registering the assembly that holds the mapping does not help.
            using var changed = ReplaceInModel(path, text, replacement);
            var context = new MLContext(seed: 1);
            context.ComponentCatalog.RegisterAssembly(typeof(SavedStageTests).Assembly);
            var error = Assert.ThrowsAny<Exception>(() => context.Model.Load(changed, out _));
            var missing = Assert.IsType<FileNotFoundException>(error.GetBaseException());
            Assert.Contains(replacement, missing.FileName, StringComparison.Ordinal);
        }

        static string WithDigits(string text, char digit) =>
            string.Concat(text.Select(character => char.IsAsciiDigit(character) ? digit : character));

        void CheckScores(string name, MLContext context, ITransformer transformer, string column) =>
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")),
                Bits(Example.Column<float>(transformer.Transform(context.Data.LoadFromEnumerable(s_rows)), column)));
    });

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task ALoadInANewProcessGivesTheSameScores()
    {
        var folder = Directory.CreateTempSubdirectory("axiotypic-mlnet-");
        try
        {
            await Run(nameof(Write), folder.FullName);
            await Run(nameof(Read), folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void WriteAll(string folder)
    {
        var context = new MLContext(seed: 1);
        var rows = context.Data.LoadFromEnumerable(s_rows);
        var transforms = Transforms(context).Fit(rows);
        var features = transforms.Transform(rows);
        var copy = context.Transforms.CopyColumns("Prediction", "Score");
        SaveWithMLNet("transforms", transforms);

        var start = Pipeline.Start(MachineLearning.Transforms.Standardize());
        var ridge = SaveTwoFiles("ridge", start.Then(Regressors.Ridge(penalty: 2)));
        SaveTwoFiles("leastSquares", start.Then(Regressors.OrdinaryLeastSquares()));
        SaveTwoFiles("mean", start.Then(Regressors.Mean()));

        // ML.NET cannot save the stage itself, wherever it is in the chain.
        var stage = new FittedRegressionStage(ridge);
        var after = copy.Fit(stage.Transform(features));
        Refuse<NotSupportedException>(stage, features.Schema);
        Refuse<NotSupportedException>(transforms.Append(stage), rows.Schema);
        Refuse<NotSupportedException>(transforms.Append(stage).Append(after), rows.Schema);

        // A stage that writes nothing does not get past ML.NET either.
        Refuse<InvalidOperationException>(transforms.Append(new SilentStage(ridge)), rows.Schema);

        // A mapping without a contract name holds a delegate, and ML.NET refuses to save that.
        var local = context.Transforms.CustomMapping<FileInput, ScoreOutput>(new RegressionFile().GetMapping(), contractName: null);
        Refuse<InvalidOperationException>(transforms.Append(local.Fit(features)), rows.Schema);

        // With a contract name it saves the name. The regression stays in its own file.
        var named = context.Transforms.CustomMapping<FileInput, ScoreOutput>(new RegressionFile().GetMapping(), FromFile);
        SaveWithMLNet("mappingWithFile", transforms.Append(named.Fit(features)).Append(after));

        SaveWithMLNet("stageWithText", transforms.Append(new TextStage(context, ridge, features)).Append(after));

        void SaveWithMLNet(string name, ITransformer transformer) =>
            context.Model.Save(transformer, rows.Schema, Path.Combine(folder, name + ".zip"));

        FittedPipeline<TModel> SaveTwoFiles<TModel>(string name, RegressionPipeline<TModel> plan) where TModel : IRegressionModel
        {
            var pipeline = plan.Fit(features, cancellationToken: Token);
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                pipeline.Save(file);
            }

            var scores = Example.Column<float>(new ScoredDataView(features, pipeline), "Score");
            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(scores));
            return pipeline;
        }

        void Refuse<TException>(ITransformer transformer, DataViewSchema schema) where TException : Exception
        {
            using var stream = new MemoryStream();
            Assert.Throws<TException>(() => context.Model.Save(transformer, schema, stream));
        }
    }

    private static EstimatorChain<ColumnConcatenatingTransformer> Transforms(MLContext context) =>
        context.Transforms.Categorical.OneHotEncoding("KindSlots", nameof(House.Kind))
            .Append(context.Transforms.Concatenate("Features", nameof(House.Size), "KindSlots"));

    /// <summary>Copies a model file with another text of the same length in the place of one.</summary>
    private static MemoryStream ReplaceInModel(string path, string text, string replacement)
    {
        var copy = new MemoryStream();
        copy.Write(File.ReadAllBytes(path));
        var found = 0;
        using (var archive = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var entry in archive.Entries)
            {
                using var stream = entry.Open();
                var content = new byte[stream.Length];
                stream.ReadExactly(content);
                foreach (var encoding in (Encoding[])[Encoding.UTF8, Encoding.Unicode])
                {
                    var (old, updated) = (encoding.GetBytes(text), encoding.GetBytes(replacement));
                    for (var at = content.AsSpan().IndexOf(old); at >= 0; at = content.AsSpan().IndexOf(old))
                    {
                        updated.CopyTo(content.AsSpan(at));
                        found++;
                    }
                }

                stream.Position = 0;
                stream.Write(content);
            }
        }

        Assert.True(found > 0, $"'{path}' does not hold '{text}'.");
        copy.Position = 0;
        return copy;
    }

    private static IEnumerable<ITransformer> Stages(ITransformer transformer) =>
        transformer is IEnumerable<ITransformer> chain ? chain.SelectMany(Stages) : [transformer];

    private static byte[] Bits(float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    private static float Score(IRegressionModel model, VBuffer<float> features)
    {
        double[] row = [.. features.DenseValues().Select(value => (double)value)];
        return (float)model.Predict(Tensor.Create(row, [1, row.Length]))[0];
    }

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(s_folder = shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-mlnet-");
        try
        {
            test(s_folder = folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static async Task Run(string test, string folder)
    {
        var start = new ProcessStartInfo("dotnet",
            [typeof(SavedStageTests).Assembly.Location, "--filter-method", $"*.{nameof(SavedStageTests)}.{test}"])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment[FolderVariable] = folder;
        using var child = Process.Start(start)!;
        var errors = child.StandardError.ReadToEndAsync(Token);
        var output = await child.StandardOutput.ReadToEndAsync(Token).ConfigureAwait(false);
        await child.WaitForExitAsync(Token).ConfigureAwait(false);

        // The code is not 0 if the filter finds no test.
        Assert.True(child.ExitCode == 0, $"{test}:\n{output}\n{await errors.ConfigureAwait(false)}");
    }

    /// <summary>A mapping that reads the regression from its own file.</summary>
    [CustomMappingFactoryAttribute(FromFile)]
    private sealed class RegressionFile : CustomMappingFactory<FileInput, ScoreOutput>
    {
        public override Action<FileInput, ScoreOutput> GetMapping()
        {
            var model = new Lazy<IRegressionModel>(() =>
            {
                using var file = File.OpenRead(Path.Combine(s_folder, "ridge.pipeline"));
                return Pipeline.Load<IRegressionModel>(file);
            });
            return (input, output) => output.Score = Score(model.Value, input.Features);
        }
    }

    /// <summary>A mapping that reads the regression from a text column, which has the same text in every row.</summary>
    [CustomMappingFactoryAttribute(FromText)]
    private sealed class RegressionText : CustomMappingFactory<TextInput, ScoreOutput>
    {
        public override Action<TextInput, ScoreOutput> GetMapping()
        {
            IRegressionModel? model = null;
            return (input, output) => output.Score = Score(model ??= Parse(input.State), input.Features);
        }

        private static FittedPipeline<IRegressionModel> Parse(ReadOnlyMemory<char> text)
        {
            using var stream = new MemoryStream(Convert.FromBase64String(text.ToString()));
            return Pipeline.Load<IRegressionModel>(stream);
        }
    }

    /// <summary>A stage of our own type that passes the save to ML.NET stages with the same effect. An expression holds the
    /// saved regression as text. Loading the file gives the ML.NET stages, and not this type.</summary>
    private sealed class TextStage : ITransformer
    {
        private readonly ITransformer _stages;

        public TextStage(MLContext context, FittedPipeline<RidgeRegressionModel> pipeline, IDataView features)
        {
            using var stream = new MemoryStream();
            pipeline.Save(stream);

            // An expression needs an input, so this depends on a number column that it does not use.
            _stages = context.Transforms.Expression("State", $"(x) => \"{Convert.ToBase64String(stream.ToArray())}\"", nameof(House.Size))
                .Append(context.Transforms.CustomMapping<TextInput, ScoreOutput>(new RegressionText().GetMapping(), FromText))
                .Fit(features);
        }

        public bool IsRowToRowMapper => _stages.IsRowToRowMapper;

        public DataViewSchema GetOutputSchema(DataViewSchema inputSchema) => _stages.GetOutputSchema(inputSchema);

        public IRowToRowMapper GetRowToRowMapper(DataViewSchema inputSchema) => _stages.GetRowToRowMapper(inputSchema);

        public IDataView Transform(IDataView input) => _stages.Transform(input);

        void ICanSaveModel.Save(ModelSaveContext ctx) => _stages.Save(ctx);
    }

    /// <summary>A stage that writes nothing and does not say so.</summary>
    private sealed class SilentStage(IRegressionModel model) : ITransformer
    {
        private readonly FittedRegressionStage _stage = new(model);

        public bool IsRowToRowMapper => true;

        public DataViewSchema GetOutputSchema(DataViewSchema inputSchema) => _stage.GetOutputSchema(inputSchema);

        public IRowToRowMapper GetRowToRowMapper(DataViewSchema inputSchema) => _stage.GetRowToRowMapper(inputSchema);

        public IDataView Transform(IDataView input) => _stage.Transform(input);

        void ICanSaveModel.Save(ModelSaveContext ctx)
        {
        }
    }

    private sealed class House
    {
        public float Size { get; set; }

        public string Kind { get; set; } = "";

        public float Label { get; set; }
    }

    private sealed class Scored
    {
        public float Prediction { get; set; }
    }

    private sealed class FileInput
    {
        [VectorType]
        public VBuffer<float> Features { get; set; }
    }

    private sealed class TextInput
    {
        [VectorType]
        public VBuffer<float> Features { get; set; }

        public ReadOnlyMemory<char> State { get; set; }
    }

    private sealed class ScoreOutput
    {
        public float Score { get; set; }
    }
}
