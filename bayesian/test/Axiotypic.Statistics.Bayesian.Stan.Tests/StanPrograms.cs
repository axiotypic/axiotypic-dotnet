// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Stan;

/// <summary>
/// Downloads the posteriors from posteriordb and compiles their Stan programs with BridgeStan. It keeps both in the directory
/// of BridgeStan, so only the first run has to do this. Without <see cref="Variable"/> it does nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515", Justification = "xUnit creates it for a public test class.")]
public sealed class StanPrograms : IAsyncLifetime
{
    public const string Variable = "AXIOTYPIC_BRIDGESTAN_TESTS_DIRECTORY";
    public const string SkipReason = $"Set {Variable} to the directory of BridgeStan {Version}.";

    private const string Version = "2.9.0";

    // The version of posteriordb that published_posteriors.py reads.
    private const string Commit = "91027f9cdd13b7e76283fec3f2898f59d4b83ec4";

    // Each compiler can need more than 1 GB of memory.
    private const int MostCompilers = 4;

    // Stan rejects a value above 1. The rest of the density is a standard normal one.
    internal const string Rejecting = "rejecting";
    private const string RejectingProgram = """
        parameters { real x; }
        model {
          if (x > 1) reject("x is ", x);
          x ~ normal(0, 1);
        }
        """;

