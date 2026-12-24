// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

// Draws from a file share no objects with a model that the caller declares again. These checks compare what the file
// holds. It does not hold the priors, the formulas or the data.
public sealed partial class CompiledModel
{
    // Another platform can round differently, and a nearly singular covariance makes that difference larger.
    private const double RecomputedTolerance = 1e-6;

    private static void CheckSavedBlock(ParameterBlock block, ParameterBlock? saved)
    {
        if (saved is null)
        {
            throw Mismatch($"The model has the parameter '{block.Name}', and the file has no parameter in that position.");
        }

        if (saved.Name != block.Name)
        {
            throw Mismatch($"The model has the parameter '{block.Name}' where the file has '{saved.Name}'. " +
                "Declare the parameters in the same order.");
        }

        if (saved.Length != block.Length)
        {
            throw Mismatch($"'{block.Name}' has length {block.Length} in the model and {saved.Length} in the file.");
        }

        if (saved.Transform != block.Transform)
        {
            throw Mismatch($"'{block.Name}' has the transform {block.Transform} in the model and {saved.Transform} in the file.");
        }

        if (!SameSchema(block.Schema, saved.Schema))
        {
            throw Mismatch($"The design of '{block.Name}' has other columns, centers or scales in the file. " +
                "Build it from the training rows, or use the schema in the file.");
        }

        CheckSavedDimension(block.Name, block.Dimension, saved.Dimension);
    }

    private static void CheckSavedDimension(string name, Dimension? dimension, Dimension? saved)
    {
        if (dimension?.Name != saved?.Name || dimension?.Length != saved?.Length)
        {
            throw Mismatch($"'{name}' has another dimension in the file.");
        }

        if (!SameGroups(dimension?.Groups, saved?.Groups))
        {
            throw Mismatch($"The groups of '{name}' have other keys, or another order, in the file.");
        }
    }

    // The parameters alone do not show how a varying block encodes its rows, or where a latent curve has its points.
    private void CheckSavedOutputs(ParameterDraws source, PosteriorVariable[] inputs)
    {
        var curves = new List<(int Output, PosteriorVariable Saved)>();
        for (var i = 0; i < Outputs.Count; i++)
        {
            var output = Outputs[i];
            var isCurve = output.Dimension is { HasTrainingRows: true };
            if (output.EffectColumn is null && !isCurve)
            {
                continue;
            }

            var saved = source.Variables.FirstOrDefault(variable => variable.Name == output.Name)
                ?? throw Mismatch($"The draws omit '{output.Name}', which shows whether they fit this model.");
            CheckSavedDimension(output.Name, output.Dimension, saved.Dimension);
            if (isCurve)
            {
                curves.Add((i, saved));
            }
            else if (saved.EffectColumn is not { } column || column.Index != output.EffectColumn!.Index ||
                !SameSchema(output.EffectColumn.Owner, saved.EffectSchema))
            {
                throw Mismatch($"The varying block of '{output.Name}' has other columns, centers or scales in the file. " +
                    "Build it from the training rows, or use the schema in the file.");
            }
        }

        if (curves.Count != 0)
        {
            CheckSavedCurves(source, inputs, curves);
        }
    }

    private void CheckSavedCurves(ParameterDraws source, PosteriorVariable[] inputs, List<(int Output, PosteriorVariable Saved)> curves)
    {
        // An excluded draw can have no values. At least one draw has weight.
        var row = 0;
        while (source.SkipPrediction(row / source.Draws, row % source.Draws, true))
        {
            row++;
        }

        var (chain, draw) = Math.DivRem(row, source.Draws);
        var position = new double[CoordinateCount];
        var workspace = new double[OutputWorkspaceLength];
        RestorePosition(inputs, position, chain, draw);
        foreach (var step in _outputSteps)
        {
            step.Forward(position, workspace, workspace.AsSpan(step.Start, step.Node.Length));
        }

        foreach (var (output, saved) in curves)
        {
            var values = workspace.AsSpan(_outputOffsets[output], saved.Length);
            for (var i = 0; i < values.Length; i++)
            {
                if (!IsRecomputed(saved.ChainValues(chain)[draw, i], values[i]))
                {
                    throw Mismatch($"The curve '{saved.Name}' has other values in the file. " +
                        "Use the same inputs, kernel, jitter and fixed parameters.");
                }
            }
        }
    }

    // A marginal process predicts from the training data. The file has no data, but it has the log density of each
    // original draw, which depends on the data. A selection loses the link from a row to its transition.
    private void CheckSavedDensity(ParameterDraws source, PosteriorVariable[] inputs)
    {
        if (source.Sampler is not { } sampler || source.ParticleRows)
        {
            return;
        }

        var copies = source.Draws / sampler.Options.Draws;
        var position = new double[CoordinateCount];
        var gradient = new double[CoordinateCount];
        var workspace = new double[WorkspaceLength];
        for (var chain = 0; chain < source.Chains; chain++)
        {
            foreach (var draw in (ReadOnlySpan<int>)[0, sampler.Options.Draws - 1])
            {
                RestorePosition(inputs, position, chain, draw * copies);
                var density = Evaluate(position, gradient, workspace);
                if (!IsRecomputed(sampler.Statistics(chain)[draw].LogDensity, density))
                {
                    throw Mismatch("The log density of the model differs from the one in the file. " +
                        "Use the same priors, likelihood and training data.");
                }
            }
        }
    }

    private static bool IsRecomputed(double saved, double value) =>
        Math.Abs(saved - value) <= RecomputedTolerance * Math.Max(1, Math.Abs(saved));

    private static bool SameSchema(DesignSchema? first, DesignSchema? second) =>
        ReferenceEquals(first, second) ||
        (first is not null && second is not null && SameText(new ModelSchema(first), new ModelSchema(second)));

    private static bool SameGroups(GroupIndex? first, GroupIndex? second) =>
        ReferenceEquals(first, second) ||
        (first is not null && second is not null &&
            (first.SharesLevels(second) || SameText(new ModelSchema(null, [first]), new ModelSchema(null, [second]))));

    // The saved form has every property that gives a column or a key its meaning.
    private static bool SameText(ModelSchema first, ModelSchema second)
    {
        try
        {
            return Text(first).AsSpan().SequenceEqual(Text(second));
        }
        catch (NotSupportedException)
        {
            // A schema with no saved form cannot be the one in the file.
            return false;
        }

        static byte[] Text(ModelSchema schema)
        {
            foreach (var input in schema.Population?.Inputs ?? [])
            {
                input.CheckSaved();
            }

            foreach (var group in schema.Groups)
            {
                group.CheckSaved();
            }

            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                SchemaFormat.Write(writer, schema);
            }

            return buffer.WrittenSpan.ToArray();
        }
    }

    private static ArgumentException Mismatch(string message) =>
        new("The draws come from a file and do not match this model. " + message);
}
