// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Axiotypic.Engineering;

/// <summary>A form in which to publish and run a consumer.</summary>
/// <param name="Name">The name to show for it.</param>
/// <param name="Options">The MSBuild options that make this form.</param>
/// <param name="Run">
/// Runs a consumer, given the checkout, the directory of its published files, its name and how long it can run.
/// </param>
internal sealed record PublishedForm(
    string Name, string[] Options, Func<Checkout, string, string, TimeSpan, ProcessTextOutput> Run);

/// <summary>A check that a consumer prints the same in each of some forms.</summary>
/// <param name="Setting">The contract setting that lists the consumers to check.</param>
/// <param name="Consumers">Reads that setting.</param>
/// <param name="Forms">
/// The forms, in the order to publish them. The first is the ordinary one, which prints what the others must print.
/// </param>
internal sealed record FormCheck(
    string Setting, Func<ContractSettings, IReadOnlyList<string>> Consumers, IReadOnlyList<PublishedForm> Forms)
{
    /// <summary>The name of the ordinary form.</summary>
    public const string Ordinary = "Ordinary";

    private static readonly string s_platform = $"-p:RuntimeIdentifier={RuntimeInformation.RuntimeIdentifier}";

    private static readonly PublishedForm s_ordinary =
        new(Ordinary, [s_platform, "-p:PublishTrimmed=false", "-p:PublishAot=false"], RunProgram);

    /// <summary>
    /// Compares with trimmed and Native AOT programs. All three forms are for this platform and include the same runtime, so
    /// that only the trimmer and the compiler can make a difference.
    /// </summary>
    public static FormCheck Trimming { get; } = new(
        "trimmedConsumers",
        settings => settings.TrimmedConsumers,
        [
            s_ordinary,
            new("Trimmed", [s_platform, "-p:PublishTrimmed=true", "-p:PublishAot=false"], RunProgram),
            new("Native AOT", [s_platform, "-p:PublishTrimmed=true", "-p:PublishAot=true"], RunProgram),
        ]);

    /// <summary>
    /// Compares with a trimmed program for the browser. PackageConsumer.props reads IsBrowserConsumer.
    /// </summary>
    /// <remarks>
    /// UseMonoRuntime selects the CoreCLR runtime, because .NET 12 removes the default of the .NET 11 SDK, Mono.
    /// WasmBuildNative keeps the runtime that the SDK supplies. If the wasm-tools workload is installed, the SDK would
    /// build another one. UseSystemResourceKeys keeps the text of .NET's own messages, as the other forms do. The browser
    /// SDK would replace it with short keys.
    /// </remarks>
    public static FormCheck Browser { get; } = new(
        "browserConsumers",
        settings => settings.BrowserConsumers,
        [
            s_ordinary,
            new(
                "Browser",
                [
                    "-p:IsBrowserConsumer=true",
                    "-p:RuntimeIdentifier=browser-wasm",
                    "-p:UseMonoRuntime=false",
                    "-p:WasmBuildNative=false",
                    "-p:UseSystemResourceKeys=false",
                    "-p:PublishTrimmed=true",
                    "-p:PublishAot=false",
                    "-p:CompressionEnabled=false",
                ],
                RunInNode),
        ]);

    /// <summary>Every check, in the order to run them.</summary>
    public static IReadOnlyList<FormCheck> All { get; } = [Trimming, Browser];

    private static ProcessTextOutput RunProgram(Checkout checkout, string output, string consumer, TimeSpan limit)
    {
        return Command.Capture(checkout.Root, limit, PackageConsumers.FindProgram(output, consumer));
    }

    private static ProcessTextOutput RunInNode(Checkout checkout, string output, string consumer, TimeSpan limit)
    {
        var script = checkout.PathTo("eng", "packages", "RunBrowserConsumer.mjs");
        var runtime = new Uri(Path.Combine(output, "wwwroot", "_framework", "dotnet.js")).AbsoluteUri;
        try
        {
            return Command.Capture(checkout.Root, limit, "node", script, runtime);
        }
        catch (Win32Exception exception)
        {
            throw new CheckFailedException(
                $"Cannot run {consumer}. Install Node.js, which runs programs for the browser. {exception.Message}", exception);
        }
    }
}
