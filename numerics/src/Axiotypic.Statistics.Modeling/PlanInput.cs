// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Text.Json;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A predictor of a formula as data. Its element type is known only below this class.</summary>
internal abstract class PlanInput(string name)
{
    public string Name { get; } = name;

    /// <summary>Gets the number of columns of the main effect.</summary>
    public abstract int ColumnCount { get; }

    /// <summary>Gets the element type for a message.</summary>
    public abstract string TypeName { get; }

    /// <summary>Gives the type, the coding and all levels as text, in the same form in every culture.</summary>
    public abstract string Describe();

    /// <summary>Declares the main effect that this input describes.</summary>
    public abstract MainEffect Declare();

    public abstract void Write(Utf8JsonWriter writer);

    /// <summary>Finds why a profile cannot give this value to the input, or returns null if it can.</summary>
    public abstract string? FindProblem(ProfileValue value);

    /// <summary>Writes a value that <see cref="FindProblem"/> accepts.</summary>
    public abstract void WriteValue(Utf8JsonWriter writer, ProfileValue value);

    public abstract ProfileValue ReadValue(SavedField field);

    /// <summary>Makes a column from values that <see cref="FindProblem"/> accepts.</summary>
    public abstract ReadOnlySeries CreateColumn(params ProfileValue[] values);
}

/// <summary>A numeric predictor.</summary>
internal abstract class PlanNumber(string name, Center center, Scale scale) : PlanInput(name)
{
    public const string Mean = "mean";
    public const string SampleStandardDeviation = "sampleStandardDeviation";

    public Center Center { get; } = center;

    public Scale Scale { get; } = scale;

    /// <summary>Whether each study gives the center or the divisor.</summary>
    public bool IsLearned => Center.Learn || Scale.Learn;

    public override int ColumnCount => 1;

    /// <summary>Gets the value as the design reads it.</summary>
    public abstract double ValueOf(ProfileValue value);

    /// <summary>Gets the grid value as the design reads it, or null if the column cannot hold it.</summary>
    /// <remarks>
    /// A 32-bit float holds the nearest value to 0.1, which is not the nearest double. A whole-number type cannot
    /// hold 10.5, so that number matches no row.
    /// </remarks>
    public abstract double? GridValue(double number);

    /// <summary>Reads every number, with NaN for a missing one, or returns null for a column of another type.</summary>
    public abstract double[]? TryRead(IReadOnlySeries series);

    /// <summary>Gets the center and the divisor that a study gave.</summary>
    public abstract (double Center, double Divisor) FindTransform(DesignInput input);

    public static PlanInput Read(SavedField field)
    {
        field.CheckObject("name", "kind", "type", "center", "divisor");
        var name = field.Required("name").NonblankText();
        var type = SavedNumberType.Find(field.Required("type"));
        var center = field.Required("center");
        var divisor = field.Required("divisor");
        return type.CreatePlanInput(name,
            IsWord(center, Mean) ? Center.Mean : Center.At(center.FiniteNumber()),
            IsWord(divisor, SampleStandardDeviation) ? Scale.SampleStandardDeviation
                : divisor.FiniteNumber() > 0 ? Scale.By(divisor.FiniteNumber()) : throw divisor.Invalid("a positive number"));

        static bool IsWord(SavedField field, string word) => field.Value.ValueKind == JsonValueKind.String &&
            (field.Text() == word ? true : throw field.Invalid($"a finite number or \"{word}\""));
    }
}

