// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>A fact that runs on Windows only and is reported as skipped elsewhere.</summary>
public sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Exercises Windows-only behaviour.";
    }
}

/// <summary>A fact that runs on every OS except Windows and is reported as skipped there.</summary>
public sealed class NonWindowsOnlyFactAttribute : FactAttribute
{
    public NonWindowsOnlyFactAttribute()
    {
        if (OperatingSystem.IsWindows()) Skip = "Exercises the non-Windows code path.";
    }
}
