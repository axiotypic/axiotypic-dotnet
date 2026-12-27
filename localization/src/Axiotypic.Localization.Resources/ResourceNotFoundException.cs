// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Localization.Resources;

/// <summary>
/// The provider found no value for the key in the requested culture or its fallbacks.
/// </summary>
/// <remarks>
/// The message includes the resource key with control characters and line separators escaped.
/// </remarks>
public sealed class ResourceNotFoundException : Exception
{
    internal ResourceNotFoundException(string key) : base($"Resource with key '{EscapeKey(key)}' not found.")
    {
    }

    private static string EscapeKey(string key)
    {
        StringBuilder? escaped = null;
        var start = 0;
        for (var i = 0; i < key.Length; i++)
        {
            if (char.IsControl(key[i]) || key[i] is '\u2028' or '\u2029')
            {
                escaped ??= new StringBuilder();
                _ = escaped.Append(key, start, i - start).Append(CultureInfo.InvariantCulture, $"\\u{(int)key[i]:X4}");
                start = i + 1;
            }
        }

        return escaped is null ? key : escaped.Append(key, start, key.Length - start).ToString();
    }
}
