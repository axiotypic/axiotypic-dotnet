// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Deletes temporary files if it can. One that is still open, or that a virus scanner holds, must neither fail work that
/// is done nor hide the error that ended it.
/// </summary>
internal static class TemporaryFiles
{
    public static bool TryDelete(FileSystemInfo item)
    {
        try
        {
            if (item is DirectoryInfo directory)
            {
                directory.Delete(recursive: true);
            }
            else
            {
                item.Delete();
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
