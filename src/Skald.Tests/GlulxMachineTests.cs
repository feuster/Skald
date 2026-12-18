using Skald.Glulx;
using Skald.Sound;
using Xunit;

namespace Skald.Tests;

/// <summary>GlulxMachine adapter: boot, slot dialogs for save/restore, the cover of a .gblorb (real games from GAME\Inform7, skipped without).</summary>
public sealed class GlulxMachineTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "skald-gm-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    static string? Game(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var c = Path.Combine(dir.FullName, "GAME", "Inform7", name);
            if (File.Exists(c)) return c;
        }
        return null;
    }

    [Fact]
    public void Boot_RejectsAFileThatIsNotGlulx() =>
        Assert.False(new GlulxMachine(new MockIO(), "x.ulx", _dir).Boot(new byte[256]).IsOk);

    [Fact]
    public async Task SaveAndRestore_UseTheSlotDialogs_AndFilesEndInGlksav()
    {
        if (Game("Superluminal_Vagrant_Twin.gblorb") is not { } path) return;
        var io = new MockIO { EndWhenInputEmpty = true };
        foreach (var l in new[] { "", "z", "save", "z", "restore", "look" }) io.EnqueueLine(l);
        var m = new GlulxMachine(io, path, _dir);
        List<string> asked = [];
        m.OnSavePrompt    = slots => { asked.Add("save:" + slots.Count); return "first try"; };
        m.OnRestorePrompt = slots => { asked.Add("restore:" + string.Join(",", slots)); return slots.FirstOrDefault(); };
        Assert.True(m.Boot(BlorbResourceMap.ExtractStory(File.ReadAllBytes(path))!).IsOk);
        var step = await Task.Run(m.Step).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(step.IsOk);
        Assert.Equal(["save:0", "restore:first_try"], asked);
        Assert.Equal("Superluminal_Vagrant_Twin_first_try.glksav", Path.GetFileName(Directory.GetFiles(_dir, "*.glksav").Single()));
        Assert.Contains("Ok.", io.Output);
    }

    [Fact]
    public void Cover_ReadFromTheFrontispieceOfAGblorb()
    {
        if (Game("Superluminal_Vagrant_Twin.gblorb") is not { } path) return;
        var cover = BlorbResourceMap.ReadCover(path);
        Assert.NotNull(cover);
        Assert.True(cover![0] == 0x89 || cover[0] == 0xFF, "PNG or JPEG");
        Assert.Null(BlorbResourceMap.ReadCover(Path.Combine(_dir, "none.ulx")));
    }
}
