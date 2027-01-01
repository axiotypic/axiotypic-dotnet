// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace StudyDesigner.WinUI;

/// <summary>Puts text on the clipboard.</summary>
internal static class CopiedText
{
    /// <summary>Copies text, and the same text as HTML for programs that can show it.</summary>
    /// <returns>Whether it worked. Another program can have the clipboard open.</returns>
    public static bool TryCopy(string text, string? html = null)
    {
        var package = new DataPackage();
        package.SetText(text);
        if (html is not null)
        {
            package.SetHtmlFormat(HtmlFormatHelper.CreateHtmlFormat(html));
        }

        try
        {
            Clipboard.SetContent(package);

            // The text stays on the clipboard after the app has closed.
            Clipboard.Flush();
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }
}
