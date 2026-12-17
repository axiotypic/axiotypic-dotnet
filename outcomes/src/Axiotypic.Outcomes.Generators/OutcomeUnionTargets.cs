// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis.Diagnostics;

namespace Axiotypic.Outcomes.Generators;

/// <summary>
/// The metadata names of the contract types the generator targets.
/// </summary>
/// <remarks>
/// A host package retargets the generator by setting the MSBuild properties named below and listing each as a
/// <c>CompilerVisibleProperty</c>. The case bases default to <c>SuccessfulOutcome</c> and <c>UnsuccessfulOutcome</c>
/// in the contract's namespace. The generated property returns the type of the contract's <c>AsOutcome</c> property.
/// </remarks>
internal readonly struct OutcomeUnionTargets : IEquatable<OutcomeUnionTargets>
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
            Read(options, ContractProperty) ?? DefaultContract,
            Read(options, SuccessBaseProperty),
            Read(options, FailureBaseProperty));
    }

    private static string? Read(AnalyzerConfigOptions options, string property)
    {
        return options.TryGetValue("build_property." + property, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
    }

    public bool Equals(OutcomeUnionTargets other)
    {
        return string.Equals(Contract, other.Contract, StringComparison.Ordinal)
            && string.Equals(SuccessBase, other.SuccessBase, StringComparison.Ordinal)
            && string.Equals(FailureBase, other.FailureBase, StringComparison.Ordinal);
    }

    public override bool Equals(object? obj)
    {
        return obj is OutcomeUnionTargets other && Equals(other);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = StringComparer.Ordinal.GetHashCode(Contract ?? string.Empty);
            hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(SuccessBase ?? string.Empty);
            return (hash * 397) ^ StringComparer.Ordinal.GetHashCode(FailureBase ?? string.Empty);
        }
    }
}
