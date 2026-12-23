// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>A consumer that passed in every form.</summary>
/// <param name="Name">The consumer.</param>
/// <param name="Sizes">The size of its published files in bytes, in the order of <see cref="PublishedForms.Names"/>.</param>
internal sealed record PublishedConsumer(string Name, IReadOnlyList<long> Sizes);

/// <summary>
/// Publishes consumers as ordinary, trimmed and Native AOT programs, runs each one and compares what they print. All three
/// forms include the same runtime, so that only the trimmer and the compiler can make a difference.
/// </summary>
/// <param name="checkout">The checkout that holds the family.</param>
/// <param name="contract">The family's contract.</param>
/// <param name="work">The directory that holds the feed and NuGet.config for this run.</param>
/// <param name="fixtures">The directory of exchange files for the consumers to read, if the family has any.</param>
internal sealed partial class PublishedForms(Checkout checkout, PackageContract contract, string work, string? fixtures)
{
    /// <summary>
    /// A property on the command line wins over the same one in a project. For an F# project the SDK leaves the warning
    /// level at 0, which hides every trim warning. By default it also reduces the warnings of each package to one.
    /// </summary>
    private static readonly string[] s_options =
    [
        $"-p:RuntimeIdentifier={RuntimeInformation.RuntimeIdentifier}",
        "-p:SelfContained=true",
        "-p:TrimMode=full",
        "-p:ILLinkWarningLevel=9999",
        "-p:TrimmerSingleWarn=false",
        "-p:SuppressTrimAnalysisWarnings=false",
        "-p:SuppressAotAnalysisWarnings=false",
        "-p:TreatWarningsAsErrors=true",
        "-p:ILLinkTreatWarningsAsErrors=true",
        "-p:IlcTreatWarningsAsErrors=true",
        "-p:CopyOutputSymbolsToPublishDirectory=false",
    ];

    private static readonly (string Name, string[] Options)[] s_forms =
    [
        ("Ordinary", ["-p:PublishTrimmed=false", "-p:PublishAot=false"]),
        ("Trimmed", ["-p:PublishTrimmed=true", "-p:PublishAot=false"]),
        ("Native AOT", ["-p:PublishTrimmed=true", "-p:PublishAot=true"]),
    ];

    private readonly PackageConsumers _consumers = new(checkout, contract, work, fixtures);

    /// <summary>The forms, in the order to publish them. The first one prints what the others must print.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. s_forms.Select(form => form.Name)];

    /// <summary>Publishes and compares each of the family's trimmedConsumers.</summary>
    public IReadOnlyList<PublishedConsumer> Run()
    {
        return [.. contract.Settings.TrimmedConsumers.Order(StringComparer.Ordinal).Select(Run)];
    }

    /// <summary>Checks what one form of a consumer printed.</summary>
    /// <param name="consumer">The consumer.</param>
    /// <param name="form">The form that printed <paramref name="output"/>.</param>
    /// <param name="expected">What the ordinary form printed.</param>
    /// <param name="output">What this form printed.</param>
    public static void CheckOutput(string consumer, string form, string expected, string output)
    {
        // Two programs that print nothing agree on nothing.
        if (string.IsNullOrWhiteSpace(expected))
        {
            throw new CheckFailedException($"{consumer} must print its results, so that its forms can be compared.");
        }

        if (output != expected)
        {
            throw new CheckFailedException(
                $"{consumer} ({form}) printed:\n{output}\n{Names[0]} printed:\n{expected}");
        }
    }

    /// <summary>Checks that the trimmer missed no embedded resource except F# metadata.</summary>
    /// <remarks>PackageConsumer.props says why that metadata can be absent.</remarks>
    /// <param name="consumer">The consumer.</param>
    /// <param name="form">The form that gave the warnings.</param>
    /// <param name="warnings">The warnings of its build, one on each line.</param>
    public static void CheckWarnings(string consumer, string form, IEnumerable<string> warnings)
    {
        foreach (var warning in warnings)
        {
            if (warning.Contains("IL2040", StringComparison.Ordinal) && !FSharpMetadata().IsMatch(warning))
            {
                throw new CheckFailedException($"{consumer} ({form}) gave a trim warning: {warning.Trim()}");
            }
        }
    }

    /// <summary>Writes the sizes as a Markdown table.</summary>
    public static string Summarize(string family, IEnumerable<PublishedConsumer> consumers)
    {
        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"### Published sizes: {family}, {RuntimeInformation.RuntimeIdentifier}\n\n")
            .Append("Each size includes the .NET runtime and leaves out debug symbols.\n\n")
            .Append(CultureInfo.InvariantCulture, $"| Consumer | {string.Join(" | ", Names)} |\n")
            .Append(CultureInfo.InvariantCulture, $"| --- |{string.Concat(Names.Select(_ => " ---: |"))}\n");
        foreach (var consumer in consumers)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {consumer.Name} | {string.Join(" | ", consumer.Sizes.Select(Format))} |\n");
        }

        return text.ToString();
    }

    private PublishedConsumer Run(string consumer)
    {
        List<long> sizes = [];
        string? expected = null;
        foreach (var (form, options) in s_forms)
        {
            // The log keeps the warnings that do not stop the build. The console shows them too.
            var directory = Directory.CreateDirectory(Path.Combine(work, form)).FullName;
            var log = Path.Combine(directory, $"{consumer}.warnings.log");
            var output = _consumers.Publish(
                consumer, directory, [.. s_options, .. options, "-fl", $"-flp:LogFile={log};WarningsOnly;Encoding=UTF-8"]);
            CheckWarnings(consumer, form, File.ReadLines(log));
            var result = Command.Capture(checkout.Root, PackageConsumers.FindProgram(output, consumer));
            if (result.ExitStatus.ExitCode != 0)
            {
                throw new CheckFailedException(
                    $"{consumer} ({form}) failed with exit code {result.ExitStatus.ExitCode}. " +
                    $"{result.StandardOutput}{result.StandardError}");
            }

            expected ??= result.StandardOutput;
            CheckOutput(consumer, form, expected, result.StandardOutput);
            var size = new DirectoryInfo(output).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
            sizes.Add(size);
            Console.WriteLine($"Passed {consumer} ({form}, {Format(size)})");
        }

        Console.WriteLine(expected);
        return new(consumer, sizes);
    }

    // Such as 'FSharpSignatureInfo.FSharp.Core' to remove in assembly 'FSharp.Core'.
    [GeneratedRegex(@"'FSharp(Signature|Optimization)(Compressed)?(DataB?|Info)\.(?<name>[^']+)' to remove in assembly '\k<name>'")]
    private static partial Regex FSharpMetadata();

    private static string Format(long size)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{size / 1e6:F1} MB");
    }
}
