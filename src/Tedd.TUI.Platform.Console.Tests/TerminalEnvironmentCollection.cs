namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>
/// Environment variables are process-global and <see cref="TerminalProbe"/> caches what it
/// read. Every test that rewrites the environment, or that probes it (directly or through
/// <see cref="PlatformLoader"/> / the parameterless platform constructors), joins this
/// collection so it never runs alongside anything else.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TerminalEnvironmentCollection
{
    public const string Name = "TerminalEnvironment";
}
