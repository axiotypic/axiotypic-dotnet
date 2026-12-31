// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>Checks the cases in <c>core-cases.json</c>, which libraries in other languages also read.</summary>
public sealed class CoreCasesTests
{
    private static readonly Dictionary<string, SharedCase[]> s_cases = SharedCase.ReadFile("core-cases.json");

    private static readonly Dictionary<string, Action<SharedCase>> s_checks = new()
    {
        ["trilean"] = CheckJson<Trilean>,
        ["trileanText"] = static @case => @case.CheckText<Trilean>(),
        ["naBool"] = CheckJson<NaValue<bool>>,
        ["naInt32"] = CheckJson<NaValue<int>>,
        ["naInt32Text"] = static @case => @case.CheckText<NaValue<int>>(),
        ["naInt64"] = CheckJson<NaValue<long>>,
        ["naFloat64"] = CheckJson<NaValue<double>>,
        ["naDecimal"] = CheckJson<NaValue<decimal>>,
        ["naString"] = CheckJson<NaValue<string>>
    };

    private static readonly JsonSerializerOptions s_reflected = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    private static readonly JsonSerializerOptions s_sourceGenerated = new(s_reflected)
    {
        TypeInfoResolver = CoreCasesJsonContext.Default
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
        @case.CheckJson<T>(s_reflected);
        @case.CheckJson<T>(s_sourceGenerated);
    }
}

[JsonSerializable(typeof(Trilean))]
[JsonSerializable(typeof(NaValue<bool>))]
[JsonSerializable(typeof(NaValue<int>))]
[JsonSerializable(typeof(NaValue<long>))]
[JsonSerializable(typeof(NaValue<double>))]
[JsonSerializable(typeof(NaValue<decimal>))]
[JsonSerializable(typeof(NaValue<string>))]
internal sealed partial class CoreCasesJsonContext : JsonSerializerContext;
