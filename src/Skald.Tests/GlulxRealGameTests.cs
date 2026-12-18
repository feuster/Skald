using Skald.Glulx;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Real Glulx games run on the VM with the Glk layer and a scripted MockIO (skipped without GAME\Inform7 / GAME\Glulx):
/// the game must start, print its opening text and ask for input without a VM error.
/// </summary>
public sealed class GlulxRealGameTests(ITestOutputHelper output)
{
    static string? Find(string sub, string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var c = Path.Combine(dir.FullName, "GAME", sub, name);
            if (File.Exists(c)) return c;
        }
        return null;
    }

    static byte[]? Load(string path) =>
        path.EndsWith(".gblorb", StringComparison.OrdinalIgnoreCase) ? BlorbResourceMap.ExtractStory(File.ReadAllBytes(path)) : File.ReadAllBytes(path);

    /// <summary>Runs the game with the given lines (and keys), then stops at the next input request; returns everything printed.</summary>
    internal static async Task<(string Text, GlkHost Host, MockIO Io, GlulxVm Vm)> Play(byte[] game, string saveDir, string[] lines, string keys = "", int seconds = 120, Action<uint, uint[]>? trace = null)
    {
        var io = new MockIO { EndWhenInputEmpty = true };
        foreach (var l in lines) io.EnqueueLine(l);
        foreach (var k in keys) io.EnqueueChar(k);
        var host = new GlkHost(io, saveDir) { Trace = trace };
        var vm = new GlulxVm(game, host);
        await Task.Run(vm.Run).WaitAsync(TimeSpan.FromSeconds(seconds));   // TimeoutException = the game did not come back to an input request
        host.Flush();
        return (io.Output, host, io, vm);
    }

    [Theory]
    [InlineData("Inform7", "BlueLacuna.gblorb")]
    [InlineData("Inform7", "CounterfeitMonkey-11.gblorb")]
    [InlineData("Inform7", "Superluminal_Vagrant_Twin.gblorb")]
    public async Task InformGame_StartsAndAsksForInput(string sub, string file)
    {
        if (Find(sub, file) is not { } path) return;
        var (text, host, _, _) = await Play(Load(path)!, Path.GetTempPath(), []);
        output.WriteLine(text[..Math.Min(500, text.Length)]);
        Assert.True(host.EndedByInput, "the game ended before it asked for input");
        Assert.True(text.Length > 40, "no opening text");
    }

    /// <summary>
    /// Glulxercise (Andrew Plotkin's Glulx interpreter test, GAME\Glulx\UnitTests\glulxercise.ulx) checks itself: every test
    /// prints "Passed." or "N tests failed.". All of its tests are run one by one; the statistical random test gets a second try.
    /// </summary>
    [Theory]
    [InlineData("Inform7", "CounterfeitMonkey-11.gblorb", "yes")]
    [InlineData("Inform7", "Superluminal_Vagrant_Twin.gblorb", "|look|inventory|x me")]
    [InlineData("Inform7", "BlueLacuna.gblorb", "")]
    public async Task InformGame_AcceptsCommands(string sub, string file, string commands)
    {
        if (Find(sub, file) is not { } path) return;
        var keys = file.StartsWith("Blue") ? "n" : "";
        var (text, host, _, _) = await Play(Load(path)!, Path.GetTempPath(), commands.Length == 0 ? [] : commands.Split('|'), keys);
        output.WriteLine(text[^Math.Min(text.Length, 1200)..]);
        Assert.True(host.EndedByInput, "the game ended or failed before the commands were used up");
    }

    [Fact]
    public async Task Glulxercise_AllTestsPass()
    {
        if (Find(Path.Combine("Glulx", "UnitTests"), "glulxercise.ulx") is not { } path) return;
        var game = Load(path)!;
        var names = "operand arith bigmul comvar comarith bitwise shift trunc extend aload astore arraybit call callstack jump jumpform compare stack gestalt throw streamnum strings ramstring iosys iosys2 iosys3 filter nullio glk gidispa random nonrandom search mzero mcopy undo multiundo extundo restore verify protect memsize undomemsize undorestart heap undoheap acceleration floatconv floatarith floatmod floatround floatexp floattrig floatatan2 fjumpform fjump fcompare fprint doubleconv doublearith doubleround doubleexp doublemod doubletrig doubleatan2 doublejump doublecomp doublehypot doubleprint safari5".Split(' ');
        var failed = new List<string>();
        foreach (var n in names)
        {
            for (var attempt = 0; ; attempt++)
            {
                var (text, _, _, _) = await Play(game, Path.Combine(Path.GetTempPath(), "skald-glulxercise"), [n], "", 30);
                if (text.Contains("Passed.")) break;
                if (attempt == 1 || n != "random")
                {
                    failed.Add($"{n}: {string.Join(" / ", text.Split('\n').Where(l => l.Contains("FAIL")))}");
                    break;
                }
            }
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }
}
