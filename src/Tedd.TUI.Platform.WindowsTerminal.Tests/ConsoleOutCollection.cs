namespace Tedd.TUI.Platform.WindowsTerminal.Tests;

/// <summary>
/// The platform renderer binds <c>System.Console.Out</c> when it is created, so tests that
/// capture the escape stream swap <c>Console.Out</c>. That is process-global state: every
/// such test joins this collection so none of them overlap.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleOutCollection
{
    public const string Name = "ConsoleOut";
}