    // A full path, because make runs in this directory and would read a relative path from there. The test host runs in the
    // directory of this assembly, so GetFullPath reads a relative path from there and not from the directory of the shell.
    private static readonly string? s_bridgeStan =
        Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } directory ? Path.GetFullPath(directory) : null;

    private readonly Dictionary<string, Source> _sources = [];

    public static bool IsAvailable => s_bridgeStan is not null;

    private static string Cache => Path.Combine(s_bridgeStan!, "axiotypic-tests", Commit);

    public async ValueTask InitializeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        if (!File.Exists(Path.Combine(s_bridgeStan!, "Makefile")))
        {
            throw new DirectoryNotFoundException(
                $"{Variable} names {s_bridgeStan}, which has no Makefile of BridgeStan. Use a full path.");
        }

        var token = TestContext.Current.CancellationToken;
        using (var client = new HttpClient
        {
            BaseAddress = new($"https://raw.githubusercontent.com/stan-dev/posteriordb/{Commit}/posterior_database/"),
        })
        {
            await Parallel.ForEachAsync(StanPosteriors.All, token, async (posterior, token) =>
            {
                var source = await ReadAsync(client, posterior.Name, token);
                lock (_sources)
                {
                    _sources.Add(posterior.Name, source);
                }
            });
        }

        // The threshold depends on this number.
        Assert.Equal(StanPosteriors.Comparisons, _sources.Values.Sum(source => 2 * source.Reference.Parameters.Count));

        var rejecting = ProgramPath(Rejecting);
        // The cache can hold an older version of this program. Write it only when it differs, because make compiles a program
        // that is newer than its library.
        if (!File.Exists(rejecting) || await File.ReadAllTextAsync(rejecting, token) != RejectingProgram)
        {
            await WriteAsync(rejecting, Encoding.UTF8.GetBytes(RejectingProgram), token);
        }

        await CompileAsync([.. _sources.Values.Select(source => source.Program).Append(Rejecting).Distinct()], token);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>The published averages of a posterior.</summary>
    internal PosteriorReference Reference(string posterior) => _sources[posterior].Reference;

    /// <summary>Loads the program and the data of a posterior.</summary>
    internal StanModel Load(string posterior) => Load(_sources[posterior].Program, _sources[posterior].Data);

    /// <summary>Loads a program with data in Stan's JSON format. The fixture must have compiled it.</summary>
    internal static StanModel Load(string program, string data)
    {
        var model = new StanModel(LibraryPath(program), data);
        // All models in a process need the same setting for threads.
        Assert.Contains($"BridgeStan version: {Version}\n", model.Information, StringComparison.Ordinal);
        Assert.Contains("STAN_THREADS=true\n", model.Information, StringComparison.Ordinal);
        return model;
    }

    private static string ProgramPath(string program) => Path.Combine(Cache, "models", "stan", $"{program}.stan");

    private static string LibraryPath(string program) => Path.Combine(Cache, "models", "stan", $"{program}_model.so");

    private static async Task CompileAsync(IReadOnlyList<string> programs, CancellationToken token)
    {
        // make skips a library that is newer than its program. With --keep-going, the output names every program that does
        // not compile. The library of an earlier run can still be there, so any failure stops all the tests.
        var start = new ProcessStartInfo("make",
        [
            "--keep-going", $"--jobs={Math.Min(Environment.ProcessorCount, MostCompilers)}", "STAN_THREADS=true",
            .. programs.Select(LibraryPath),
        ])
        {
            WorkingDirectory = s_bridgeStan,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var make = Process.Start(start)!;
        try
        {
            var output = make.StandardOutput.ReadToEndAsync(token);
            var errors = make.StandardError.ReadToEndAsync(token);
            await make.WaitForExitAsync(token);
            var text = await errors + await output;
            Assert.True(make.ExitCode == 0, $"make failed with exit code {make.ExitCode}.\n{text}");
        }
        catch (OperationCanceledException)
        {
            make.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static async Task<Source> ReadAsync(HttpClient client, string posterior, CancellationToken token)
    {
        using var entry = JsonDocument.Parse(await FetchAsync(client, $"posteriors/{posterior}.json", token));
        var program = entry.RootElement.GetProperty("model_name").GetString()!;
        // The entry can point to the reference of an equivalent posterior.
        var reference = entry.RootElement.GetProperty("reference_posterior_name").GetString()!;
        const string Summaries = "reference_posteriors/summary_statistics";
        using var means = JsonDocument.Parse(
            await FetchAsync(client, $"{Summaries}/mean_value/mean_value/{reference}.json", token));
        using var squares = JsonDocument.Parse(
            await FetchAsync(client, $"{Summaries}/mean_squared_value/mean_squared_value/{reference}.json", token));
        await FetchAsync(client, $"models/stan/{program}.stan", token);
        var zip = await FetchAsync(client,
            $"data/data/{entry.RootElement.GetProperty("data_name").GetString()}.json.zip", token);
        await using var archive = new ZipArchive(new MemoryStream(zip));
        using var data = new StreamReader(await Assert.Single(archive.Entries).OpenAsync(token));

        var parameters = Values(means, "names", value => value.GetString()!);
        Assert.Equal(parameters, Values(squares, "names", value => value.GetString()!));
        // The file for dogs-dogs_hierarchical holds mean squares under the name of the means.
        var square = squares.RootElement.TryGetProperty("mean_squared_value", out _) ? "mean_squared_value" : "mean_value";
        return new(program, await data.ReadToEndAsync(token), new(posterior, parameters,
            Values(means, "mean_value", value => value.GetDouble()), Values(means, "mcse_mean", value => value.GetDouble()),
            Values(squares, square, value => value.GetDouble()), Values(squares, "mcse_mean", value => value.GetDouble())));
    }

    // A file about a single parameter holds the value itself instead of a list.
    private static T[] Values<T>(JsonDocument file, string name, Func<JsonElement, T> read)
    {
        var value = file.RootElement.GetProperty(name);
        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray().Select(read)] : [read(value)];
    }

    private static async Task<byte[]> FetchAsync(HttpClient client, string path, CancellationToken token)
    {
        var file = Path.Combine(Cache, path);
        if (File.Exists(file))
        {
            return await File.ReadAllBytesAsync(file, token);
        }

        var content = await client.GetByteArrayAsync(new Uri(path, UriKind.Relative), token);
        await WriteAsync(file, content, token);
        return content;
    }

    // Posteriors share programs and data, so two of them can write one file. A move replaces it in one step, and a run that
    // stops early leaves no partial file.
    private static async Task WriteAsync(string file, byte[] content, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var part = $"{file}.{Guid.NewGuid():N}";
        await File.WriteAllBytesAsync(part, content, token);
        File.Move(part, file, overwrite: true);
    }

    private sealed record Source(string Program, string Data, PosteriorReference Reference);
}
