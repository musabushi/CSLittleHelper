using System.Runtime.InteropServices;

namespace CSLittleHelper;

/// <summary>
/// Clipboard access frequently fails while another process holds the clipboard.
/// Retry briefly instead of showing an unhandled exception dialog.
/// </summary>
internal static class ClipboardHelper
{
    public static bool TryCopy(string text)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(60);
            }
        }

        return false;
    }
}