internal sealed class PlanNumber<T>(string name, SavedNumberType<T> type, Center center, Scale scale)
    : PlanNumber(name, center, scale) where T : struct, INumberBase<T>
{
    private static readonly bool s_hasFractions = !T.IsZero(T.CreateChecked(0.5));

    public override string TypeName => typeof(T).Name;

    public override string Describe() =>
        $"Number ({type.Name}). Center: {(Center.Learn ? "the mean of the study" : PlanText.Show(Center.Value + 0.0))}. " +
        $"Divisor: {(Scale.Learn ? "the sample standard deviation of the study" : PlanText.Show(Scale.Divisor))}.";

    public override MainEffect Declare() => Formula.Continuous<T>(Name, Center, Scale);

    public override void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("name", Name);
        writer.WriteString("kind", SchemaFormat.Continuous);
        writer.WriteString("type", type.Name);
        if (Center.Learn)
        {
            writer.WriteString("center", Mean);
        }
        else
        {
            // Zero has two signs that mean the same here, so write one of them.
            SavedJson.WriteFiniteNumber(writer, "center", Center.Value + 0.0);
        }

        if (Scale.Learn)
        {
            writer.WriteString("divisor", SampleStandardDeviation);
        }
        else
        {
            SavedJson.WriteFiniteNumber(writer, "divisor", Scale.Divisor);
        }

        writer.WriteEndObject();
    }

    public override string? FindProblem(ProfileValue value) =>
        value is not ProfileValue<T> typed ? $"needs a value of type {TypeName}, not {value.TypeName}"
        : CategorySet.IsMissing(typed.Value) || !double.IsFinite(double.CreateChecked(typed.Value)) ? "needs a finite number"
        : TryConvert(double.CreateChecked(typed.Value)) is not { } kept || !kept.Equals(typed.Value)
            ? "needs a number that a double can hold without losing digits"
        : null;

    public override void WriteValue(Utf8JsonWriter writer, ProfileValue value) =>
        SavedJson.WriteFiniteNumber(writer, Name, ValueOf(value) + 0.0);

    public override ProfileValue ReadValue(SavedField field)
    {
        var number = field.FiniteNumber();
        return TryConvert(number) is { } value && !LosesDigits(field.Value, number)
            ? new ProfileValue<T>(value) : throw field.Invalid("a number that the type of the input can hold exactly");
    }

    public override ReadOnlySeries CreateColumn(params ProfileValue[] values) =>
        ReadOnlySeries.Create(Array.ConvertAll(values, value => ((ProfileValue<T>)value).Value), Name);

    public override double ValueOf(ProfileValue value) => double.CreateChecked(((ProfileValue<T>)value).Value);

    public override double? GridValue(double number)
    {
        if (!s_hasFractions)
        {
            return TryConvert(number) is null ? null : number;
        }

        try
        {
            var kept = double.CreateChecked(Convert(number));
            return double.IsFinite(kept) && TryConvert(kept) is not null ? kept : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    public override double[]? TryRead(IReadOnlySeries series)
    {
        if (series is not IReadOnlySeries<T> typed)
        {
            return null;
        }

        var values = typed.AsReadOnlySpan();
        var result = new double[values.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = CategorySet.IsMissing(values[i]) ? double.NaN : double.CreateChecked(values[i]);
        }

        return result;
    }

    public override (double Center, double Divisor) FindTransform(DesignInput input)
    {
        var learned = (ContinuousInput<T>)input;
        return (learned.Center, learned.Divisor);
    }

    // Reading a number as a double rounds it, which can change a whole number or a decimal. The text must therefore be the
    // exact number or the shortest text of the double, which is what a plan writes. For 2^60 that is 1.152921504606847E+18.
    // A decimal holds every whole number that a saved type can.
    private static bool LosesDigits(JsonElement token, double number)
    {
        if (s_hasFractions && typeof(T) != typeof(decimal))
        {
            return false;
        }

        try
        {
            // decimal.TryParse can round a long fraction or a very small number to the expected value.
            var stated = Utf8JsonNumberReader.ReadExactDigits<decimal>(JsonMarshal.GetRawUtf8Value(token));
            var shortest = decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            return stated != shortest && (s_hasFractions || stated != (decimal)(Int128)number);
        }
        catch (Exception exception) when (exception is JsonException or OverflowException)
        {
            return true;
        }
    }

    // Converts without a change to the value, or returns null.
    private static T? TryConvert(double number)
    {
        try
        {
            var value = Convert(number);
            return !CategorySet.IsMissing(value) && double.CreateChecked(value) == number ? value : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    // A direct conversion gives a decimal every digit of the binary number, such as 0.1000000000000000055511151231. The
    // shortest text of the double gives 0.1, which is what a person writes and what the file holds.
    private static T Convert(double number) => typeof(T) == typeof(decimal)
        ? (T)(object)decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture)
        : T.CreateChecked(number);
}

/// <summary>A predictor with a fixed list of levels.</summary>
internal abstract class PlanCategory(string name) : PlanInput(name)
{
    /// <summary>Marks a missing key in the result of <see cref="TryRead"/>.</summary>
    public const int Missing = -1;

    /// <summary>Marks a key that is not a level in the result of <see cref="TryRead"/>.</summary>
    public const int Unknown = -2;

    /// <summary>Whether the keys are text, as the groups of a <see cref="BinomialGrid"/> are.</summary>
    public abstract bool HasTextKeys { get; }

    /// <summary>Finds the level with this text, or returns -1. Use it only if the keys are text.</summary>
    public abstract int FindText(string key);

    /// <summary>Writes the key of a level for a message.</summary>
    public abstract string Show(int level);

    /// <summary>Gets the level of a value that <see cref="PlanInput.FindProblem"/> accepts.</summary>
    public abstract int LevelOf(ProfileValue value);

    /// <summary>Reads the level of every row and marks the bad ones, or returns null for a column of another type.</summary>
    public abstract int[]? TryRead(IReadOnlySeries series);
}

internal sealed class PlanCategory<T>(SavedKeyType<T> type, CategoricalInput<T> input) : PlanCategory(input.Name)
    where T : notnull, IEquatable<T>
{
    /// <summary>Checks a declaration. The coding and the levels are the same as those of a design schema.</summary>
    public static PlanCategory<T> Create(string name, Coding coding, T[]? levels)
    {
        var type = SavedKeyType.Of<T>(name);
        if (levels is null)
        {
            throw new ArgumentException(
                $"A plan needs the levels of '{MessageText.Describe(name)}'. Supply them to Formula.Categorical.",
                nameof(levels));
        }

        var input = new CategoricalInput<T>(name, DesignMatrixBuilder.Lookup<T>(name, levels, null, null), coding);
        input.CheckSaved();
        return new PlanCategory<T>(type, input);
    }

    public override int ColumnCount => input.ColumnCount;

    public override string TypeName => typeof(T).Name;

    public override bool HasTextKeys => typeof(T) == typeof(string) || typeof(T) == typeof(NaValue<string>);

    public override string Describe() =>
        $"Category ({type.Name}). Levels: {string.Join(", ", input.Levels.Keys.Select(PlanText.Show))}. " +
        $"Coding: {input.Kind}{(input.ReferenceIndex is { } reference ? $", with the reference {PlanText.Show(input.Levels.Keys[reference])}" : "")}.";

    public override MainEffect Declare() => Formula.Categorical(Name, input.Kind switch
    {
        CodingKind.Sum => Coding.Sum(),
        CodingKind.Indicators => Coding.Indicators(),
        _ => Coding.Treatment(input.Levels.Keys[input.ReferenceIndex!.Value]),
    }, input.Levels.Keys.ToArray());

    public override void Write(Utf8JsonWriter writer) => type.Write(writer, input);

    public override string? FindProblem(ProfileValue value) =>
        value is not ProfileValue<T> typed ? $"needs a value of type {TypeName}, not {value.TypeName}"
        : input.Levels.IndexOf(typed.Value) < 0 ? "needs one of the levels in the formula"
        : null;

    public override void WriteValue(Utf8JsonWriter writer, ProfileValue value)
    {
        writer.WritePropertyName(Name);
        type.WriteKey(writer, ((ProfileValue<T>)value).Value);
    }

    public override ProfileValue ReadValue(SavedField field) => new ProfileValue<T>(type.ReadKey(field));

    public override ReadOnlySeries CreateColumn(params ProfileValue[] values) =>
        ReadOnlySeries.Create(Array.ConvertAll(values, value => ((ProfileValue<T>)value).Value), Name);

    public override int FindText(string key) =>
        typeof(T) == typeof(string) ? input.Levels.IndexOf((T)(object)key)
        : typeof(T) == typeof(NaValue<string>) ? input.Levels.IndexOf((T)(object)(NaValue<string>)key)
        : -1;

    public override string Show(int level)
    {
        var key = input.Levels.Keys[level];
        return HasTextKeys ? PlanText.Show(PlanText.Shorten(key.ToString()!)) : PlanText.Show(key);
    }

    public override int LevelOf(ProfileValue value) => input.Levels.IndexOf(((ProfileValue<T>)value).Value);

    public override int[]? TryRead(IReadOnlySeries series)
    {
        if (series is not IReadOnlySeries<T> typed)
        {
            return null;
        }

        var values = typed.AsReadOnlySpan();
        var levels = new int[values.Length];
        for (var i = 0; i < levels.Length; i++)
        {
            levels[i] = CategorySet.IsMissing(values[i]) ? Missing
                : input.Levels.IndexOf(values[i]) is >= 0 and var level ? level : Unknown;
        }

        return levels;
    }
}
