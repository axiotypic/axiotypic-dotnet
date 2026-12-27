// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Modeling;

/// <summary>Names a population term by its inputs, so that it means the same in the schema of every study.</summary>
/// <remarks>
/// A column index or a display label can belong to different terms in two schemas. An input can also be called
/// <c>age:group</c>, so the names stay apart here. The default value is the intercept.
/// </remarks>
/// <param name="Left">The input of a main effect, or the first input of an interaction.</param>
/// <param name="Right">The second input of an interaction.</param>
internal readonly record struct TermIdentity(string? Left, string? Right = null)
{
    /// <summary>Finds this term in a bound schema.</summary>
    /// <exception cref="ArgumentException">The schema has no such term.</exception>
    public Term Resolve(DesignSchema schema)
    {
        if (Left is not null)
        {
            return Right is null ? schema.Term(Left) : schema.Interaction(Left, Right);
        }

        var first = schema.Terms[0];
        return first.Kind == TermKind.Intercept ? first : throw new ArgumentException("The schema has no intercept.", nameof(schema));
    }
}

/// <summary>What a formula says about one predictor, before any study supplies values.</summary>
/// <param name="Name">The name of the column.</param>
/// <param name="ItemType">The element type of the column.</param>
/// <param name="Center">The rule for the center of a number.</param>
/// <param name="Scale">The rule for the divisor of a number.</param>
/// <param name="Coding">The coding of a category, or null for a number.</param>
/// <param name="Reference">The reference key of treatment coding, or null.</param>
/// <param name="Levels">The keys of a category in coefficient order. A number has none.</param>
internal sealed record PredictorDescription(string Name, Type ItemType, Center Center, Scale Scale, CodingKind? Coding,
    object? Reference, ImmutableArray<object> Levels)
{
    /// <summary>Gets whether the predictor is a number and not a category.</summary>
    public bool IsNumeric => Coding is null;
}

/// <summary>The parts of a binomial formula as data alone. It holds no delegate, and nothing learned from a study.</summary>
/// <remarks>A formula that this version cannot describe in full is refused, and never described in part.</remarks>
internal sealed class FormulaDescription
{
    /// <summary>The version of the parts that a description has. A new part needs a new version.</summary>
    public const int CurrentVersion = 1;

    private FormulaDescription(BinomialColumn counts, ImmutableArray<PredictorDescription> predictors,
        ImmutableArray<TermIdentity> terms)
    {
        Successes = counts.Successes;
        SuccessesType = counts.SuccessesType;
        Trials = counts.Trials!;
        TrialsType = counts.TrialsType!;
        Predictors = predictors;
        Terms = terms;
    }

    public int Version { get; } = CurrentVersion;
    public string Successes { get; }
    public Type SuccessesType { get; }
    public string Trials { get; }
    public Type TrialsType { get; }
    public ImmutableArray<PredictorDescription> Predictors { get; }

    /// <summary>Gets the terms in the order of the design.</summary>
    public ImmutableArray<TermIdentity> Terms { get; }

    /// <summary>Finds a predictor by its ordinal name, or returns null.</summary>
    public PredictorDescription? Find(string name) => Predictors.FirstOrDefault(predictor => predictor.Name == name);

    /// <summary>Gets whether the formula reads a column of this name, as a predictor or as a count.</summary>
    public bool Reads(string name) => name == Successes || name == Trials || Find(name) is not null;

    /// <summary>Describes a formula.</summary>
    /// <exception cref="NotSupportedException">This version has no part for something that the formula uses.</exception>
    /// <exception cref="ArgumentException">The levels of a category cannot give its coding.</exception>
    public static FormulaDescription Create(RegressionFormula formula)
    {
        if (formula.Binomial is not { Trials: not null } counts)
        {
            throw Unsupported("a response other than binomial counts with a column of trials");
        }

        if (formula.Offset is not null)
        {
            throw Unsupported("an offset");
        }

        if (formula.Plan.HasVarying)
        {
            throw Unsupported("coefficients that vary by group");
        }

        if (formula.Plan.Inputs.Count == 0)
        {
            throw Unsupported("a formula with no predictors");
        }

        foreach (var type in new[] { counts.SuccessesType, counts.TrialsType! })
        {
            CheckType(type, "a count");
        }

        return new FormulaDescription(counts, [.. formula.Plan.Inputs.Select(input => Describe(input, nameof(formula)))], [.. formula.Plan.Terms()]);
    }

    private static PredictorDescription Describe(Predictor input, string parameter)
    {
        CheckType(input.ItemType, $"'{input.Name}'");
        if (input.Coding is not { } coding)
        {
            return new(input.Name, input.ItemType, input.Center, input.Scale, null, null, []);
        }

        // Without declared levels, two studies with different categories would give one coefficient two meanings.
        if (input.Levels is not { } levels)
        {
            throw Unsupported($"levels of '{input.Name}' that come from each study. List them in the formula instead");
        }

        var column = StudyColumn.Copy(input.Name, input.ItemType, levels);
        ImmutableArray<object> keys = [.. Enumerable.Range(0, column.Length).Select(column.KeyAt).OfType<object>()];
        if (keys.Length != column.Length || keys.Distinct().Count() != keys.Length)
        {
            throw new ArgumentException($"The levels of '{input.Name}' must be present and distinct.", parameter);
        }

        if (keys.Length < (coding.Kind == CodingKind.Indicators ? 1 : 2))
        {
            throw new ArgumentException($"The coding of '{input.Name}' needs more levels.", parameter);
        }

        var reference = coding.Kind == CodingKind.Treatment ? coding.Reference ?? keys[0] : null;
        return reference is null || keys.Contains(reference)
            ? new(input.Name, input.ItemType, default, default, coding.Kind, reference, keys)
            : throw new ArgumentException($"The reference of '{input.Name}' is not one of its levels.", parameter);
    }

    private static void CheckType(Type type, string input)
    {
        if (!StudyColumn.CanHold(type))
        {
            throw Unsupported($"the type {type.Name} for {input}");
        }
    }

    private static NotSupportedException Unsupported(string part) =>
        new($"An analysis plan cannot use {part}. This version supports fixed effects on grouped binomial counts.");
}
