// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The version of the library and the system that made a <see cref="RunRecord"/>. It never changes.</summary>
/// <remarks>
/// The same calculation can give other last digits with another version or on another system. These facts help to explain such
/// a difference. <see cref="Current"/> does not request computer names, user names or paths. A file can supply its own text.
/// </remarks>
public sealed class RunEnvironment
{
    internal RunEnvironment(string? libraryVersion, string? runtime, string? operatingSystem, string? architecture, int vectorBits)
    {
        LibraryVersion = Show(libraryVersion);
        Runtime = Show(runtime);
        OperatingSystem = Show(operatingSystem);
        Architecture = Show(architecture);
        VectorBits = vectorBits;

        // The text can come from a file or from the settings of a system, and a program can print it.
        static string Show(string? text) => string.IsNullOrWhiteSpace(text) ? "unknown" : PlanText.ForRecord(text);
    }

    /// <summary>Gets the facts about this process.</summary>
    public static RunEnvironment Current { get; } = new(
        typeof(RunEnvironment).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
        RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(),
        Vector512.IsHardwareAccelerated ? 512 : Vector256.IsHardwareAccelerated ? 256 : Vector128.IsHardwareAccelerated ? 128 : 0);

    /// <summary>Gets the version of Axiotypic.Statistics.Modeling, such as <c>0.25.0</c>.</summary>
    /// <remarks>
    /// A plus sign and the commit follow if the build knew it. Every Axiotypic package has the same version in one release. A
    /// method can also use code from elsewhere, so give the version of that in <see cref="MethodOutcome.Details"/>.
    /// </remarks>
    public string LibraryVersion { get; }

    /// <summary>Gets the name and version of .NET, such as <c>.NET 11.0.1</c>.</summary>
    public string Runtime { get; }

    /// <summary>Gets the operating system in its own words, such as <c>Ubuntu 24.04.5 LTS</c>.</summary>
    public string OperatingSystem { get; }

    /// <summary>Gets the kind of processor that the process ran as, such as <c>x64</c> or <c>arm64</c>.</summary>
    public string Architecture { get; }

    /// <summary>Gets the widest vector in bits that .NET reports as hardware accelerated, or 0 if none is available.</summary>
    /// <remarks>
    /// A vector holds several numbers, and the processor works on them together. A sum with wider vectors adds its numbers in
    /// another order, and can then have other last digits. Two computers with the same system can therefore differ.
    /// </remarks>
    public int VectorBits { get; }

    internal bool IsSameAs(RunEnvironment other) =>
        (LibraryVersion, Runtime, OperatingSystem, Architecture, VectorBits) ==
        (other.LibraryVersion, other.Runtime, other.OperatingSystem, other.Architecture, other.VectorBits);

    /// <summary>Lists the facts on one line, in English and in the same form in every culture.</summary>
    public override string ToString() => PlanText.Escape(string.Create(CultureInfo.InvariantCulture,
        $"Axiotypic {LibraryVersion}, {Runtime}, {OperatingSystem}, {Architecture}, {(VectorBits == 0 ? "no" : $"{VectorBits}-bit")} vectors"));
}
