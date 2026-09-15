using System.Runtime.InteropServices;

namespace Tedd.TUI.Platform.WinUI.Tests.TestInfrastructure;

/// <summary>
/// Minimal synchronous access to the Win32 clipboard (CF_UNICODETEXT). Used to snapshot,
/// verify and restore the system clipboard around the one test that lets
/// <see cref="WinUIClipboard"/> write to it, so running the suite never leaves the
/// developer's clipboard changed. The WinRT read path is async-only and would have to be
/// pumped on the STA thread, which is why the classic API is used for observation.
/// </summary>
internal static class Win32Clipboard
{
    private const uint CF_UNICODETEXT = 13;
    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr GetClipboardData(uint uFormat);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] private static extern int CountClipboardFormats();
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr hMem);

    public enum ContentKind { Empty, Text, Other }

    public readonly record struct Snapshot(ContentKind Kind, string? Text);

    /// <summary>What the clipboard holds right now; <see cref="ContentKind.Other"/> cannot be restored by this helper.</summary>
    public static Snapshot Take()
    {
        using var _ = Open();
        if (IsClipboardFormatAvailable(CF_UNICODETEXT))
            return new Snapshot(ContentKind.Text, ReadTextLocked());
        return new Snapshot(CountClipboardFormats() == 0 ? ContentKind.Empty : ContentKind.Other, null);
    }

    public static string? ReadText()
    {
        using var _ = Open();
        return IsClipboardFormatAvailable(CF_UNICODETEXT) ? ReadTextLocked() : null;
    }

    public static void Restore(Snapshot snapshot)
    {
        if (snapshot.Kind == ContentKind.Text)
            WriteText(snapshot.Text ?? string.Empty);
        else
            Clear();
    }

    public static void WriteText(string text)
    {
        using var _ = Open();
        if (!EmptyClipboard())
            throw new InvalidOperationException("EmptyClipboard failed: " + Marshal.GetLastWin32Error());

        int bytes = (text.Length + 1) * sizeof(char);
        IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes);
        if (hMem == IntPtr.Zero)
            throw new OutOfMemoryException("GlobalAlloc failed");

        IntPtr p = GlobalLock(hMem);
        try
        {
            Marshal.Copy(text.ToCharArray(), 0, p, text.Length);
            Marshal.WriteInt16(p, text.Length * sizeof(char), 0);
        }
        finally
        {
            GlobalUnlock(hMem);
        }

        if (SetClipboardData(CF_UNICODETEXT, hMem) == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            GlobalFree(hMem);
            throw new InvalidOperationException("SetClipboardData failed: " + error);
        }
        // On success the system owns hMem.
    }

    public static void Clear()
    {
        using var _ = Open();
        EmptyClipboard();
    }

    private static string? ReadTextLocked()
    {
        IntPtr hMem = GetClipboardData(CF_UNICODETEXT);
        if (hMem == IntPtr.Zero)
            return null;
        IntPtr p = GlobalLock(hMem);
        if (p == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUni(p);
        }
        finally
        {
            GlobalUnlock(hMem);
        }
    }

    private static OpenScope Open()
    {
        // Another process may hold the clipboard for a moment; retry without sleeping.
        for (int attempt = 0; attempt < 200; attempt++)
        {
            if (OpenClipboard(IntPtr.Zero))
                return new OpenScope();
            Thread.Yield();
        }
        throw new InvalidOperationException("OpenClipboard failed: " + Marshal.GetLastWin32Error());
    }

    private readonly struct OpenScope : IDisposable
    {
        public void Dispose() => CloseClipboard();
    }
}
