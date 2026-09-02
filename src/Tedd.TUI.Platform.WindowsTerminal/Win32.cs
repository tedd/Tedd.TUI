using System;
using System.Runtime.InteropServices;

namespace Tedd.TUI.Platform.WindowsTerminal;

/// <summary>
/// Minimal kernel32 P/Invoke surface used by <see cref="WindowsTerminalPlatform"/> to
/// enable VT mode on the console handles. Mirrors the constants in
/// <c>Tedd.TUI.Platform.Console.NativeMethods</c> but kept here so this assembly is
/// self-contained for reflection-loading via <c>PlatformLoader</c>.
/// </summary>
internal static class Win32
{
    private const string Kernel32 = "kernel32.dll";

    public const int STD_INPUT_HANDLE = -10;
    public const int STD_OUTPUT_HANDLE = -11;

    public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

    public const uint ENABLE_PROCESSED_INPUT = 0x0001;
    public const uint ENABLE_LINE_INPUT = 0x0002;
    public const uint ENABLE_ECHO_INPUT = 0x0004;
    public const uint ENABLE_QUICK_EDIT_MODE = 0x0040;
    public const uint ENABLE_EXTENDED_FLAGS = 0x0080;
    public const uint ENABLE_VIRTUAL_TERMINAL_INPUT = 0x0200;

    public const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;
    public const uint DISABLE_NEWLINE_AUTO_RETURN = 0x0008;

    public const ushort KEY_EVENT = 0x0001;

    public const uint WAIT_OBJECT_0 = 0x00000000;

    [DllImport(Kernel32, SetLastError = true)]
    public static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool ReadConsoleInput(IntPtr hConsoleInput, [Out] INPUT_RECORD[] lpBuffer, uint nLength,
        out uint lpNumberOfEventsRead);

    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool WriteConsoleInput(IntPtr hConsoleInput, INPUT_RECORD[] lpBuffer, uint nLength,
        out uint lpNumberOfEventsWritten);

    /// <summary>
    /// Native <c>INPUT_RECORD</c>. Only the key event is decoded here; the other union
    /// members are declared so the struct keeps its native size, because records this
    /// assembly doesn't understand are written back to the input buffer verbatim.
    /// </summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct INPUT_RECORD
    {
        [FieldOffset(0)] public ushort EventType;
        [FieldOffset(4)] public KEY_EVENT_RECORD KeyEvent;
        [FieldOffset(4)] public MOUSE_EVENT_RECORD MouseEvent;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEY_EVENT_RECORD
    {
        public int bKeyDown; // BOOL is 4 bytes in Win32.
        public ushort wRepeatCount;
        public ushort wVirtualKeyCode;
        public ushort wVirtualScanCode;
        public ushort UnicodeChar;
        public uint dwControlKeyState;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSE_EVENT_RECORD
    {
        public int dwMousePosition;
        public uint dwButtonState;
        public uint dwControlKeyState;
        public uint dwEventFlags;
    }
}
