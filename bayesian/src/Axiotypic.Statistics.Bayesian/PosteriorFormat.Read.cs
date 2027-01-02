// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

internal static partial class PosteriorFormat
{
    // Rounding can move the sum of the normalized weights by much less than this.
    private const double WeightTolerance = 1e-6;

    public static ParameterDraws Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var draws = new Reader(file, s_format.Check(file.Content), limits).Read();
        return file.TrainingData == draws.TrainingData
            ? draws
            : throw SavedFileError.Load(SavedFileError.InvalidValue,
                "The file does not say correctly what it keeps from the training rows.");
    }

    /// <summary>Reads the interval of the basis functions that belong to the elements of a variable.</summary>
    internal static HilbertSpaceBasis ReadBasis(SavedField center, SavedField halfWidth, int count)
    {
        var middle = center.FiniteNumber();
        try
        {
            return new HilbertSpaceBasis(middle, halfWidth.FiniteNumber(), count);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw halfWidth.Invalid("a positive half-width that the basis functions can use");
        }
    }

    private sealed class Reader(SavedFile file, int version, SavedFileLimits limits)
    {
        private readonly SavedField _content = file.Content;
        private readonly HashSet<object> _used = new(ReferenceEqualityComparer.Instance);
        private int _chains;
        private int _draws;

        // One limit covers the columns of all the designs in the file.
        private int _columnsLeft = limits.MaxColumns;

        // Rows with a raw log weight of negative infinity, or null if there are none.
        private bool[]? _excluded;

        private ParticleLineage? _lineage;

        // How many parameters warm-up tuned, or null if the file does not say.
        private int? _tunedParameters;

        private int[] Rows => [_chains, _draws];

        public ParameterDraws Read()
        {
            string[] added = version >= 3 ? ["responses"] : [];
            _content.CheckObject(["format", "version", "kind", "chains", "draws", "seed", "randomStreams", "moveCount",
                "schemas", "dimensions", "parameters", "variables", "sampler", "update", "weightCheck", "weights",
                "resampling", "moves", "sources", "separateChains", "rowIds", "logLikelihoods", "import", .. added]);
            var kindField = _content.Required("kind");
            var kind = kindField.Text();
            if (kind is not (PriorKind or PosteriorKind or UpdatedKind or ResampledKind or ImportedKind))
            {
                throw Unknown(kindField, "kind of draws");
            }

            var streams = _content.Required("randomStreams");
            if (streams.Text() != InferenceStreams.Scheme)
            {
                throw Unknown(streams, "random stream scheme");
            }

            _chains = Whole(_content.Required("chains"), 1);
            _draws = Whole(_content.Required("draws"), 1);
            CheckParts(kind);
            var import = _content.Optional("import") is { } history ? ReadImport(history, kind) : null;
            CheckHistory(kind, import);
            var update = _content.Optional("update") is { } field ? ReadUpdate(field, kind, import) : null;
            var original = update?.OriginalDraws ?? import?.SourceDraws(_draws) ?? _draws;
            var seed = _content.Required("seed").Integer<ulong>();
            var settings = _content.Optional("sampler");
            var responses = ReadResponses(sampled: settings is not null);

            // Read the weights first, because they say which draws can hold a value that is not finite.
            var importance = _content.Optional("weights") is { } weights
                ? ReadWeights(weights, update?.WeightCheck ?? ReadImportCheck(_chains * original), original,
                    independent: settings is null && import is null)
                : null;
            var schemas = ReadItems(_content.Optional("schemas"), ReadSchema);
            var dimensions = ReadItems(_content.Optional("dimensions"), item => ReadDimension(item, schemas));
            var parameters = import is null || _content.Optional("parameters") is not null
                ? ReadParameters(schemas, dimensions) : [];
            var sampler = settings is { } run ? ReadSampler(run, seed, original, parameters, updated: update is not null) : null;
            var variables = ReadVariables(parameters, schemas, dimensions);
            CheckUsed("schemas", schemas);
            CheckUsed("dimensions", dimensions);
            var moves = _content.Optional("moves") is { } sweeps ? ReadMoves(sweeps, parameters) : null;
            var saved = new SavedDraws(seed, variables, parameters, ReadMoveCount(update, moves, import), sampler,
                importance, _lineage, ReadRowIds(original), import, ReadSeparateChains(import), responses, _tunedParameters);
            return kind switch
            {
                PriorKind => new PriorDraws(saved),
                PosteriorKind => ReadLogLikelihoods(new Posterior(saved)),
                UpdatedKind => new UpdatedPosterior(saved, update!),
                ImportedKind => new ImportedPosterior(saved),
                _ => ReadResampled(saved, update!, moves),
            };
        }

        // Each kind has a fixed set of parts. A part that the kind never uses would otherwise be lost without a word.
        private void CheckParts(string kind)
        {
            var updated = kind is UpdatedKind or ResampledKind;
            var particles = _content.Optional("sources") is not null;
            var imported = _content.Optional("import") is not null;
            var weighted = _content.Optional("weights") is not null;
            Part("import", kind == ImportedKind, kind == ImportedKind || updated);
            Part("sampler", required: kind == PosteriorKind, allowed: kind != PriorKind && !imported);
            Part("parameters", !imported, kind != ImportedKind);
            Part("update", updated, updated);
            Part("weightCheck", updated || weighted, updated || weighted);
            Part("weights", kind == UpdatedKind, kind is UpdatedKind or ImportedKind);
            Part("resampling", kind == ResampledKind, kind == ResampledKind);
            Part("logLikelihoods", false, kind == PosteriorKind);
            Part("moves", false, kind == ResampledKind);
            Part("sources", kind == ResampledKind, updated);

            // Selection keeps the identity of each row, and a move makes new rows.
            var selected = kind == ResampledKind && _content.Optional("moves") is null;
            Part("rowIds", selected, selected || (kind == UpdatedKind && particles));

            // A selection alone never keeps the chains apart.
            Part("separateChains", false, updated && !selected);
            if (kind == PriorKind && _chains != 1)
            {
                throw _content.Required("chains").Invalid("one chain of prior draws");
            }

            void Part(string name, bool required, bool allowed)
            {
                if (required)
                {
                    _ = _content.Required(name);
                }
                else if (!allowed && _content.Optional(name) is { } field)
                {
                    throw field.Invalid($"no such part for the kind '{kind}'");
                }
            }
        }

        // The library reads the absence of these parts as a fact about the draws: that they never went through a
        // selection, or that they are independent. A file whose other fields say otherwise would give wrong weights.
        private void CheckHistory(string kind, ImportedRun? import)
        {
            if (kind is not (UpdatedKind or ResampledKind))
            {
                return;
            }

            // A move follows a selection, and only a selection carries an earlier failure forward. A selection before an
            // import left no record of the sources.
            if (_content.Required("moveCount").Integer<int>() > (import?.MoveCount ?? 0) ||
                _content.Required("update").Required("earlierWeightFailure").Boolean() ||
                _content.Optional("separateChains") is not null)
            {
                _ = _content.Required("sources");
            }

            // Draws from the prior have one chain, and no later step adds chains.
            if (_chains > 1 && import is null)
            {
                _ = _content.Required("sampler");
            }
        }

        private ImportedRun ReadImport(SavedField field, string kind)
        {
            // A later version can have other fields, so check the version before them.
            var format = field.Required("format");
            if (format.Text() != NetMC)
            {
                throw Unknown(format, "format of the import");
            }

            var version = field.Required("version");
            if (version.Integer<int>() != NetMCFormat.Version)
            {
                throw SavedFileError.Load(SavedFileError.UnknownVersion, $"The version at {version.Path} is unknown.");
            }

            field.CheckObject("format", "version", "updates", "moves", "originalDraws", "logDensity", "meanAcceptance",
                "stepSize", "depth", "leapfrogSteps", "diverged");

            // An update can repeat each original draw, and nothing before an update can weight or repeat one.
            var updates = (uint)Whole(field.Required("updates"), 0);
            var draws = Whole(field.Required("originalDraws"), 1);
            if (kind == ImportedKind && (_draws % draws != 0 || (updates == 0 && _draws != draws)))
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The numbers of draws at {field.Path} do not agree.");
            }

            if (kind == ImportedKind && updates == 0 && _content.Optional("weights") is { } weights)
            {
                throw weights.Invalid("no such part without an update");
            }

            var movesField = field.Required("moves");
            var moves = Whole(movesField, 0);
            if (moves > 0 && (updates == 0 || (kind == ImportedKind && _content.Optional("weights") is not null)))
            {
                throw movesField.Invalid("0 for draws with weights or without an update");
            }

            int[] shape = [_chains, draws];
            var logDensity = Values<double>(field.Required("logDensity"), shape, double.IsFinite, "finite numbers");
            var acceptance = Values<double>(field.Required("meanAcceptance"), shape, value => value is >= 0 and <= 1,
                "numbers from 0 to 1");
            var stepSize = Values<double>(field.Required("stepSize"), shape, value => value > 0 && double.IsFinite(value),
                "positive numbers");
            var depth = Values<int>(field.Required("depth"), shape, value => value is >= 0 and <= NetMCFormat.DeepestTree,
                "depths of a tree");
            var steps = Values<int>(field.Required("leapfrogSteps"), shape, value => value >= 1, "positive numbers");
            var diverged = Values<byte>(field.Required("diverged"), shape, value => value <= 1, "0 or 1");
            var chains = new ImportedDrawDiagnostics[_chains][];
            for (var chain = 0; chain < chains.Length; chain++)
            {
                chains[chain] = new ImportedDrawDiagnostics[draws];
                for (var draw = 0; draw < draws; draw++)
                {
                    var i = (chain * draws) + draw;
                    chains[chain][draw] = new(logDensity[i], acceptance[i], stepSize[i], depth[i], steps[i], diverged[i] == 1);
                }
            }

            return new ImportedRun(updates, moves, chains);
        }

        private UpdateDiagnostics ReadUpdate(SavedField field, string kind, ImportedRun? import)
        {
            field.CheckObject("number", "originalDraws", "inputDraws", "outputDraws", "seed", "earlierWeightFailure");
            var number = field.Required("number").Integer<uint>();
            var before = import?.UpdateCount ?? 0;
            if (number <= before)
            {
                throw field.Required("number").Invalid("a number above the updates before it");
            }

            // Each step repeats every input row the same number of times, and selection restores the original count.
            var original = Whole(field.Required("originalDraws"), 1);
            var input = Whole(field.Required("inputDraws"), 1);
            var output = Whole(field.Required("outputDraws"), 1);
            if (input % original != 0 || output % input != 0 ||
                (import is not null && (import.MoveCount > 0 ? original % import.Draws : original - import.Draws) != 0) ||
                _draws != (kind == UpdatedKind ? output : original))
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The numbers of draws at {field.Path} do not agree.");
            }

            // The first update starts from the original draws, so nothing before it can add rows, select them or fail a check.
            // An import can bring rows that an earlier update added. If they moved, each of them counts as an original draw.
            var first = number == before + 1;
            var failure = field.Required("earlierWeightFailure");
            var earlier = failure.Boolean();
            if (first)
            {
                if (input != original && import is not { UpdateCount: > 0, MoveCount: 0 })
                {
                    throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                        $"The first update must start from the original draws, at {field.Path}.");
                }

                if (earlier)
                {
                    throw failure.Invalid("false for the first update");
                }

                if (kind == UpdatedKind && _content.Optional("sources") is { } sources)
                {
                    throw sources.Invalid("no such part for the first update");
                }
            }

            // The check counts the sources before a later selection. After one, some of them can be gone.
            _lineage = ReadSources(original);
            var rows = (int)Math.Min((long)_chains * original, int.MaxValue);
            var remaining = _lineage?.Counts.Length ?? rows;
            var most = kind == UpdatedKind ? remaining : rows;
            return new UpdateDiagnostics(number, original, input, output, field.Required("seed").Integer<ulong>(),
                ReadWeightCheck(_content.Required("weightCheck"), first ? rows : remaining, most))
            {
                EarlierWeightFailure = earlier,
            };
        }

        // The check of imported weights counts every original draw, because no selection came before it.
        private WeightCheck ReadImportCheck(int rows) => ReadWeightCheck(_content.Required("weightCheck"), rows, rows);

        private static WeightCheck ReadWeightCheck(SavedField field, int fewest, int most)
        {
            field.CheckObject("effectiveSampleSize", "maximumWeight", "paretoK", "threshold", "smoothed", "tiedMaximum");
            var size = field.Required("effectiveSampleSize");
            var maximum = field.Required("maximumWeight");
            var threshold = field.Required("threshold");
            var shape = field.Required("paretoK");
            var tied = field.Required("tiedMaximum").Boolean();
            var smoothed = field.Required("smoothed");
            var check = new WeightCheck(
                size.FiniteNumber() is >= 1 - WeightTolerance and var effective && effective <= most
                    ? effective : throw size.Invalid("a number from 1 to the number of sources"),
                maximum.FiniteNumber() is > 0 and <= 1 and var largest
                    ? largest : throw maximum.Invalid("a positive number up to 1"),
                shape.Number(),
                threshold.Number() is var limit && limit >= Threshold(fewest, -1) && limit <= Threshold(most, 1)
                    ? limit : throw threshold.Invalid("the threshold for the number of sources"),
                smoothed.Boolean())
            {
                HasTiedMaximum = tied,
            };

            // A tied maximum passes the check, so the flag must agree with the shape. A tail that was fitted has a finite shape.
            if (tied != double.IsNaN(check.ParetoK))
            {
                throw shape.Invalid("NaN for a tied maximum, and a number or infinity for any other");
            }

            return !check.Smoothed || double.IsFinite(check.ParetoK)
                ? check : throw smoothed.Invalid("false for a tail with no finite shape");

            // The threshold grows with the number of sources. Another platform can round its logarithm differently.
            static double Threshold(int count, int side) => ParetoLeaveOneOut.Threshold(count) + (side * 1e-12);
        }

        private ImportanceWeights ReadWeights(SavedField field, WeightCheck check, int original, bool independent)
        {
            field.CheckObject("rawLogWeights", "normalized");
            var raw = Values<double>(field.Required("rawLogWeights"), Rows).ToArray();
            var normalized = Values<double>(field.Required("normalized"), Rows).ToArray();
            var sum = 0.0;
            for (var i = 0; i < normalized.Length; i++)
            {
                if (!(raw[i] < double.PositiveInfinity))
                {
                    throw field.Required("rawLogWeights").Invalid("log weights below infinity");
                }

                // A finite log weight can round to zero after normalization and recover in a later update.
                var excluded = double.IsNegativeInfinity(raw[i]);
                if (excluded)
                {
                    _excluded ??= new bool[raw.Length];
                    _excluded[i] = true;
                }

                if (normalized[i] is not (>= 0 and <= 1) || (excluded && normalized[i] != 0))
                {
                    throw field.Required("normalized").Invalid("weights from 0 to 1, and zero for an excluded draw");
                }

                sum += normalized[i];
            }

            if (!(Math.Abs(sum - 1) <= WeightTolerance))
            {
                throw field.Required("normalized").Invalid("weights with a sum of 1");
            }

            return new ImportanceWeights(raw, normalized, check, original, independent);
        }

        private SamplerDiagnostics ReadSampler(SavedField field, ulong seed, int draws, ModelParameter[] parameters, bool updated)
        {
            string[] added = version >= 5 ? ["tuning"] : [];
            field.CheckObject(["method", "warmup", "adaptMass", "targetAcceptance", "initialStepSize", "maxDepth", "maxEnergyIncrease",
                "logDensity", "energy", "meanAcceptance", "maximumEnergyIncrease", "depth",
                "leapfrogSteps", "termination", "terminations", .. added]);
            var method = field.Required("method");
            if (method.Text() != Nuts)
            {
                throw Unknown(method, "method of the sampler");
            }

            var target = field.Required("targetAcceptance");
            var options = new NutsOptions(seed)
            {
                Chains = _chains,
                Draws = draws,
                Warmup = Whole(field.Required("warmup"), 1),
                AdaptMass = field.Required("adaptMass").Boolean(),
                TargetAcceptance = target.FiniteNumber() is > 0 and < 1 and var acceptance
                    ? acceptance : throw target.Invalid("a number between 0 and 1"),
                InitialStepSize = field.Optional("initialStepSize") is { } size ? ReadStepSize(size) : null,
                MaxDepth = Whole(field.Required("maxDepth"), 1, NutsTrajectory.DepthLimit),
                MaxEnergyIncrease = Positive(field.Required("maxEnergyIncrease")),
            };

            int[] shape = [_chains, draws];
            var terminations = ReadTerminations(field.Required("terminations"));
            var logDensity = Values<double>(field.Required("logDensity"), shape, double.IsFinite, "finite numbers");
            var energy = Values<double>(field.Required("energy"), shape, double.IsFinite, "finite numbers");
            var meanAcceptance = Values<double>(field.Required("meanAcceptance"), shape, value => value is >= 0 and <= 1,
                "numbers from 0 to 1");
            // A failed step can give an infinite increase even though the selected state has finite energy.
            var increase = Values<double>(field.Required("maximumEnergyIncrease"), shape, value => value >= 0,
                "numbers of zero or more");
            var depth = Values<int>(field.Required("depth"), shape, value => value >= 0 && value <= options.MaxDepth,
                "depths up to the maximum");
            var steps = Values<int>(field.Required("leapfrogSteps"), shape, value => value >= 1, "positive numbers");
            var codes = Values<byte>(field.Required("termination"), shape, value => value < terminations.Length,
                "positions in the list of terminations");

            // The sampler stops with a divergence exactly when the energy increases by more than the limit.
            for (var i = 0; i < codes.Length; i++)
            {
                if ((terminations[codes[i]] == NutsTermination.Divergence) != (increase[i] > options.MaxEnergyIncrease))
                {
                    throw field.Required("termination").Invalid("a divergence exactly where the energy increase is above the maximum");
                }

                if (!NutsTrajectory.IsValidWork(depth[i], steps[i], terminations[codes[i]], options.MaxDepth))
                {
                    throw field.Required("leapfrogSteps").Invalid("a step count consistent with the depth and termination");
                }
            }

            // The kinetic energy is never negative, and rounding cannot move the energy below this limit.
            for (var i = 0; i < energy.Length; i++)
            {
                if (energy[i] < -logDensity[i])
                {
                    throw field.Required("energy").Invalid("energies no lower than minus the log density");
                }
            }

            var chains = new ReadOnlyMemory<NutsDrawDiagnostics>[_chains];
            for (var chain = 0; chain < chains.Length; chain++)
            {
                var records = new NutsDrawDiagnostics[draws];
                for (var draw = 0; draw < draws; draw++)
                {
                    var i = (chain * draws) + draw;
                    records[draw] = new(logDensity[i], energy[i], terminations[codes[i]], depth[i], steps[i],
                        meanAcceptance[i], increase[i]);
                }

                chains[chain] = records;
            }

            // An older file does not have this part, and neither does its copy in the newest version.
            return new SamplerDiagnostics(options, chains,
                field.Optional("tuning") is { } tuning ? ReadTuning(tuning, options, parameters, updated) : null);
        }

        private WarmupRecord[] ReadTuning(SavedField field, NutsOptions options, ModelParameter[] parameters, bool updated)
        {
            field.CheckObject("parameters", "chains", "inverseMass");

            // Only an update can add parameters, and it adds them after those that warm-up tuned.
            var count = Whole(field.Required("parameters"), updated ? 1 : parameters.Length, parameters.Length);
            _tunedParameters = count;
            var last = parameters[count - 1];
            var coordinates = last.Offset + last.Length;
            var inverseMass = Values<double>(field.Required("inverseMass"), [_chains, coordinates],
                value => double.IsFinite(value) && value > 0, "positive numbers");
            var list = field.Required("chains");
            var records = ReadItems(list, item =>
            {
                item.CheckObject("initialStepSize", "stepSize", "massUpdates", "meanAcceptance", "divergences", "maximumDepthHits",
                    "leapfrogSteps");
                return new WarmupRecord(ReadStepSize(item.Required("initialStepSize")), ReadStepSize(item.Required("stepSize")), [],
                    Whole(item.Required("massUpdates"), 0), Fraction(item.Required("meanAcceptance")),
                    Whole(item.Required("divergences"), 0), Whole(item.Required("maximumDepthHits"), 0),
                    Whole(item.Required("leapfrogSteps"), 1, long.MaxValue));
            });
            if (records.Length != _chains)
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"There must be one item for each chain at {list.Path}.");
            }

            for (var chain = 0; chain < records.Length; chain++)
            {
                records[chain] = records[chain] with { InverseMass = [.. inverseMass.Slice(chain * coordinates, coordinates)] };
                if (!records[chain].IsValid(options, coordinates))
                {
                    throw field.Invalid("results that warm-up can give with the settings of the sampler");
                }
            }

            return records;
        }

        private static NutsTermination[] ReadTerminations(SavedField field)
        {
            var reasons = ReadItems(field, item => Array.IndexOf(s_terminations, item.Text()) is >= 0 and var code
                ? (NutsTermination)code
                : throw Unknown(item, "reason to stop"));
            return reasons.Distinct().Count() == reasons.Length ? reasons : throw field.Invalid("different reasons");
        }

        // The caller finds the columns of coefficients or the keys of groups in a schema, and never both in one.
        private ModelSchema ReadSchema(SavedField field)
        {
            var schema = SchemaFormat.Read(field, _columnsLeft);
            _columnsLeft -= schema.Population?.ColumnCount ?? 0;
            return schema.Varying.Count == 0 && schema.Groups.Count == (schema.Population is null ? 1 : 0)
                ? schema
                : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                    $"This library reads either columns or one set of groups at {field.Path}.");
        }

        private Dimension ReadDimension(SavedField field, ModelSchema[] schemas)
        {
            // Version 1 has no approximate curves.
            string[] added = version >= 5 ? ["curve", "rowSchema", "columnSchema"] : version >= 2 ? ["curve"] : [];
            field.CheckObject(["name", "length", "elementNames", "schema", "trainingRows", .. added]);
            var name = field.Required("name").NonblankText();
            var length = Whole(field.Required("length"), 1);
            var trainingRows = field.Optional("trainingRows");
            if (trainingRows is { } mark && (!mark.Boolean() || field.Optional("schema") is not null))
            {
                throw mark.Invalid("true, and no groups");
            }

            var curve = field.Optional("curve");
            if (curve is { } settings && (trainingRows is not null || field.Optional("schema") is not null))
            {
                throw settings.Invalid("no groups and no training rows for the functions of a curve");
            }

            var (rows, columns) = (field.Optional("rowSchema"), field.Optional("columnSchema"));
            if ((rows ?? columns) is { } side && (field.Optional("elementNames") is null || trainingRows is not null || curve is not null))
            {
                throw side.Invalid("groups only for a table that names its cells");
            }

            if (field.Optional("elementNames") is { } names)
            {
                var named = ReadElementNames(field, names, name, length);
                return rows is null && columns is null ? WithCurve(named)
                    : named.WithTableGroups(ReadGroups(rows), ReadGroups(columns))
                        ?? throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The groups do not match the cells at {field.Path}.");
            }

            if (field.Optional("schema") is not { } reference)
            {
                return WithCurve(new Dimension(name, length) { HasTrainingRows = trainingRows is not null });
            }

            var dimension = Dimension.ForGroups(ReadGroups(reference)!);
            return dimension.Name == name && dimension.Length == length ? dimension
                : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The groups do not match the dimension at {field.Path}.");

            GroupIndex? ReadGroups(SavedField? position) =>
                position is not { } item ? null
                    : Position(item, schemas) is { Population: null } schema ? schema.Groups[0]
                    : throw item.Invalid("the position of a set of groups");

            Dimension WithCurve(Dimension plain) =>
                curve is { } item ? Dimension.ForRecord(plain, ReadCurve(item, length))! : plain;
        }

        private static Dimension ReadCurve(SavedField field, int length)
        {
            field.CheckObject("center", "halfWidth", "kernel", "holdsCoefficients");
            var kernel = field.Required("kernel");
            return kernel.Text() == SquaredExponential
                ? Dimension.ForBasis(ReadBasis(field.Required("center"), field.Required("halfWidth"), length),
                    field.Required("holdsCoefficients").Boolean())
                : throw Unknown(kernel, "kernel");
        }

        // Groups already have keys. Other dimensions can give each element a name, even on training rows.
        private static Dimension ReadElementNames(SavedField field, SavedField list, string name, int length)
        {
            if (field.Optional("schema") is not null)
            {
                throw list.Invalid("no names for the elements of groups");
            }

            if (list.Count() != length)
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The number of names does not match the length at {field.Path}.");
            }

            var names = ReadItems(list, item => item.NonblankText());
            return names.Distinct(StringComparer.Ordinal).Count() == names.Length
                ? new Dimension(name, names) { HasTrainingRows = field.Optional("trainingRows") is not null }
                : throw list.Invalid("a different name for each element");
        }

        private ParameterTransform ReadTransform(SavedField transform) => transform.Text() switch
        {
            Identity => ParameterTransform.Identity,
            Log => ParameterTransform.Log,
            Logit => ParameterTransform.Logit,
            ScaledLogit => ParameterTransform.ScaledLogit,
            LowerLog when version >= 5 => ParameterTransform.LowerLog,
            UpperLog when version >= 5 => ParameterTransform.UpperLog,
            _ => throw Unknown(transform, "transform"),
        };

        private static bool HasBounds(ParameterTransform transform) =>
            transform is ParameterTransform.ScaledLogit or ParameterTransform.LowerLog or ParameterTransform.UpperLog;

        private static Interval ReadBounds(SavedField item, ParameterTransform transform)
        {
            if ((transform == ParameterTransform.UpperLog && item.Optional("lower") is not null) ||
                (transform == ParameterTransform.LowerLog && item.Optional("upper") is not null))
            {
                throw item.Invalid("a single bound for a one-sided transform");
            }

            var lower = transform == ParameterTransform.UpperLog ? double.NegativeInfinity : item.Required("lower").FiniteNumber();
            var upper = transform == ParameterTransform.LowerLog ? double.PositiveInfinity : item.Required("upper").FiniteNumber();
            return lower < upper ? new Interval(lower, upper)
                : throw item.Invalid("an upper bound greater than the lower bound");
        }

        private Support ReadColumnSupport(SavedField column)
        {
            if (column.Value.ValueKind == JsonValueKind.Object)
            {
                column.CheckObject("transform", "lower", "upper");
                var transform = ReadTransform(column.Required("transform"));
                return HasBounds(transform) ? new Support(transform, ReadBounds(column, transform))
                    : throw column.Invalid("bounds only for a transform with explicit limits");
            }

            var name = ReadTransform(column);
            return !HasBounds(name) ? new Support(name)
                : throw column.Invalid("bounds for a transform with explicit limits");
        }

        private ModelParameter[] ReadParameters(ModelSchema[] schemas, Dimension[] dimensions)
        {
            var offset = 0L;
            var field = _content.Required("parameters");
            var blocks = ReadItems(field, item =>
            {
                // Version 1 has no bounds, and one transform for each parameter.
                string[] added = version >= 4 ? ["lower", "upper", "proportionGroups"] : version >= 2 ? ["lower", "upper"] : [];
                item.CheckObject(["name", "length", "dimension", "schema", "transform", .. added]);
                var transform = item.Required("transform");
                var mixed = version >= 2 && transform.Value.ValueKind == JsonValueKind.Array;
                var kind = mixed ? ParameterTransform.Mixed
                    : version >= 4 && transform.Text() == StickBreaking ? ParameterTransform.StickBreaking
                    : ReadTransform(transform);
                GroupIndex? groups = null;
                if (item.Optional("proportionGroups") is { } groupReference)
                {
                    if (kind != ParameterTransform.StickBreaking || Position(groupReference, schemas) is not { Population: null } schema)
                    {
                        throw groupReference.Invalid("a group schema for proportions");
                    }

                    groups = schema.Groups[0];
                }

                var block = ReadShape(item, dimensions, kind, groups);

                // A table is a calculation. Of the parameters, only the shares of several groups can have groups of columns.
                // The groups of their rows are in proportionGroups.
                if (block.Dimension is { HasTableGroups: true } table)
                {
                    if (groups is null || table.RowGroups is not null)
                    {
                        throw item.Required("dimension").Invalid("a dimension without the groups of a table");
                    }

                    if ((long)groups.Count * table.ColumnGroups!.Count != table.Length)
                    {
                        throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The groups do not match the shares at {item.Path}.");
                    }
                }

                if (groups is not null)
                {
                    // The parameter has the groups, and its shares have names. A copy would lose any other groups.
                    if (block.Dimension is { Groups: not null })
                    {
                        throw item.Required("dimension").Invalid("a dimension without groups of its own");
                    }

                    block = block with { Dimension = block.Dimension?.WithCellsNamedAfterKeys() };
                }

                if (kind == ParameterTransform.StickBreaking && item.Optional("schema") is not null)
                {
                    throw item.Invalid("a vector of proportions without a design");
                }

                if (version < 2 && HasBounds(block.Transform))
                {
                    throw Unknown(transform, "transform");
                }

                if (HasBounds(block.Transform))
                {
                    block = block with { Bounds = ReadBounds(item, block.Transform) };
                }
                else if (item.Optional("lower") is not null || item.Optional("upper") is not null)
                {
                    throw item.Invalid("bounds only for a transform with explicit limits");
                }

                // A model calculates the coefficients of a curve, and never samples them.
                if (block.Dimension is { HoldsCoefficients: true })
                {
                    throw item.Required("dimension").Invalid("a dimension that does not hold the coefficients of a curve");
                }

                if (item.Optional("schema") is { } reference)
                {
                    block = WithSchema(item, block, Position(reference, schemas).Population ?? throw reference.Invalid("the position of a design"));
                }

                if (mixed)
                {
                    if ((version < 5 && block.Schema is null) || transform.Value.GetArrayLength() != block.Length)
                    {
                        throw transform.Invalid("one transform per element");
                    }

                    var columns = transform.Items(ReadColumnSupport);
                    if (columns.All(column => column == columns[0]))
                    {
                        throw transform.Invalid("a single transform for columns with the same support");
                    }

                    block = block with { ColumnSupports = columns };
                }

                // Only the order of the blocks matters after a reload, so the file does not hold their offsets.
                block = block with { Offset = (int)offset };
                offset += block.Length;
                return offset <= int.MaxValue ? block
                    : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"There are too many coordinates at {item.Path}.");
            });
            CheckNames(field, blocks.Select(block => block.Name), blocks.Length);
            return blocks.Length != 0 ? blocks : throw field.Invalid("at least one parameter");
        }

        private VariableDraws[] ReadVariables(ModelParameter[] parameters, ModelSchema[] schemas, Dimension[] dimensions)
        {
            var field = _content.Required("variables");
            var others = 0;
            var variables = ReadItems(field, item =>
            {
                ModelParameter block;
                DesignColumn? column = null;
                HilbertSpaceBasis? basis = null;
                var mark = item.Optional("imported");
                if (mark is { } flag && (!flag.Boolean() || _content.Optional("import") is null))
                {
                    throw flag.Invalid("true, and only in a file with an import");
                }

                var imported = mark is not null;
                var deterministic = !imported && item.Optional("parameter") is null;
                if (imported)
                {
                    item.CheckObject("name", "length", "imported", "curveBasis", "values");
                    block = ReadShape(item, dimensions, ParameterTransform.Identity);
                    if (item.Optional("curveBasis") is { } curve)
                    {
                        curve.CheckObject("center", "halfWidth");
                        basis = ReadBasis(curve.Required("center"), curve.Required("halfWidth"), block.Length);
                    }

                    others++;
                }
                else if (_content.Required("kind").Text() == ImportedKind)
                {
                    throw item.Invalid("an imported variable");
                }
                else if (deterministic)
                {
                    item.CheckObject("name", "length", "dimension", "schema", "column", "values");
                    block = ReadShape(item, dimensions, ParameterTransform.Identity);
                    column = ReadEffectColumn(item, block, schemas);
                    if (column is null && item.Optional("schema") is { } design)
                    {
                        block = WithSchema(item, block, Position(design, schemas).Population ?? throw design.Invalid("the position of a design"));
                    }

                    others++;
                }
                else
                {
                    item.CheckObject("parameter", "values", "coordinates");
                    block = Position(item.Required("parameter"), parameters);
                }

                int[] shape = [_chains, _draws, block.ValueCount];
                var valuesField = item.Required("values");
                var values = file.Values<double>(valuesField, shape).Span;
                CheckDraws(valuesField, values, block);
                if (block.Transform == ParameterTransform.Identity)
                {
                    return item.Optional("coordinates") is { } unused
                        ? throw unused.Invalid("no coordinates for the transform 'identity'")
                        : new VariableDraws(_chains, _draws, block, deterministic, values, default)
                        {
                            EffectColumn = column,
                            IsImported = imported,
                            CurveBasis = basis,
                        };
                }

                var coordinatesField = item.Required("coordinates");
                shape[2] = block.Length;
                var coordinates = file.Values<double>(coordinatesField, shape).Span;
                CheckDraws(coordinatesField, coordinates);
                return new VariableDraws(_chains, _draws, block, deterministic, values, coordinates);
            });

            // A calculation or an imported variable never has the name of a parameter, even of one that the caller did
            // not keep.
            CheckNames(field, variables.Select(variable => variable.Name), variables.Length);
            var names = parameters.Select(block => block.Name)
                .Concat(variables.Where(variable => variable.IsDeterministic || variable.IsImported)
                    .Select(variable => variable.Name));
            CheckNames(field, names, parameters.Length + others);
            return variables.Length != 0 ? variables : throw field.Invalid("at least one variable");
        }

        // Only a fit has a likelihood of its own. Draws from the prior do not depend on one.
        private ResponseRecord[] ReadResponses(bool sampled)
        {
            if (_content.Optional("responses") is not { } field)
            {
                return [];
            }

            if (!sampled)
            {
                throw field.Invalid("no such part without the sampler");
            }

            var items = ReadItems(field, item =>
            {
                item.CheckObject("name", "distribution", "link", "offset");
                var name = item.Required("name").NonblankText();
                var linkField = item.Optional("link");
                var offsetField = item.Optional("offset");

                // An offset needs a link, and a link needs a distribution. A regression without an offset has only the other two.
                Link? link = linkField is null && offsetField is null ? null : ReadLink(item.Required("link"));
                var distribution = link is null ? item.Optional("distribution") : item.Required("distribution");
                return new ResponseRecord(name, distribution?.NonblankText(), link, offsetField?.Text() switch
                {
                    null => OffsetKind.None,
                    FixedOffset => OffsetKind.Fixed,
                    LogExposure => OffsetKind.LogExposure,
                    _ => throw Unknown(offsetField.Value, "kind of offset"),
                });
            });
            return items.DistinctBy(item => item.Name, StringComparer.Ordinal).Count() == items.Length
                ? items
                : throw field.Invalid("a different name for each response");
        }

        private static Link ReadLink(SavedField field) => field.Text() switch
        {
            Identity => Link.Identity,
            Logit => Link.Logit,
            Log => Link.Log,
            _ => throw Unknown(field, "link"),
        };

        private Posterior ReadLogLikelihoods(Posterior source)
        {
            if (_content.Optional("logLikelihoods") is not { } field)
            {
                return source;
            }

            var items = ReadItems(field, item =>
            {
                string[] added = version >= 5 ? ["withoutTrials"] : [];
                item.CheckObject(["name", "distribution", "kind", "length", "groups", "values", .. added]);
                var kindField = item.Required("kind");
                var kind = kindField.Text() switch
                {
                    Probability => LikelihoodKind.Probability,
                    Density => LikelihoodKind.Density,
                    Censored when version >= 5 => LikelihoodKind.Censored,
                    _ => throw Unknown(kindField, "kind of likelihood"),
                };
                var length = Whole(item.Required("length"), 1);
                var groups = item.Optional("groups") is { } reference ? Values<int>(reference, [length]).ToArray() : null;
                if (groups is not null && CountDistinct(groups) != length)
                {
                    throw item.Required("groups").Invalid("a different key for each group");
                }

                var values = Values<double>(item.Required("values"), [_chains, _draws, length], double.IsFinite, "finite numbers");
                return new PointwiseLogLikelihood(source, item.Required("name").NonblankText(),
                    item.Required("distribution").NonblankText(), kind, values.ToArray(), length, groups,
                    ReadWithoutTrials(item, kind, length));
            });
            return items.DistinctBy(item => item.Name, StringComparer.Ordinal).Count() == items.Length
                ? source.WithLogLikelihoods(items)
                : throw field.Invalid("a different name for each log likelihood");
        }

        private bool[]? ReadWithoutTrials(SavedField item, LikelihoodKind kind, int length)
        {
            if (item.Optional("withoutTrials") is not { } field)
            {
                return null;
            }

            var marks = Values<byte>(field, [length], value => value <= 1, "only 0 and 1").ToArray();
            return kind == LikelihoodKind.Probability && marks.Contains((byte)1) ? Array.ConvertAll(marks, value => value == 1)
                : throw field.Invalid("a 1 for at least one unit, and only for probabilities");
        }

        private static ModelParameter WithSchema(SavedField field, ModelParameter block, DesignSchema schema) =>
            schema.ColumnCount == block.Length ? block with { Schema = schema }
                : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The columns do not match the length at {field.Path}.");

        // A group effect names the column of its varying block that it multiplies. From version 5, a calculation
        // without groups can have a schema and no column. It holds one coefficient for each column.
        private DesignColumn? ReadEffectColumn(SavedField field, ModelParameter block, ModelSchema[] schemas)
        {
            if (field.Optional("schema") is not { } reference)
            {
                return field.Optional("column") is { } unused ? throw unused.Invalid("a column only with a schema") : null;
            }

            if (version >= 5 && block.Dimension?.Groups is null && field.Optional("column") is null)
            {
                // The coefficients have the names of their columns, so the groups of a table would be a second set of labels.
                return block.Dimension is not { HasTableGroups: true } ? null
                    : throw field.Required("dimension").Invalid("a dimension without the groups of a table");
            }

            var column = field.Required("column");
            var schema = Position(reference, schemas).Population ?? throw reference.Invalid("the position of a design");
            var index = column.Integer<int>();
            if (index < 0 || index >= schema.ColumnCount)
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"No column has the position at {column.Path}.");
            }

            // Only these terms can vary, and each has one column.
            var kind = schema.Terms[schema.Columns[index].TermId].Kind;
            return block.Dimension?.Groups is not null && kind is TermKind.Intercept or TermKind.Continuous
                ? schema.Columns[index]
                : throw column.Invalid("an intercept or a continuous input, for a variable with one value per group");
        }

        private void CheckDraws(SavedField field, ReadOnlySpan<double> values, ModelParameter? block = null)
        {
            // Unconstrained coordinates and identity blocks have no column-specific bounds.
            if (_excluded is null && (block is null || block.Transform == ParameterTransform.Identity))
            {
                if (!Numerics.VectorKernels.AllFinite(values))
                {
                    throw field.Invalid("finite numbers");
                }

                return;
            }

            var length = values.Length / _chains / _draws;
            if (block?.Transform == ParameterTransform.StickBreaking)
            {
                var width = length / (block.ProportionGroups?.Count ?? 1);
                for (var i = 0; i < values.Length; i += width)
                {
                    var row = values.Slice(i, width);
                    if (_excluded?[i / length] == true ? row.ContainsAny(double.PositiveInfinity, double.NegativeInfinity)
                        : !Multinomial.Valid(row, false))
                    {
                        throw field.Invalid("proportions that sum to one");
                    }
                }

                return;
            }

            for (var i = 0; i < values.Length; i++)
            {
                var value = values[i];
                if (_excluded is not null && _excluded[i / length])
                {
                    // An excluded draw can have no value, but it is never infinite.
                    if (double.IsInfinity(value))
                    {
                        throw field.Invalid("numbers that are not infinite");
                    }

                    continue;
                }

                var support = block?.SupportAt(i % length) ?? Support.Real;
                if (!double.IsFinite(value) || (support.Transform == ParameterTransform.Log && value <= 0) ||
                    (support.Transform == ParameterTransform.Logit && value is < 0 or > 1) ||
                    (support.Bounds is { } interval && (value < interval.Lower || value > interval.Upper)))
                {
                    throw field.Invalid("finite numbers in the range of the parameter");
                }
            }
        }

        private int ReadMoveCount(UpdateDiagnostics? update, MoveDiagnostics? moves, ImportedRun? import)
        {
            var field = _content.Required("moveCount");
            var known = (long)(import?.MoveCount ?? 0) + (moves?.MovesPerParticle ?? 0);
            return (int)Whole(field, known, update?.Update > (import?.UpdateCount ?? 0) + 1 ? int.MaxValue : known);
        }

        private MoveDiagnostics ReadMoves(SavedField field, ModelParameter[] parameters)
        {
            field.CheckObject("movesPerParticle", "stepSize", "maxDepth", "transitions", "divergences", "maximumDepthHits",
                "meanAcceptance", "parentAcceptanceRate", "distinctParents", "rejectedStarts", "rejectedMass", "tuning");
            var sweeps = Whole(field.Required("movesPerParticle"), 1);
            var particles = (long)_chains * _draws;
            var transitions = Whole(field.Required("transitions"), 1, long.MaxValue);
            if (particles > int.MaxValue || transitions != sweeps * particles)
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The number of transitions at {field.Path} does not agree.");
            }

            // A transition that diverged cannot also have stopped at the depth limit.
            var divergences = Whole(field.Required("divergences"), 0, transitions);
            var depthHits = Whole(field.Required("maximumDepthHits"), 0, transitions - divergences);
            return new MoveDiagnostics(sweeps, ReadStepSize(field.Required("stepSize")),
                Whole(field.Required("maxDepth"), 1, NutsTrajectory.DepthLimit),
                transitions, divergences, depthHits, Fraction(field.Required("meanAcceptance")),
                Fraction(field.Required("parentAcceptanceRate")), Whole(field.Required("distinctParents"), 1, (int)particles))
            {
                RejectedStarts = Whole(field.Required("rejectedStarts"), 0),
                RejectedMass = Fraction(field.Required("rejectedMass")),
                Tuning = field.Optional("tuning") is { } tuning ? ReadTuning(tuning, parameters) : null,
            };
        }

        private MoveTuning ReadTuning(SavedField field, ModelParameter[] parameters)
        {
            field.CheckObject("succeeded", "transitions", "divergences", "meanAcceptance", "distinctStarts", "newParameters",
                "scales");

            // An update adds its new parameters after all the others.
            var count = Whole(field.Required("newParameters"), 1, parameters.Length);
            if (count > parameters.Length - _tunedParameters)
            {
                throw field.Required("newParameters").Invalid("a number that leaves out the parameters of the original fit");
            }

            var added = parameters[^count..];
            var values = Values<double>(field.Required("scales"), [added.Sum(parameter => parameter.Length)],
                value => double.IsFinite(value) && value > 0, "positive numbers");
            var scales = new MoveScale[values.Length];
            var index = 0;
            foreach (var parameter in added)
            {
                for (var element = 0; element < parameter.Length; element++)
                {
                    scales[index] = new MoveScale(parameter.Name, element, values[index]);
                    index++;
                }
            }

            var transitions = Whole(field.Required("transitions"), 0);
            return new MoveTuning(field.Required("succeeded").Boolean(), transitions,
                Whole(field.Required("divergences"), 0, transitions), Fraction(field.Required("meanAcceptance")),
                Whole(field.Required("distinctStarts"), 1, MoveTuning.Runs), Array.AsReadOnly(scales));
        }

        private ParticleLineage? ReadSources(int originalDraws)
        {
            if (_content.Optional("sources") is not { } field)
            {
                return null;
            }

            var sources = Values<int>(field, [_chains, originalDraws]);
            var next = 0;
            foreach (var source in sources)
            {
                if (source < 0 || source > next)
                {
                    throw field.Invalid("numbers that count up from 0 in the order of first use");
                }

                next += source == next ? 1 : 0;
            }

            return new ParticleLineage(sources.ToArray());
        }

        // R-hat would compare a draw with its own copy if two chains shared a source.
        private bool ReadSeparateChains(ImportedRun? import)
        {
            if (_content.Optional("separateChains") is not { } field || !field.Boolean())
            {
                return false;
            }

            // Only moves keep the chains apart, and they make new rows. After a selection from all chains, no two chains need
            // share a source, so the row numbers and the count of moves must agree too.
            if (_content.Optional("rowIds") is not null ||
                _content.Required("moveCount").Integer<int>() <= (import?.MoveCount ?? 0))
            {
                throw field.Invalid("false, because a selection from all chains came after any moves");
            }

            var groups = _lineage!.Groups;
            var draws = groups.Length / _chains;
            var owners = new int[_lineage.Counts.Length];
            Array.Fill(owners, -1);
            for (var i = 0; i < groups.Length; i++)
            {
                var chain = i / draws;
                if (owners[groups[i]] >= 0 && owners[groups[i]] != chain)
                {
                    throw field.Invalid("false, because two chains share a source");
                }

                owners[groups[i]] = chain;
            }

            return _chains > 1 ? true : throw field.Invalid("false, because there is one chain");
        }

        private int[]? ReadRowIds(int originalDraws)
        {
            if (_content.Optional("rowIds") is not { } field)
            {
                return null;
            }

            var rows = Values<int>(field, Rows, value => value >= 0, "numbers of zero or more").ToArray();
            CheckCopies(field, rows, _lineage!.Groups, _draws / originalDraws, "one source for all copies of a row");
            return rows;
        }

        // The author of a file can choose many numbers with the same default hash code.
        private static int CountDistinct(int[] values) => values.Distinct(SeededEqualityComparer<int>.Instance).Count();

        // Copies of one row have the same history. Otherwise a later weight check would count them as separate draws.
        private static void CheckCopies(SavedField field, int[] rows, int[] values, int repeats, string expected)
        {
            var first = new Dictionary<int, int>(SeededEqualityComparer<int>.Instance);
            for (var i = 0; i < rows.Length; i++)
            {
                var value = values[i / repeats];
                if (!first.TryAdd(rows[i], value) && first[rows[i]] != value)
                {
                    throw field.Invalid(expected);
                }
            }
        }

        private ResampledPosterior ReadResampled(SavedDraws saved, UpdateDiagnostics update, MoveDiagnostics? moves)
        {
            var field = _content.Required("resampling");
            field.CheckObject("seed", "distinctAncestors", "ancestors");
            var candidates = (long)_chains * update.OutputDraws;
            var ancestors = Values<int>(field.Required("ancestors"), Rows, value => value >= 0 && value < candidates,
                "positions of draws before the selection").ToArray();
            var count = field.Required("distinctAncestors");
            var distinct = Whole(count, 1, CountDistinct(ancestors));

            // A move can replace the parent of a row, so only a selection without moves links each ancestor to its row.
            if (saved.RowIds is { } rows)
            {
                CheckCopies(field.Required("ancestors"), ancestors, rows, 1, "one row number for all copies of an ancestor");
                if (distinct != CountDistinct(rows))
                {
                    throw count.Invalid("the number of different row numbers");
                }
            }

            // The sources give the fitted rows after the last swap, so they do not show where a draw started.
            if (saved.SeparateChains && ancestors.Where((ancestor, i) => ancestor / update.OutputDraws != i / _draws).Any())
            {
                throw _content.Required("separateChains").Invalid("false, because a draw started from another chain");
            }

            var resampling = new ResamplingDiagnostics(field.Required("seed").Integer<ulong>(), ancestors.Length, distinct);
            return new ResampledPosterior(saved, update, resampling, moves, ancestors);
        }

        private ModelParameter ReadShape(SavedField field, Dimension[] dimensions, ParameterTransform transform,
            GroupIndex? groups = null)
        {
            var name = field.Required("name").NonblankText();
            var length = Whole(field.Required("length"), 1);
            var dimension = field.Optional("dimension") is { } reference ? Position(reference, dimensions) : null;
            var sets = groups?.Count ?? 1;
            var valid = transform == ParameterTransform.StickBreaking
                ? dimension is not null && sets > 0 && dimension.Length - sets == length && length % sets == 0
                : dimension is null || dimension.Length == length;
            return valid
                ? new ModelParameter(name, 0, length, dimension, transform, null) { ProportionGroups = groups }
                : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The dimension does not match the length at {field.Path}.");
        }

        private static void CheckNames(SavedField field, IEnumerable<string> names, int count)
        {
            if (names.Distinct(StringComparer.Ordinal).Count() != count)
            {
                throw field.Invalid("a different name for each parameter and each calculation");
            }
        }

        // Borrow the columns while assembling diagnostic records. Only arrays that the draws keep need a copy.
        private ReadOnlySpan<T> Values<T>(SavedField field, int[] shape, Predicate<T>? valid = null, string expected = "")
            where T : unmanaged
        {
            var values = file.Values<T>(field, shape).Span;
            if (valid is not null)
            {
                foreach (var value in values)
                {
                    if (!valid(value))
                    {
                        throw field.Invalid(expected);
                    }
                }
            }

            return values;
        }

        private static T[] ReadItems<T>(SavedField? list, Func<SavedField, T> read)
        {
            if (list is not { } field)
            {
                return [];
            }

            var items = field.Items(read);
            return items.Length != 0 ? items : throw field.Invalid("at least one item");
        }

        private T Position<T>(SavedField field, T[] items) where T : class
        {
            var position = field.Integer<int>();
            if (position < 0 || position >= items.Length)
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"Nothing has the position at {field.Path}.");
            }

            _used.Add(items[position]);
            return items[position];
        }

        private void CheckUsed(string name, object[] items)
        {
            if (!Array.TrueForAll(items, _used.Contains))
            {
                throw _content.Required(name).Invalid("only items that another part uses");
            }
        }

        private static int Whole(SavedField field, int minimum, int maximum = int.MaxValue) =>
            Whole<int>(field, minimum, maximum);

        private static T Whole<T>(SavedField field, T minimum, T maximum) where T : struct, IBinaryInteger<T>
        {
            var value = field.Integer<T>();
            return value >= minimum && value <= maximum
                ? value
                : throw field.Invalid(FormattableString.Invariant($"a whole number from {minimum} to {maximum}"));
        }

        private static double Positive(SavedField field) =>
            field.FiniteNumber() is > 0 and var value ? value : throw field.Invalid("a positive number");

        private static double ReadStepSize(SavedField field)
        {
            var step = field.FiniteNumber();
            return NutsTrajectory.IsValidStepSize(step) ? step : throw field.Invalid("a step size with a positive half step");
        }

        private static double Fraction(SavedField field) =>
            field.FiniteNumber() is >= 0 and <= 1 and var value ? value : throw field.Invalid("a number from 0 to 1");

        private static FormatException Unknown(SavedField field, string what) =>
            SavedFileError.Load(SavedFileError.UnknownType, $"The {what} at {field.Path} is unknown.");
    }
}
