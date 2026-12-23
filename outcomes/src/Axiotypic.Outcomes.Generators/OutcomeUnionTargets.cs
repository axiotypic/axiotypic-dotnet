// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Generators;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Outcomes.Generators;

/// <summary>
/// The metadata names of the contract types the generator targets.
/// </summary>
/// <remarks>
/// A project retargets the generator by setting the MSBuild properties named below. The props file of the
/// <c>Axiotypic.Outcomes</c> package makes them visible to the compiler. The case bases default to
/// <c>SuccessfulOutcome</c> and <c>UnsuccessfulOutcome</c> in the contract's namespace. The generated property returns
/// the type of the contract's <c>AsOutcome</c> property.
/// </remarks>
internal readonly record struct OutcomeUnionTargets
{
    /// <summary>The MSBuild property naming the interface a union implements to opt in.</summary>
    public const string ContractProperty = "OutcomeUnionContract";

    /// <summary>The MSBuild property naming the base of the successful cases.</summary>
    public const string SuccessBaseProperty = "OutcomeUnionSuccessBase";

    /// <summary>The MSBuild property naming the base of the unsuccessful cases.</summary>
    public const string FailureBaseProperty = "OutcomeUnionFailureBase";

    private const string DefaultContract = "Axiotypic.Outcomes.IOutcomeUnion";

    public OutcomeUnionTargets(string contract, string? successBase = null, string? failureBase = null)
    {
        Contract = contract;
        var lastDot = contract.LastIndexOf('.');
        var ns = lastDot < 0 ? string.Empty : contract.Substring(0, lastDot + 1);
        SuccessBase = successBase ?? ns + "SuccessfulOutcome";
        FailureBase = failureBase ?? ns + "UnsuccessfulOutcome";
    }

    /// <summary>The metadata name of the interface a union implements to opt in.</summary>
    public string Contract { get; }

    /// <summary>The metadata name of the base of the successful cases.</summary>
    public string SuccessBase { get; }

    /// <summary>The metadata name of the base of the unsuccessful cases.</summary>
    public string FailureBase { get; }

    /// <summary>Reads the targets from the compilation's global analyzer options.</summary>
    public static OutcomeUnionTargets From(AnalyzerConfigOptions options)
    {
        return new OutcomeUnionTargets(
            BuildProperty.Read(options, ContractProperty) ?? DefaultContract,
            BuildProperty.Read(options, SuccessBaseProperty),
            BuildProperty.Read(options, FailureBaseProperty));
    }
}
