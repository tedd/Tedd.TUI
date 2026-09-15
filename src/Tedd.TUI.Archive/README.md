# Tedd.TUI.Archive

Pre-optimization implementations, kept next to the code that replaced them so every optimization
stays measurable (benchmark) and provably behaviour-preserving (parity test), and both can be re-run
at any time.

## What goes in the archive

When a component is optimized, the version being replaced is copied into this project instead of
being deleted. Keep the copy as close to the original as still compiles: same algorithm, same
surface, namespace `Tedd.TUI.Archive`, class name `<Component>Legacy` (`TextBlockLegacy`,
`GridLegacy`, `PaginationLegacy`, ...). When several generations of one component are archived, keep
them all and state the generation in the class summary (`ConsoleRendererLegacy` is the full-redraw
renderer, `ConsoleRendererArchive` the first double-buffered one). If the original called a private
member that cannot be reached from another assembly, replace it with a minimal overridable hook
rather than dropping it (see `UIElementLegacy.InvokeHandlerMock`). The project references only
`Tedd.TUI` and `Tedd.TUI.Platform.Console`; it must never reference a test framework, because the
benchmark project consumes it.

## Adding a benchmark

Add a class to `src/Tedd.TUI.Benchmarks` decorated with `[MemoryDiagnoser]`. Put
`[Benchmark(Baseline = true)]` on the method that runs the archived implementation and `[Benchmark]`
on the method that runs the live one, feeding both identical inputs prepared in `[GlobalSetup]`.
Run one benchmark class with

    dotnet run -c Release --project src/Tedd.TUI.Benchmarks -- --filter *Name*

## Adding a parity test

Add a `<Component>ParityTests` class to `src/Tedd.TUI.Archive.Tests`. It runs the archived and the
live implementation over the same deterministic corpus -- hand-picked edge cases plus a seeded
`Random` generator, so the same inputs run every time -- and asserts identical results; the archived
output is the expected value, never a literal. Live internals are reachable through
`InternalsVisibleTo("Tedd.TUI.Archive.Tests")` in `Tedd.TUI.csproj` and
`Tedd.TUI.Platform.Console.csproj`, and `TestInfrastructure/ControlTestHost.cs` is linked from the
main test project for anything that needs a hosted window. When the two implementations genuinely
differ, do not adjust either side: keep the comparison, move the differing inputs into a dedicated
`KnownDifference...` test that pins both behaviours, and explain the difference in a comment (see
`ConsoleRendererParityTests` and `SplitParityTests` for examples). Run the suite with

    dotnet test src/Tedd.TUI.Archive.Tests
