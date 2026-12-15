// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Internal.Performance;

internal static class StringExtensions
{
    public static string ToStringInterned(this object obj)
    {
        ArgumentNullException.ThrowIfNull(obj);

        var s = obj.ToString();

        if (s is null)
        {
            ThrowHelper.ThrowInvalidOperationException("ToString() returned null");
        }

        return string.IsInterned(s) ?? s;
    }

    public static string ToStringInterned<T>(this T value)
        where T : struct, IFormattable
    {
        var s = value.ToString(null, null);
        return string.IsInterned(s) ?? s;
    }

    public static string ToStringInterned(this string s)
    {
        return string.IsInterned(s) ?? s;
    }
}
