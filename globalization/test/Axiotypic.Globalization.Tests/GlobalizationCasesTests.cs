// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Testing;

namespace Axiotypic.Globalization.Tests;

/// <summary>
/// Checks the cases in <c>globalization-cases.json</c>, which libraries in other languages also read.
/// </summary>
public sealed class GlobalizationCasesTests
{
    private static readonly Dictionary<string, SharedCase[]> s_cases = SharedCase.ReadFile("globalization-cases.json");

    private static readonly Dictionary<string, Action<SharedCase>> s_checks = new()
    {
        ["languageTag"] = CheckLanguageTag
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

    private static void CheckLanguageTag(SharedCase @case)
    {
        @case.CheckJsonAndText<LanguageTag>(JsonSerializerOptions.Default);

        if (@case.Rejected)
        {
            Assert.Null(@case.Standard);
        }
        else
        {
            Assert.Equal(@case.Standard, JsonSerializer.Deserialize<LanguageTag>(@case.Json!).ToStringFormatted());
        }
    }
}
