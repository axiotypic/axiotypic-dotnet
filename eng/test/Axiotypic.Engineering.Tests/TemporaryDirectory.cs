// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

/// <summary>A directory in this checkout's artifacts, deleted at the end of a test.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } =
        Directory.CreateDirectory(Source.PathTo("artifacts", "engineering-tests", System.IO.Path.GetRandomFileName())).FullName;

    /// <summary>The checkout that holds the tests.</summary>
    public static Checkout Source { get; } = Checkout.Find(AppContext.BaseDirectory);

    /// <summary>Writes a file, and its directory if there is none.</summary>
    public string Write(string path, string text)
    {
        var file = System.IO.Path.Combine(Path, path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    public void Dispose()
    {
        // Git marks its objects as read-only, and Windows does not delete such a file.
        foreach (var file in new DirectoryInfo(Path).EnumerateFiles("*", SearchOption.AllDirectories).Where(file => file.IsReadOnly))
        {
            file.IsReadOnly = false;
        }

        Directory.Delete(Path, recursive: true);
    }
}
