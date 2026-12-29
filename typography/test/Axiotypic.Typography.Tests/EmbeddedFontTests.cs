// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Axiotypic.Testing;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Typography.Tests;

public class EmbeddedFontTests
{
    [Theory]
    [InlineData(typeof(DejaVuSans), "DejaVuSans.ttf")]
    [InlineData(typeof(NotoSansMath), "NotoSansMath-Regular.ttf")]
    public void TheEmbeddedFontHasItsRecordedHash(Type font, string file)
    {
        ArgumentNullException.ThrowIfNull(font);
        using var document = JsonDocument.Parse(File.ReadAllBytes(PathOf("Fonts", "fonts.json")));
        var recorded = document.RootElement.GetProperty("fonts").EnumerateArray()
            .Single(entry => entry.GetProperty("file").GetString() == file);
        using var stream = font.Assembly.GetManifestResourceStream(file)!;

        Assert.Equal(recorded.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(stream)));
    }

    [Fact]
    public void DejaVuSansHasTheCharactersOfAScientificLabel()
    {
        var face = DejaVuSans.Regular;

        Assert.Equal(6241, face.GlyphCount);
        Assert.All("μ ± 2σ −12.5 °C", character => Assert.NotEqual(0, face.GetGlyphId(character)));
    }

    [Fact]
    public void NotoSansMathHasTheMathematicalSymbolsThatDejaVuSansLacks()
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
    public void NotoSansMathCompletesALabelInDejaVuSans()
    {
        const string text = "β̂ ∼ 𝒩(μ, σ²)";
        var style = new TextStyle(DejaVuSans.Regular, 12) { FallbackFaces = [NotoSansMath.Regular] };

        var line = TextLayout.SingleLine(text, style, TestContext.Current.CancellationToken);

        var symbol = Assert.Single(line.Runs, run => run.Face == NotoSansMath.Regular);
        var range = Assert.Single(symbol.TextRanges);
        Assert.Equal("𝒩", text.Substring(range.Start, range.Length));
        Assert.All(line.Runs.Where(run => run != symbol), run => Assert.Same(DejaVuSans.Regular, run.Face));
    }

    [Theory]
    [InlineData(typeof(DejaVuSans), 756_072)]
    [InlineData(typeof(NotoSansMath), 657_440)]
    public void TheFirstUseLoadsTheFont(Type font, int fileSize)
    {
        ArgumentNullException.ThrowIfNull(font);
        using var copy = new FreshFont(font);
        var start = AllocationCounter.Start();
        RuntimeHelpers.RunClassConstructor(copy.Type.TypeHandle);
        var beforeUse = GC.GetAllocatedBytesForCurrentThread();
        _ = copy.Regular;
        var afterUse = GC.GetAllocatedBytesForCurrentThread();

        Assert.InRange(beforeUse - start, 0, 100_000);
        Assert.True(afterUse - beforeUse > fileSize);
    }

    [Theory]
    [InlineData(typeof(DejaVuSans))]
    [InlineData(typeof(NotoSansMath))]
    public async Task ThreadsThatAskAtOnceGetTheSameInstance(Type font)
    {
        ArgumentNullException.ThrowIfNull(font);
        const int threads = 8;
        using var copy = new FreshFont(font);
        using var barrier = new Barrier(threads);
        var faces = await Task.WhenAll(Enumerable.Range(0, threads).Select(_ => Task.Factory.StartNew(
            () =>
            {
                barrier.SignalAndWait(TestContext.Current.CancellationToken);
                return copy.Regular;
            },
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)));

        Assert.All(faces, face => Assert.Same(faces[0], face));
        Assert.Same(faces[0], copy.Regular);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(typeof(DejaVuSans))]
    [InlineData(typeof(NotoSansMath))]
    public async Task ThreadsThatAskAtOnceGetTheSameInstanceEveryTime(Type font)
    {
        for (var i = 0; i < 20; i++)
        {
            await ThreadsThatAskAtOnceGetTheSameInstance(font);
        }
    }

    [Theory]
    [InlineData("DejaVuSans.txt", "LICENSE-DejaVu.txt")]
    [InlineData("NotoSansMath.txt", "LICENSE-NotoSansMath.txt")]
    public void TheLicenseFileHoldsBothLicensesUnchanged(string package, string font)
    {
        var license = File.ReadAllText(PathOf("Licenses", package));

        Assert.Contains(File.ReadAllText(PathOf("Licenses", "MIT.txt")), license, StringComparison.Ordinal);
        Assert.EndsWith(File.ReadAllText(PathOf("Fonts", font)), license, StringComparison.Ordinal);
    }

    // Each copy has a fresh static initializer even if another test has used the same face.
    private sealed class FreshFont : IDisposable
    {
        private readonly AssemblyLoadContext _context = new(name: null, isCollectible: true);

        public FreshFont(Type font)
        {
            Type = _context.LoadFromAssemblyPath(font.Assembly.Location).GetType(font.FullName!, throwOnError: true)!;
        }

        public Type Type { get; }

        public FontFace Regular =>
            (FontFace)Type.GetProperty(nameof(DejaVuSans.Regular), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

        public void Dispose() => _context.Unload();
    }

    private static string PathOf(string directory, string file) => Path.Combine(AppContext.BaseDirectory, directory, file);
}
