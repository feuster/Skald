using Skald.CPU;
using Skald.IO;

namespace Skald.Glulx;

/// <summary>Glulx story (.ulx, GLUL chunk of a .gblorb) as a Skald machine: runs <see cref="GlulxVm"/> with a <see cref="GlkHost"/>
/// on <see cref="IZMachineIO"/>, so Terminal and Web play it with a status line like a Z-machine story.</summary>
public sealed class GlulxMachine(IZMachineIO io, string storyPath, string fileDir) : MachinePluginBase
{
    GlulxVm? _vm;
    GlkHost? _host;
    readonly string _gameId = Path.GetFileNameWithoutExtension(storyPath);

    /// <summary>Save dialog: existing slot names in, chosen name out (null = cancel). Unset: the game's prompt as a text line.</summary>
    public Func<IReadOnlyList<string>, string?>? OnSavePrompt { get; set; }

    /// <summary>Restore dialog: existing slot names in, chosen name out (null = cancel). Unset: the game's prompt as a text line.</summary>
    public Func<IReadOnlyList<string>, string?>? OnRestorePrompt { get; set; }

    public override byte Version => 3;   // screen model of a V3 story: status line on top, text below

    /// <summary>Saved-game slot names of this game (SAVE\&lt;game&gt;_&lt;slot&gt;.glksav), newest first.</summary>
    public IReadOnlyList<string> ListSlots() =>
        Directory.Exists(fileDir)
            ? new DirectoryInfo(fileDir).GetFiles($"{_gameId}_*.glksav").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f.Name)[(_gameId.Length + 1)..]).ToList()
            : [];

    public override Result Boot(byte[] storyData)
    {
        if (!GlulxVm.IsAcceptedImage(storyData)) return Result.Fail("not a Glulx game image (or a Glulx version this interpreter does not run)");
        Directory.CreateDirectory(fileDir);
        _host = new GlkHost(io, fileDir)
        {
            SaveSlotPath = (restore, prompt) =>
            {
                var dialog = restore ? OnRestorePrompt : OnSavePrompt;
                var name = dialog?.Invoke(ListSlots()) ?? (dialog is null ? prompt() : null);
                if (string.IsNullOrWhiteSpace(name)) return null;
                var safe = new string(name.Trim().Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
                return Path.Combine(fileDir, $"{_gameId}_{safe}.glksav");
            },
        };
        try { _vm = new GlulxVm(storyData, _host); }
        catch (GlulxException ex) { return Result.Fail(ex.Message); }
        return Result.Ok();
    }

    /// <summary>Runs the whole program (input is read inside); false = the game ended.</summary>
    public override Result<bool> Step()
    {
        if (_vm is null || _host is null) return Result<bool>.Fail("not booted");
        try { _vm.Run(); }
        catch (GlulxException ex) { _host.Flush(); _host.CloseAll(); return Result<bool>.Fail("Glulx: " + ex.Message); }
        _host.Flush();
        _host.CloseAll();
        return Result<bool>.Ok(false);
    }

    public override Result<MachineSnapshot> CaptureSnapshot() => Result<MachineSnapshot>.Fail("Glulx: saving goes through the game's own save command");
    public override Result RestoreSnapshot(MachineSnapshot snapshot) => Result.Fail("Glulx: saving goes through the game's own save command");
    public override Result Restart() => Result.Fail("Glulx: restart goes through the game's own restart command");
}
