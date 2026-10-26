using System.Runtime.InteropServices;

namespace CostLive.Connector.Revit.UI;

/// <summary>
/// Writes text into Revit's status bar. The Revit API has no status bar call, so this sets the text of
/// the main window's Win32 status bar control. Best effort: failures are ignored. Revit's thread only.
/// </summary>
internal static class StatusBar
{
    public static void Set(IntPtr mainWindow, string text)
    {
        try
        {
            if (mainWindow == IntPtr.Zero) return;
            var bar = FindWindowEx(mainWindow, IntPtr.Zero, "msctls_statusbar32", null);
            if (bar != IntPtr.Zero) SetWindowText(bar, text);
        }
        catch
        {
            // Cosmetic only.
        }
    }

#pragma warning disable SYSLIB1054 // DllImport is fine for two trivial user32 calls.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string? windowTitle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowText(IntPtr hWnd, string text);
#pragma warning restore SYSLIB1054
}
