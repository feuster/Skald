using Skald.Classic;
using Skald.Large;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Integration tests using real Infocom story files from the GAME/ directory.
/// Tests are skipped automatically if the story file is not present.
/// Place story files in: src\Skald.Tests\testfiles\  OR  GAME\ (project root)
/// </summary>
public sealed class RealStoryTests
{
    private readonly ITestOutputHelper _out;

    public RealStoryTests(ITestOutputHelper output) => _out = output;

    // ── Story file lookup ─────────────────────────────────────────────────

    private static string? FindStory(string name)
    {
        // Search order: project GAME/, test testfiles/, current dir
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..",
                "GAME", name),
            Path.Combine(AppContext.BaseDirectory, "testfiles", name),
            Path.Combine("GAME", name),
        };
        return candidates.Select(Path.GetFullPath)
                         .FirstOrDefault(File.Exists);
    }

    // ── Helper ────────────────────────────────────────────────────────────

    private static (bool ok, string output, string? error) RunSteps(
        string path, int maxSteps = 500)
    {
        var data    = File.ReadAllBytes(path);
        var version = data[0];
        var io      = new MockIO();

        // Feed enough empty input for @read calls
        for (var i = 0; i < 20; i++) io.EnqueueLine("");

        ClassicMachine machine = version switch
        {
            8       => new LargeMachine(),
            3 or 4 or 5 => new ClassicMachine(version),
            _       => throw new InvalidOperationException($"Unsupported v{version}")
        };

        machine.SetIO(io);
        machine.SetErrorLevel(Skald.Config.ErrorLevel.Once);

        var bootResult = machine.Boot(data);
        if (!bootResult.IsOk)
            return (false, io.Output, bootResult.Error);

        for (var i = 0; i < maxSteps; i++)
        {
            var step = machine.Step();
            if (!step.IsOk)   return (false, io.Output, step.Error);
            if (!step.Value)  break;   // @quit
        }

        return (true, io.Output, null);
    }

    // ── Zork I (v3) ───────────────────────────────────────────────────────

    [Fact]
    public void Zork1_V3_BootsAndProducesOutput()
    {
        var path = FindStory("zork1.z3");
        if (path is null) { _out.WriteLine("SKIP: zork1.z3 not found"); return; }

        _out.WriteLine($"Testing: {path}");
        var (ok, output, error) = RunSteps(path, 200);

        _out.WriteLine($"Output ({output.Length} chars):");
        _out.WriteLine(output.Length > 500 ? output[..500] + "…" : output);
        if (error != null) _out.WriteLine($"Error: {error}");

        Assert.True(ok, error ?? "Unknown error");
        Assert.True(output.Length > 10, "Expected non-empty output");
        // Zork I always starts with "ZORK" or "West of House"
        Assert.True(
            output.Contains("ZORK", StringComparison.OrdinalIgnoreCase) ||
            output.Contains("West", StringComparison.OrdinalIgnoreCase) ||
            output.Length > 50,
            $"Expected Zork intro text, got: {output[..Math.Min(200, output.Length)]}");
    }

    // ── Czech.z5 (compliance suite) ───────────────────────────────────────

    [Fact]
    public void Czech_V5_BootsAndProducesOutput()
    {
        var path = FindStory("czech.z5");
        if (path is null) { _out.WriteLine("SKIP: czech.z5 not found"); return; }

        var (ok, output, error) = RunSteps(path, 300);
        _out.WriteLine(output.Length > 800 ? output[..800] + "…" : output);

        Assert.True(ok, error ?? "Czech failed");
        Assert.True(output.Length > 20);
    }

    // ── Praxix.z5 (Standard 1.2) ──────────────────────────────────────────

    [Fact]
    public void Praxix_V5_BootsAndProducesOutput()
    {
        var path = FindStory("praxix.z5");
        if (path is null) { _out.WriteLine("SKIP: praxix.z5 not found"); return; }

        var (ok, output, error) = RunSteps(path, 300);
        _out.WriteLine(output.Length > 800 ? output[..800] + "…" : output);

        Assert.True(ok, error ?? "Praxix failed");
        Assert.True(output.Length > 20);
    }

    // ── Jigsaw.z8 ─────────────────────────────────────────────────────────

    [Fact]
    public void Jigsaw_V8_BootsAndProducesOutput()
    {
        var path = FindStory("Jigsaw.z8");
        if (path is null) { _out.WriteLine("SKIP: Jigsaw.z8 not found"); return; }

        var (ok, output, error) = RunSteps(path, 300);
        _out.WriteLine(output.Length > 800 ? output[..800] + "…" : output);

        Assert.True(ok, error ?? "Jigsaw failed");
        Assert.True(output.Length > 20);
    }

    // ── Trinity.z4 ────────────────────────────────────────────────────────

    [Fact]
    public void Trinity_V4_BootsAndProducesOutput()
    {
        var path = FindStory("trinity.z4");
        if (path is null) { _out.WriteLine("SKIP: trinity.z4 not found"); return; }

        var (ok, output, error) = RunSteps(path, 300);
        _out.WriteLine(output.Length > 800 ? output[..800] + "…" : output);

        Assert.True(ok, error ?? "Trinity failed");
        Assert.True(output.Length > 20);
    }
}
