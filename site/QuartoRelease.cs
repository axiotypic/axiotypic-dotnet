// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Axiotypic.Engineering;

/// <summary>The release of Quarto that builds the site.</summary>
/// <remarks>
/// To change it, copy the version and the SHA-256 checksums from https://quarto.org/docs/download/_download.json.
/// </remarks>
internal static class QuartoRelease
{
    public const string Version = "1.11.10";

    /// <summary>Returns the path of the program, and downloads the release if it is not in the directory yet.</summary>
    public static string Install(string directory)
    {
        var runtime = GetPortable(RuntimeInformation.RuntimeIdentifier, OperatingSystem.IsLinux());
        var (platform, checksum) = GetArchive(runtime);

        // Two systems can share a checkout, so the name of the directory includes the platform.
        var target = Path.Combine(directory, $"quarto-{Version}-{platform.Split('.')[0]}");
        if (!Directory.Exists(target))
        {
            var address = new Uri(
                $"https://github.com/quarto-dev/quarto-cli/releases/download/v{Version}/quarto-{Version}-{platform}");
            Console.WriteLine($"Downloading {address}");
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            var archive = client.GetByteArrayAsync(address).GetAwaiter().GetResult();
            Verify(archive, checksum);

            // Move the files into place last, so that an interrupted run leaves nothing that looks complete. Each run has
            // a directory of its own, because two can start together.
            var temporary = Directory.CreateDirectory($"{target}.{Path.GetRandomFileName()}").FullName;
            try
            {
                Extract(archive, platform, temporary);
                Directory.Move(temporary, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                // Another run finished first.
            }
            finally
            {
                if (Directory.Exists(temporary))
                {
                    Directory.Delete(temporary, recursive: true);
                }
            }
        }

        var name = OperatingSystem.IsWindows() ? "quarto.exe" : "quarto";
        return Directory.EnumerateFiles(target, name, SearchOption.AllDirectories)
            .FirstOrDefault(static path => Path.GetFileName(Path.GetDirectoryName(path)) == "bin")
            ?? throw new InvalidDataException($"{target} has no program. Delete the directory and run this again.");
    }

    /// <summary>
    /// Returns the common name of a Linux platform, such as <c>linux-x64</c>. A runtime that a distribution built has a
    /// name of its own, such as <c>ubuntu.26.10-x64</c>.
    /// </summary>
    internal static string GetPortable(string runtime, bool isLinux)
    {
        ArgumentNullException.ThrowIfNull(runtime);

        // Quarto needs glibc, which Alpine and other musl systems do not have.
        var hasGlibc = !runtime.Contains("musl", StringComparison.Ordinal) && !runtime.StartsWith("alpine", StringComparison.Ordinal);
        return isLinux && hasGlibc ? $"linux{runtime[runtime.LastIndexOf('-', StringComparison.Ordinal)..]}" : runtime;
    }

    /// <summary>Returns the end of the file name of the archive for a platform, and its SHA-256 checksum.</summary>
    internal static (string Platform, string Checksum) GetArchive(string runtime)
    {
        // Quarto has one archive for both kinds of Mac, and none for Windows on Arm64, which can run the x64 program.
        return runtime switch
        {
            "linux-x64" => ("linux-amd64.tar.gz", "23e95cb200c729f2b3b73269da21cc6e01e8c267c072bb5a19c1977b87bf591c"),
            "linux-arm64" => ("linux-arm64.tar.gz", "aec481379d209d2f26278caabebf099cd5d54ee571fe49038fe5481a79b94e45"),
            "osx-x64" or "osx-arm64" => ("macos.tar.gz", "aa374b5a9ca579698932daa00e330bf53917f8043bf963685ce126b7d51fa86f"),
            "win-x64" or "win-arm64" => ("win.zip", "05675463bafefb53e0b7f8f1bf2ea52afe3231d77d966b5dc67bf9754ac4a1d8"),
            _ => throw new InvalidDataException($"There is no Quarto archive for {runtime}."),
        };
    }

    private static void Extract(byte[] archive, string platform, string directory)
    {
        using var stream = new MemoryStream(archive);
        if (platform.EndsWith(".zip", StringComparison.Ordinal))
        {
            ZipFile.ExtractToDirectory(stream, directory);
            return;
        }

        // TarFile cannot read the signatures in the archive for macOS, so use the program that every such system has.
        using var tar = Process.Start(
            new ProcessStartInfo("tar", ["-xzf", "-", "-C", directory]) { RedirectStandardInput = true, RedirectStandardError = true })!;
        var errors = tar.StandardError.ReadToEndAsync();
        stream.CopyTo(tar.StandardInput.BaseStream);
        tar.StandardInput.Close();
        tar.WaitForExit();
        if (tar.ExitCode != 0)
        {
            throw new InvalidDataException($"tar exited with code {tar.ExitCode}. {errors.GetAwaiter().GetResult()}");
        }
    }

    internal static void Verify(byte[] archive, string checksum)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(archive));
        if (actual != checksum)
        {
            throw new InvalidDataException($"The Quarto archive has the checksum {actual} instead of {checksum}.");
        }
    }
}
