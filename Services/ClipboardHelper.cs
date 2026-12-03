using System.Runtime.InteropServices;
using System.Text;

namespace UM010AUsbResetTool.Services;

/// <summary>
/// Reliable Clipboard helper for WinForms that avoids CLIPBRD_E_CANT_OPEN crashes
/// (common when Clipboard History, RDP, or elevated UAC processes contend for clipboard).
/// </summary>
public static class ClipboardHelper
{
    private const uint CF_UNICODETEXT = 13;
    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    public static bool TrySetText(string text, IntPtr ownerHwnd, out string? errorMessage)
    {
        errorMessage = null;
        if (string.IsNullOrEmpty(text))
        {
            errorMessage = "Nội dung copy bị trống.";
            return false;
        }

        // Strategy 1: WinForms Clipboard with built-in retry
        try
        {
            Clipboard.SetDataObject(text, copy: true, retryTimes: 10, retryDelay: 40);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }

        // Strategy 2: Direct Win32 OpenClipboard + CF_UNICODETEXT with retry
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (OpenClipboard(ownerHwnd))
            {
                try
                {
                    EmptyClipboard();
                    byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
                    IntPtr hGlobal = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
                    if (hGlobal == IntPtr.Zero)
                        return false;

                    IntPtr locked = GlobalLock(hGlobal);
                    if (locked == IntPtr.Zero)
                    {
                        GlobalFree(hGlobal);
                        return false;
                    }

                    try
                    {
                        Marshal.Copy(bytes, 0, locked, bytes.Length);
                    }
                    finally
                    {
                        GlobalUnlock(hGlobal);
                    }

                    if (SetClipboardData(CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
                    {
                        GlobalFree(hGlobal);
                        return false;
                    }

                    // OS now owns hGlobal
                    errorMessage = null;
                    return true;
                }
                finally
                {
                    CloseClipboard();
                }
            }
            Thread.Sleep(40);
        }

        return false;
    }
}
