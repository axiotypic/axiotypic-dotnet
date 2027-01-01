// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Writes and reads the <c>axiotypic.posterior</c> format, for every kind of parameter draws.</summary>
/// <remarks>
/// <c>docs/saved-files.md</c> describes the fields. The words for choices form closed lists. A file can only name one
/// of them, and never a .NET type.
/// </remarks>
internal static partial class PosteriorFormat
{
    private const string PriorKind = "prior";
    private const string PosteriorKind = "posterior";
    private const string UpdatedKind = "updated";
    private const string ResampledKind = "resampled";
    private const string ImportedKind = "imported";

    private const string Identity = "identity";
    private const string Log = "log";
    private const string Logit = "logit";
    private const string StickBreaking = "stickBreaking";
    private const string LowerLog = "lowerLog";
    private const string UpperLog = "upperLog";
    private const string ScaledLogit = "scaledLogit";

    private const string SquaredExponential = "squaredExponential";

    private const string Nuts = "nuts";

    private const string NetMC = "netmc";

    private const string Probability = "probability";
    private const string Density = "density";
    private const string Censored = "censored";

    private const string FixedOffset = "fixed";
    private const string LogExposure = "logExposure";

    // The position of a word is its code in the array, which is also the order of NutsTermination.
    private static readonly string[] s_terminations = ["turning", "divergence", "maximumDepth"];

    private static readonly SavedFormat s_format = new("axiotypic.posterior", 5,
        SavedElementType.Float64, SavedElementType.Int32, SavedElementType.UInt8);

    public static void Save(Stream destination, ParameterDraws draws, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var labels = new Labels(draws);
        Check(draws, labels, limits);
        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            new Writer(json, arrays, draws, labels).Write();
        }

