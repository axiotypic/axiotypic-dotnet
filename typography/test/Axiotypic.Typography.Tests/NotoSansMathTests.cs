// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Typography.Tests;

public class NotoSansMathTests
{
    [Fact]
    public void TheEmbeddedFontHasItsRecordedHash()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(PathOf("Fonts", "fonts.json")));
        var recorded = document.RootElement.GetProperty("fonts").EnumerateArray()
            .Single(font => font.GetProperty("file").GetString() == "NotoSansMath-Regular.ttf");
        using var stream = typeof(NotoSansMath).Assembly.GetManifestResourceStream("NotoSansMath-Regular.ttf")!;

        Assert.Equal(recorded.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(stream)));
    }

    [Fact]
    public void RegularHasTheMathematicalSymbolsThatDejaVuSansLacks()
    {
        var face = NotoSansMath.Regular;

        Assert.Equal(5014, face.GlyphCount);
        Assert.All("𝒩𝑥⦀⨝".EnumerateRunes(), symbol =>
        {
            Assert.NotEqual(0, face.GetGlyphId(symbol.Value));
            Assert.Equal(0, DejaVuSans.Regular.GetGlyphId(symbol.Value));
        });
    }

    [Fact]
    public void ItCompletesALabelInDejaVuSans()
    {
        const string text = "β̂ ∼ 𝒩(μ, σ²)";
        var style = new TextStyle(DejaVuSans.Regular, 12) { FallbackFaces = [NotoSansMath.Regular] };

        var line = TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken);

        var symbol = Assert.Single(line.Runs, run => run.Face == NotoSansMath.Regular);
        var range = Assert.Single(symbol.TextRanges);
        Assert.Equal("𝒩", text.Substring(range.Start, range.Length));
        Assert.All(line.Runs.Where(run => run != symbol), run => Assert.Same(DejaVuSans.Regular, run.Face));
    }

    /// <summary>A program that only references the library must not pay for the font.</summary>
    [Fact]
    public void TheFirstUseLoadsTheFont()
    {
        var type = LoadAgain();

        var start = GC.GetAllocatedBytesForCurrentThread();
        RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        var beforeUse = GC.GetAllocatedBytesForCurrentThread();
        _ = Regular(type);
        var afterUse = GC.GetAllocatedBytesForCurrentThread();

        // The font has 657,440 bytes.
        Assert.InRange(beforeUse - start, 0, 100_000);
        Assert.True(afterUse - beforeUse > 657_440);
    }

    [Fact]
    public async Task ThreadsThatAskAtOnceGetTheSameInstance()
    {
        const int threads = 8;
        var type = LoadAgain();
        using var barrier = new Barrier(threads);
        var faces = await Task.WhenAll(Enumerable.Range(0, threads).Select(_ => Task.Factory.StartNew(
            () =>
            {
                barrier.SignalAndWait(TestContext.Current.CancellationToken);
                return Regular(type);
            },
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)));

        Assert.All(faces, face => Assert.Same(faces[0], face));
        Assert.Same(faces[0], Regular(type));
    }

    /// <summary>One try can miss a race.</summary>
    [Fact]
    [Trait("Tier", "Slow")]
    public async Task ThreadsThatAskAtOnceGetTheSameInstanceEveryTime()
    {
        for (var i = 0; i < 20; i++)
        {
            await ThreadsThatAskAtOnceGetTheSameInstance();
        }
    }

    [Fact]
    public void TheLicenseFileHoldsBothLicensesUnchanged()
    {
        var license = File.ReadAllText(PathOf("Licenses", "NotoSansMath.txt"));

        Assert.Contains(File.ReadAllText(PathOf("Licenses", "MIT.txt")), license, StringComparison.Ordinal);
        Assert.EndsWith(File.ReadAllText(PathOf("Fonts", "LICENSE-NotoSansMath.txt")), license, StringComparison.Ordinal);
    }

    /// <summary>Loads another copy of the library, in which nothing has used the font yet.</summary>
    private static Type LoadAgain()
    {
        var library = typeof(NotoSansMath).Assembly.Location;
        return new AssemblyLoadContext(name: null, isCollectible: true)
            .LoadFromAssemblyPath(library)
            .GetType(typeof(NotoSansMath).FullName!, throwOnError: true)!;
    }

    private static FontFace Regular(Type type)
    {
        return (FontFace)type.GetProperty(nameof(NotoSansMath.Regular), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
    }

    private static string PathOf(string directory, string file)
    {
        return Path.Combine(AppContext.BaseDirectory, directory, file);
    }
}
