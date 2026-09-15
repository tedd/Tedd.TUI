// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>
/// Redirects <c>System.Console.Out</c> into a string for the lifetime of the instance and
/// restores the original writer on dispose. <c>Console.Out</c> is process-global, so tests
/// using this must be serialized (see the ConsoleOut collections in the platform test projects).
/// </summary>
internal sealed class ConsoleOutCapture : IDisposable
{
    private readonly TextWriter _original;
    private readonly StringWriter _writer = new();

    public ConsoleOutCapture()
    {
        _original = System.Console.Out;
        System.Console.SetOut(_writer);
    }

    /// <summary>Everything written to <c>Console.Out</c> since construction or the last <see cref="Clear"/>.</summary>
    public string Text => _writer.ToString();

    public void Clear() => _writer.GetStringBuilder().Clear();

    public void Dispose() => System.Console.SetOut(_original);
}