        SavedFile.Write(destination, s_format, draws.TrainingData, writer => writer.WriteRawValue(content.WrittenSpan),
            arrays, limits);
    }

    // Find what cannot be saved before copying any draws.
    private static void Check(ParameterDraws draws, Labels labels, SavedFileLimits limits)
    {
        foreach (var schema in labels.Schemas)
        {
            SchemaFormat.Check(schema, limits);
        }

        if (labels.Schemas.Sum(schema => (long)(schema.Population?.ColumnCount ?? 0)) > limits.MaxColumns)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "The designs have too many columns in total.");
        }

        foreach (var dimension in labels.Dimensions)
        {
            SavedJson.CheckText(dimension.Name, "The name of a dimension");
            foreach (var name in dimension.ElementNames ?? [])
            {
                SavedJson.CheckText(name, "The name of an element");
            }
        }

        foreach (var block in draws.Parameters)
        {
            SavedJson.CheckText(block.Name, "The name of a parameter");
        }

        var bytes = 0L;
        foreach (var variable in draws.Variables)
        {
            SavedJson.CheckText(variable.Name, "The name of a variable");
            CheckSize(variable.Length);
        }

        foreach (var response in draws.Responses)
        {
            SavedJson.CheckText(response.Name, "The name of a response");
            SavedJson.CheckText(response.Distribution ?? "", "The name of a distribution");
        }

        foreach (var item in LogLikelihoods(draws))
        {
            SavedJson.CheckText(item.Name, "The name of a log likelihood");
            SavedJson.CheckText(item.Distribution, "The name of a distribution");
            CheckSize(item.Units.Count);
        }

        void CheckSize(int length)
        {
            var count = (long)draws.Chains * draws.Draws * length;
            bytes += count * sizeof(double);
            if (count > Array.MaxLength || bytes > limits.MaxFileBytes)
            {
                throw SavedFileError.Save(SavedFileError.LimitExceeded, "The draws are too large for one file.");
            }
        }
    }

    private static IReadOnlyList<PointwiseLogLikelihood> LogLikelihoods(ParameterDraws draws) =>
        (draws as Posterior)?.LogLikelihoods ?? [];

    /// <summary>Lists each schema, each set of groups and each dimension once, in the order of first use.</summary>
    /// <remarks>
    /// The library compares schemas and groups by identity, so parts that share one before a save must share it after
    /// a load.
    /// </remarks>
    private sealed class Labels
    {
        private readonly Dictionary<object, int> _positions = new(ReferenceEqualityComparer.Instance);

        public Labels(ParameterDraws draws)
        {
            foreach (var block in draws.Parameters)
            {
                Add(block.Schema, block.Dimension);
                Add(block.ProportionGroups);
            }

            foreach (var variable in draws.Variables)
            {
                Add(variable.Schema ?? variable.EffectSchema, variable.Dimension);
            }
        }

        public List<ModelSchema> Schemas { get; } = [];

        public List<Dimension> Dimensions { get; } = [];

        public int PositionOf(DesignSchema schema) => _positions[schema];

        public int PositionOf(Dimension dimension) => _positions[dimension];

        public int PositionOf(GroupIndex groups) => _positions[groups.LevelsIdentity];

        private void Add(GroupIndex? groups)
        {
            if (groups is not null && _positions.TryAdd(groups.LevelsIdentity, Schemas.Count))
            {
                Schemas.Add(new ModelSchema(null, [groups]));
            }
        }

        private void Add(DesignSchema? schema, Dimension? dimension)
        {
            if (schema is not null && _positions.TryAdd(schema, Schemas.Count))
            {
                Schemas.Add(new ModelSchema(schema));
            }

            if (dimension is null || !_positions.TryAdd(dimension, Dimensions.Count))
            {
                return;
            }

            Dimensions.Add(dimension);
            Add(dimension.Groups);
            Add(dimension.RowGroups);
            Add(dimension.ColumnGroups);
        }
    }

    private sealed class Writer(Utf8JsonWriter json, List<SavedArray> arrays, ParameterDraws draws, Labels labels)
    {
        private int[] Rows => [draws.Chains, draws.Draws];

        public void Write()
        {
            json.WriteStartObject();
            s_format.Write(json);
            json.WriteString("kind", draws switch
            {
                PriorDraws => PriorKind,
                Posterior => PosteriorKind,
                UpdatedPosterior => UpdatedKind,
                ResampledPosterior => ResampledKind,
                ImportedPosterior => ImportedKind,
            });
            json.WriteNumber("chains", draws.Chains);
            json.WriteNumber("draws", draws.Draws);
            json.WriteNumber("seed", draws.Seed);
            json.WriteString("randomStreams", InferenceStreams.Scheme);
            json.WriteNumber("moveCount", draws.MoveCount);
            WriteLabels();
            WriteVariables();
            WriteResponses();
            WriteLogLikelihoods();
            if (draws.Sampler is { } sampler)
            {
                WriteSampler(sampler);
            }

            if (draws.Import is { } import)
            {
                WriteImport(import);
            }

            switch (draws)
            {
                case ImportedPosterior { Importance: { } importance }:
                    WriteWeightCheck(importance.Check);
                    WriteWeights(importance);
                    break;
                case UpdatedPosterior updated:
                    WriteUpdate(updated.UpdateDiagnostics);
                    WriteWeights(updated.Importance!);
                    break;
                case ResampledPosterior resampled:
                    WriteUpdate(resampled.UpdateDiagnostics);
                    WriteResampling(resampled);
                    break;
            }

            if (draws.Lineage is { } lineage)
            {
                WriteArray<int>("sources", "sources", lineage.Groups, [draws.Chains, lineage.Groups.Length / draws.Chains]);
                if (draws.Order == RowOrder.SelectedWithinChains)
                {
                    json.WriteBoolean("separateChains", true);
                }
            }

            if (draws.RowIds is { } rows)
            {
                WriteArray<int>("rowIds", "rowIds", rows, Rows);
            }

            json.WriteEndObject();
        }

        private void WriteLabels()
        {
            if (labels.Schemas.Count != 0)
            {
                json.WriteStartArray("schemas");
                foreach (var schema in labels.Schemas)
                {
                    SchemaFormat.Write(json, schema);
                }

                json.WriteEndArray();
            }

            if (labels.Dimensions.Count != 0)
            {
                json.WriteStartArray("dimensions");
                foreach (var dimension in labels.Dimensions)
                {
                    json.WriteStartObject();
                    json.WriteString("name", dimension.Name);
                    json.WriteNumber("length", dimension.Length);
                    if (dimension.ElementNames is { } names)
                    {
                        json.WriteStartArray("elementNames");
                        foreach (var name in names)
                        {
                            json.WriteStringValue(name);
                        }

                        json.WriteEndArray();
                    }

                    if (dimension.Groups is { } groups)
                    {
                        json.WriteNumber("schema", labels.PositionOf(groups));
                    }

                    if (dimension.RowGroups is { } rows)
                    {
                        json.WriteNumber("rowSchema", labels.PositionOf(rows));
                    }

                    if (dimension.ColumnGroups is { } columns)
                    {
                        json.WriteNumber("columnSchema", labels.PositionOf(columns));
                    }

                    if (dimension.HasTrainingRows)
                    {
                        json.WriteBoolean("trainingRows", true);
                    }

                    if (dimension.Basis is { } basis)
                    {
                        json.WriteStartObject("curve");
                        WriteInterval(basis);
                        json.WriteString("kernel", SquaredExponential);
                        json.WriteBoolean("holdsCoefficients", dimension.HoldsCoefficients);
                        json.WriteEndObject();
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }
        }

        private void WriteInterval(HilbertSpaceBasis basis)
        {
            SavedJson.WriteFiniteNumber(json, "center", basis.Center);
            SavedJson.WriteFiniteNumber(json, "halfWidth", basis.HalfWidth);
        }

        private void WriteVariables()
        {
            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var block in draws.Parameters)
            {
                positions.Add(block.Name, positions.Count);
            }

            // Only imported draws can have no known parameters.
            if (positions.Count != 0)
            {
                WriteParameters();
            }

            json.WriteStartArray("variables");
            for (var i = 0; i < draws.Variables.Count; i++)
            {
                var variable = draws.Variables[i];
                int[] shape = [draws.Chains, draws.Draws, variable.Length];
                var suffix = FormattableString.Invariant($".{i}");
                json.WriteStartObject();
                if (variable.IsImported)
                {
                    WriteShape(variable.Name, variable.Length, null);
                    json.WriteBoolean("imported", true);
                    if (variable.CurveBasis is { } basis)
                    {
                        json.WriteStartObject("curveBasis");
                        WriteInterval(basis);
                        json.WriteEndObject();
                    }
                }
                else if (variable.IsDeterministic)
                {
                    WriteShape(variable.Name, variable.Length, variable.Dimension);
                    if (variable.EffectColumn is { } column)
                    {
                        json.WriteNumber("schema", labels.PositionOf(variable.EffectSchema!));
                        json.WriteNumber("column", column.Index);
                    }
                    else if (variable.Schema is { } design)
                    {
                        json.WriteNumber("schema", labels.PositionOf(design));
                    }
                }
                else
                {
                    json.WriteNumber("parameter", positions[variable.Name]);
                }

                WriteArray<double>("values", "values" + suffix, variable.PackValues(), shape);
                if (positions.TryGetValue(variable.Name, out var position) &&
                    draws.Parameters[position].Transform != ParameterTransform.Identity)
                {
                    WriteArray<double>("coordinates", "coordinates" + suffix, variable.PackCoordinates(),
                        [draws.Chains, draws.Draws, variable.CoordinateCount]);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        private void WriteParameters()
        {
            json.WriteStartArray("parameters");
            foreach (var block in draws.Parameters)
            {
                json.WriteStartObject();
                WriteShape(block.Name, block.Length, block.Dimension);
                if (block.Schema is { } schema)
                {
                    json.WriteNumber("schema", labels.PositionOf(schema));
                }

                if (block.ProportionGroups is { } groups)
                {
                    json.WriteNumber("proportionGroups", labels.PositionOf(groups));
                }

                json.WritePropertyName("transform");
                if (block.ColumnSupports is { } columns)
                {
                    json.WriteStartArray();
                    foreach (var column in columns)
                    {
                        if (column.Bounds is { } interval)
                        {
                            json.WriteStartObject();
                            json.WritePropertyName("transform");
                            WriteTransform(column.Transform);
                            WriteBounds(interval);
                            json.WriteEndObject();
                        }
                        else
                        {
                            WriteTransform(column.Transform);
                        }
                    }

                    json.WriteEndArray();
                }
                else
                {
                    WriteTransform(block.Transform);
                    if (block.Bounds is { } bounds)
                    {
                        WriteBounds(bounds);
                    }
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        private void WriteTransform(ParameterTransform transform) => json.WriteStringValue(transform switch
        {
            ParameterTransform.Identity => Identity,
            ParameterTransform.Log => Log,
            ParameterTransform.Logit => Logit,
            ParameterTransform.ScaledLogit => ScaledLogit,
            ParameterTransform.StickBreaking => StickBreaking,
            ParameterTransform.LowerLog => LowerLog,
            ParameterTransform.UpperLog => UpperLog,
            _ => throw SavedFileError.Save(SavedFileError.UnknownType, "A parameter transform cannot be saved."),
        });

        private void WriteBounds(Interval bounds)
        {
            if (double.IsFinite(bounds.Lower))
            {
                json.WriteNumber("lower", bounds.Lower);
            }

            if (double.IsFinite(bounds.Upper))
            {
                json.WriteNumber("upper", bounds.Upper);
            }
        }

        private void WriteResponses()
        {
            if (draws.Responses.Length == 0)
            {
                return;
            }

            json.WriteStartArray("responses");
            foreach (var response in draws.Responses)
            {
                json.WriteStartObject();
                json.WriteString("name", response.Name);
                if (response.Distribution is { } distribution)
                {
                    json.WriteString("distribution", distribution);
                }

                if (response.Link is { } link)
                {
                    json.WriteString("link", link switch
                    {
                        Link.Identity => Identity,
                        Link.Logit => Logit,
                        Link.Log => Log,
                        _ => throw SavedFileError.Save(SavedFileError.UnknownType, "A link cannot be saved."),
                    });
                }

                if (response.Offset != OffsetKind.None)
                {
                    json.WriteString("offset", response.Offset == OffsetKind.LogExposure ? LogExposure : FixedOffset);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        private void WriteLogLikelihoods()
        {
            var items = LogLikelihoods(draws);
            if (items.Count == 0)
            {
                return;
            }

            json.WriteStartArray("logLikelihoods");
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var suffix = FormattableString.Invariant($".{i}");
                json.WriteStartObject();
                json.WriteString("name", item.Name);
                json.WriteString("distribution", item.Distribution);
                json.WriteString("kind", item.Kind switch
                {
                    LikelihoodKind.Probability => Probability,
                    LikelihoodKind.Density => Density,
                    LikelihoodKind.Censored => Censored,
                    _ => throw SavedFileError.Save(SavedFileError.UnknownType, "A kind of likelihood cannot be saved."),
                });
                json.WriteNumber("length", item.Units.Count);
                if (item.IsGrouped)
                {
                    WriteArray<int>("groups", "logLikelihoods.groups" + suffix, [.. item.Units], [item.Units.Count]);
                }

                WriteArray<double>("values", "logLikelihoods.values" + suffix, item.Values,
                    [draws.Chains, draws.Draws, item.Units.Count]);
                if (item.FindUnitsWithoutTrials() is { } withoutTrials)
                {
                    WriteArray<byte>("withoutTrials", "logLikelihoods.withoutTrials" + suffix,
                        Array.ConvertAll(withoutTrials, x => x ? (byte)1 : (byte)0), [item.Units.Count]);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        private void WriteShape(string name, int length, Dimension? dimension)
        {
            json.WriteString("name", name);
            json.WriteNumber("length", length);
            if (dimension is not null)
            {
                json.WriteNumber("dimension", labels.PositionOf(dimension));
            }
        }

        private void WriteSampler(SamplerDiagnostics sampler)
        {
            var options = sampler.Options;
            var count = options.Chains * options.Draws;
            var logDensity = new double[count];
            var energy = new double[count];
            var termination = new byte[count];
            var depth = new int[count];
            var steps = new int[count];
            var acceptance = new double[count];
            var increase = new double[count];
            for (var i = 0; i < count; i++)
            {
                var (chain, draw) = Math.DivRem(i, options.Draws);
                var record = sampler.Statistics(chain)[draw];
                logDensity[i] = record.LogDensity;
                energy[i] = record.Energy;
                termination[i] = (byte)record.Termination;
                depth[i] = record.Depth;
                steps[i] = record.LeapfrogSteps;
                acceptance[i] = record.MeanAcceptance;
                increase[i] = record.MaximumEnergyIncrease;
            }

            json.WriteStartObject("sampler");
            json.WriteString("method", Nuts);
            json.WriteNumber("warmup", options.Warmup);
            json.WriteBoolean("adaptMass", options.AdaptMass);
            SavedJson.WriteFiniteNumber(json, "targetAcceptance", options.TargetAcceptance);
            if (options.InitialStepSize is { } size)
            {
                SavedJson.WriteFiniteNumber(json, "initialStepSize", size);
            }

            json.WriteNumber("maxDepth", options.MaxDepth);
            SavedJson.WriteFiniteNumber(json, "maxEnergyIncrease", options.MaxEnergyIncrease);
            int[] shape = [options.Chains, options.Draws];
            WriteArray<double>("logDensity", "sampler.logDensity", logDensity, shape);
            WriteArray<double>("energy", "sampler.energy", energy, shape);
            WriteArray<double>("meanAcceptance", "sampler.meanAcceptance", acceptance, shape);
            WriteArray<double>("maximumEnergyIncrease", "sampler.maximumEnergyIncrease", increase, shape);
            WriteArray<int>("depth", "sampler.depth", depth, shape);
            WriteArray<int>("leapfrogSteps", "sampler.leapfrogSteps", steps, shape);
            WriteArray<byte>("termination", "sampler.termination", termination, shape);
            json.WriteStartArray("terminations");
            foreach (var word in s_terminations)
            {
                json.WriteStringValue(word);
            }

            json.WriteEndArray();
            if (sampler.Warmup(0) is not null)
            {
                WriteTuning([.. Enumerable.Range(0, options.Chains).Select(chain => sampler.Warmup(chain)!)]);
            }

            json.WriteEndObject();
        }

        private void WriteTuning(WarmupRecord[] chains)
        {
            json.WriteStartObject("tuning");
            json.WriteNumber("parameters", draws.KnownParameterCount);
            json.WriteStartArray("chains");
            foreach (var chain in chains)
            {
                json.WriteStartObject();
                SavedJson.WriteFiniteNumber(json, "initialStepSize", chain.InitialStepSize);
                SavedJson.WriteFiniteNumber(json, "stepSize", chain.StepSize);
                json.WriteNumber("massUpdates", chain.MassUpdates);
                SavedJson.WriteFiniteNumber(json, "meanAcceptance", chain.MeanAcceptance);
                json.WriteNumber("divergences", chain.Divergences);
                json.WriteNumber("maximumDepthHits", chain.MaximumDepthHits);
                json.WriteNumber("leapfrogSteps", chain.LeapfrogSteps);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            WriteArray<double>("inverseMass", "sampler.inverseMass", [.. chains.SelectMany(chain => chain.InverseMass)],
                [chains.Length, chains[0].InverseMass.Length]);
            json.WriteEndObject();
        }

        private void WriteImport(ImportedRun import)
        {
            var records = new List<ImportedDrawDiagnostics>();
            for (var chain = 0; chain < import.Chains; chain++)
            {
                records.AddRange(import.Statistics(chain));
            }

            json.WriteStartObject("import");
            json.WriteString("format", NetMC);
            json.WriteNumber("version", NetMCFormat.Version);
            json.WriteNumber("updates", import.UpdateCount);
            json.WriteNumber("moves", import.MoveCount);
            json.WriteNumber("originalDraws", import.Draws);
            int[] shape = [import.Chains, import.Draws];
            WriteArray<double>("logDensity", "import.logDensity", [.. records.Select(record => record.LogDensity)], shape);
            WriteArray<double>("meanAcceptance", "import.meanAcceptance", [.. records.Select(record => record.MeanAcceptance)], shape);
            WriteArray<double>("stepSize", "import.stepSize", [.. records.Select(record => record.StepSize)], shape);
            WriteArray<int>("depth", "import.depth", [.. records.Select(record => record.Depth)], shape);
            WriteArray<int>("leapfrogSteps", "import.leapfrogSteps", [.. records.Select(record => record.LeapfrogSteps)], shape);
            WriteArray<byte>("diverged", "import.diverged",
                [.. records.Select(record => record.Diverged ? (byte)1 : (byte)0)], shape);
            json.WriteEndObject();
        }

        private void WriteUpdate(UpdateDiagnostics update)
        {
            json.WriteStartObject("update");
            json.WriteNumber("number", update.Update);
            json.WriteNumber("originalDraws", update.OriginalDraws);
            json.WriteNumber("inputDraws", update.InputDraws);
            json.WriteNumber("outputDraws", update.OutputDraws);
            json.WriteNumber("seed", update.Seed);
            json.WriteBoolean("earlierWeightFailure", update.EarlierWeightFailure);
            json.WriteEndObject();
            WriteWeightCheck(update.WeightCheck);
        }

        private void WriteWeights(ImportanceWeights weights)
        {
            json.WriteStartObject("weights");
            WriteArray<double>("rawLogWeights", "weights.rawLogWeights", weights.Raw, Rows);
            WriteArray<double>("normalized", "weights.normalized", weights.Normalized, Rows);
            json.WriteEndObject();
        }

        private void WriteWeightCheck(WeightCheck check)
        {
            json.WriteStartObject("weightCheck");
            SavedJson.WriteFiniteNumber(json, "effectiveSampleSize", check.EffectiveSampleSize);
            SavedJson.WriteFiniteNumber(json, "maximumWeight", check.MaximumWeight);
            SavedJson.WriteNumber(json, "paretoK", check.ParetoK);
            SavedJson.WriteNumber(json, "threshold", check.Threshold);
            json.WriteBoolean("smoothed", check.Smoothed);
            json.WriteBoolean("tiedMaximum", check.HasTiedMaximum);
            json.WriteEndObject();
        }

        private void WriteResampling(ResampledPosterior resampled)
        {
            json.WriteStartObject("resampling");
            json.WriteNumber("seed", resampled.ResamplingDiagnostics.Seed);
            json.WriteNumber("distinctAncestors", resampled.ResamplingDiagnostics.DistinctAncestors);
            WriteArray<int>("ancestors", "resampling.ancestors", resampled.Ancestors.ToArray(), Rows);
            json.WriteEndObject();
            if (resampled.MoveDiagnostics is not { } moves)
            {
                return;
            }

            json.WriteStartObject("moves");
            json.WriteNumber("movesPerParticle", moves.MovesPerParticle);
            SavedJson.WriteFiniteNumber(json, "stepSize", moves.StepSize);
            json.WriteNumber("maxDepth", moves.MaxDepth);
            json.WriteNumber("transitions", moves.Transitions);
            json.WriteNumber("divergences", moves.Divergences);
            json.WriteNumber("maximumDepthHits", moves.MaximumDepthHits);
            SavedJson.WriteFiniteNumber(json, "meanAcceptance", moves.MeanAcceptance);
            SavedJson.WriteFiniteNumber(json, "parentAcceptanceRate", moves.ParentAcceptanceRate);
            json.WriteNumber("distinctParents", moves.DistinctParents);
            json.WriteNumber("rejectedStarts", moves.RejectedStarts);
            SavedJson.WriteFiniteNumber(json, "rejectedMass", moves.RejectedMass);
            if (moves.Tuning is { } tuning)
            {
                WriteTuning(tuning);
            }

            json.WriteEndObject();
        }

        private void WriteTuning(MoveTuning tuning)
        {
            json.WriteStartObject("tuning");
            json.WriteBoolean("succeeded", tuning.Succeeded);
            json.WriteNumber("transitions", tuning.Transitions);
            json.WriteNumber("divergences", tuning.Divergences);
            SavedJson.WriteFiniteNumber(json, "meanAcceptance", tuning.MeanAcceptance);
            json.WriteNumber("distinctStarts", tuning.DistinctStarts);
            json.WriteNumber("newParameters", tuning.Scales.DistinctBy(scale => scale.Parameter).Count());

            // One array for all of them, because a file has a limit on the number of arrays.
            WriteArray<double>("scales", "moves.scales", [.. tuning.Scales.Select(scale => scale.Value)], [tuning.Scales.Count]);
            json.WriteEndObject();
        }

        private void WriteArray<T>(string field, string name, T[] values, int[] shape) where T : unmanaged
        {
            SavedJson.WriteReference(json, field, name);
            arrays.Add(SavedArray.Create<T>(name, values, shape));
        }
    }
}
