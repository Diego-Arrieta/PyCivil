using System.Runtime.InteropServices;
using System.Text;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Minimal Win32 helpers for flashing the Civil 3D taskbar button during user approval prompts
/// and detecting modal dialogs blocking the main thread.
/// </summary>
internal static class AgentUser32
{
    private const uint FlashwTRAY = 0x2;
    private const uint FlashwTimerNoFg = 0xC;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Hwnd;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder buffer, int maxCount);

    public static void FlashWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        try
        {
            var info = new FlashInfo
            {
                Size = (uint)Marshal.SizeOf<FlashInfo>(),
                Hwnd = hwnd,
                Flags = FlashwTRAY | FlashwTimerNoFg,
                Count = 5,
                Timeout = 0,
            };
            _ = FlashWindowEx(ref info);
        }
        catch
        {
            // Best-effort taskbar notification.
        }
    }

    public static bool IsModalDialogOpen(IntPtr mainWindowHandle)
    {
        if (mainWindowHandle == IntPtr.Zero)
            return false;

        try
        {
            return !IsWindowEnabled(mainWindowHandle);
        }
        catch
        {
            return false;
        }
    }

    public static IReadOnlyList<string> GetOpenWindowTitles(IntPtr mainWindowHandle)
    {
        var titles = new List<string>();
        if (mainWindowHandle == IntPtr.Zero)
            return titles;

        try
        {
            uint threadId = GetWindowThreadProcessId(mainWindowHandle, out _);
            if (threadId == 0)
                return titles;

            EnumThreadWindows(threadId, (hwnd, _) =>
            {
                if (hwnd == mainWindowHandle || !IsWindowVisible(hwnd))
                    return true;

                var sb = new StringBuilder(256);
                if (GetWindowText(hwnd, sb, sb.Capacity) > 0)
                {
                    string title = sb.ToString().Trim();
                    if (title.Length > 0 && !titles.Contains(title, StringComparer.Ordinal))
                        titles.Add(title);
                }
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            // Best-effort window enumeration.
        }

        return titles;
    }
}
