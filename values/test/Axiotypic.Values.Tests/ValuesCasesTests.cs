// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values;

/// <summary>Checks the cases in <c>values-cases.json</c>, which libraries in other languages also read.</summary>
public sealed class ValuesCasesTests
{
    private static readonly Dictionary<string, SharedCase[]> s_cases = SharedCase.ReadFile("values-cases.json");

    private static readonly Dictionary<string, Action<SharedCase>> s_checks = new()
    {
        ["ageInMonths"] = CheckJsonAndText<AgeInMonths>,
        ["dateMonthOnly"] = CheckJsonAndText<DateMonthOnly>,
        ["yearDate"] = CheckJson<YearDate>,
        ["yearDateText"] = static @case => @case.CheckText<YearDate>(),
        ["identifier"] = CheckJsonAndText<Identifier>,
        ["code"] = CheckJsonAndText<Code>,
        ["label"] = CheckJsonAndText<Label>
    };

    public static TheoryData<string, string> Names => SharedCase.GetNames(s_cases);

    [Theory]
    [MemberData(nameof(Names))]
    public void AValueIsReadAndWrittenAsTheCaseSays(string list, string name)
    {
        s_checks[list](s_cases[list].Single(c => c.Name == name));
    }

    [Fact]
    public void TheFileHasEveryList()
    {
        Assert.Equal(s_checks.Keys.Order(), s_cases.Keys.Order());
    }

    private static void CheckJson<T>(SharedCase @case)
    {
        @case.CheckJson<T>(TestJsonOptions.RelaxedJsonEscaping);
    }

    private static void CheckJsonAndText<T>(SharedCase @case)
        where T : ISpanParsable<T>
    {
        CheckJson<T>(@case);

        // Only JSON has a limit on the white space around a value.
        if (ReadString(@case.Json!) is { Length: <= 1024 } text)
        {
            (@case with { Text = text, Writes = ReadString(@case.Writes ?? @case.Json!) }).CheckText<T>();
        }
    }

    // JSON that is not a string, or is not valid, has no text.
    private static string? ReadString(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
