using System.Text;
using Skald.Glulx;
using Skald.Sound;
using Xunit;
using Xunit.Abstractions;

namespace Skald.Tests;

/// <summary>
/// Smoke run of real Inform 7 games (GAME\Inform7\*.gblorb, skipped without them) on the VM with a minimal recording Glk stub:
/// the game must start, print its opening text and ask for input (glk_select) without a VM error.
/// </summary>
public sealed class GlulxRealGameTests(ITestOutputHelper output)
{
    sealed class Stop : Exception;

    sealed class SmokeHost : IGlkHost
    {
        public readonly StringBuilder Out = new();
        public readonly HashSet<uint> Unknown = [];
        public string Pending = "";
        uint next = 100;

        public void PutChar(uint ch) => Out.Append(char.ConvertFromUtf32((int)ch));
        public bool WriteSaveStream(uint stream, byte[] data) => false;
        public byte[]? ReadSaveStream(uint stream) => null;

        static string Str(GlulxVm vm, uint a)
        {
            var sb = new StringBuilder();
            var t = vm.ReadByte(a);
            if (t == 0xE0) for (a++; vm.ReadByte(a) is var c && c != 0; a++) sb.Append((char)c);
            else if (t == 0xE2) for (a += 4; vm.ReadWord(a) is var c && c != 0; a += 4) sb.Append(char.ConvertFromUtf32((int)c));
            return sb.ToString();
        }

        void Ref(GlulxVm vm, uint r, uint v)
        {
            if (r == 0xFFFFFFFF) vm.Push(v);
            else if (r != 0) vm.WriteWord(r, v);   // shortcut: struct fields of stream_close all go to the same address, fine for a smoke run
        }

        public uint Glk(GlulxVm vm, uint sel, uint[] a)
        {
            switch (sel)
            {
                case 0x01: throw new Stop();
                case 0x04: return a[0] == 0 ? 0x00000707u : 1u;
                case 0x05: return 1;
                case 0x20: case 0x40: case 0x64: case 0xF0: return 0;
                case 0x23: case 0x43: case 0x139: case 0x42: case 0x61: case 0x62: case 0x60: case 0xF2: return next++;
                case 0x2C: return a[0] + 1000;
                case 0x25: Ref(vm, a[1], 80); Ref(vm, a[2], 24); return 0;
                case 0x80: case 0x128: Out.Append(char.ConvertFromUtf32((int)a[0])); return 0;
                case 0x81: case 0x12B: Out.Append(char.ConvertFromUtf32((int)a[1])); return 0;
                case 0x82: case 0x129: Out.Append(Str(vm, a[0])); return 0;
                case 0x83: case 0x12C: Out.Append(Str(vm, a[1])); return 0;
                case 0x84: case 0x12A:
                    for (var i = 0u; i < a[1]; i++) Out.Append(sel == 0x84 ? (char)vm.ReadByte(a[0] + i) : char.ConvertFromUtf32((int)vm.ReadWord(a[0] + 4 * i)));
                    return 0;
                case 0x85: case 0x12D:
                    for (var i = 0u; i < a[2]; i++) Out.Append(sel == 0x85 ? (char)vm.ReadByte(a[1] + i) : char.ConvertFromUtf32((int)vm.ReadWord(a[1] + 4 * i)));
                    return 0;
                case 0xD0: case 0x141: Pending = "line"; return 0;
                case 0xD2: case 0x140: Pending = "char"; return 0;
                case 0x44: Ref(vm, a[1], 0); Ref(vm, a[1], 0); return 0;   // result struct (read/written count); -1 = pushed as two words
                case 0xC0: throw new Stop();
                case 0xA0: case 0xA1: return a[0];
                case 0x2F: case 0x47: case 0x2A: case 0x2B: case 0x86: case 0x87: case 0xB0: case 0xB1: case 0xB2: case 0xB3:
                case 0x3: case 0x26: case 0x24: case 0xD1: case 0xD3: case 0xD6: case 0xE8: case 0x150: case 0x151: case 0x100: case 0x101:
                    return 0;
                default:
                    Unknown.Add(sel);
                    return 0;
            }
        }
    }

    static string? Find(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var c = Path.Combine(dir.FullName, "GAME", "Inform7", name);
            if (File.Exists(c)) return c;
        }
        return null;
    }

    [Theory]
    [InlineData("BlueLacuna.gblorb")]
    [InlineData("CounterfeitMonkey-11.gblorb")]
    [InlineData("Superluminal_Vagrant_Twin.gblorb")]
    public async Task InformGame_StartsAndAsksForInput(string file)
    {
        if (Find(file) is not { } path) return;
        var game = BlorbResourceMap.ExtractStory(File.ReadAllBytes(path));
        Assert.NotNull(game);
        var host = new SmokeHost();
        var vm = new GlulxVm(game, host);
        var run = Task.Run(() => { try { vm.Run(); } catch (Stop) { } });
        await run.WaitAsync(TimeSpan.FromSeconds(60));   // TimeoutException = the VM did not reach the first input request in 60 s
        output.WriteLine($"{file}: pending={host.Pending} unknown glk selectors=[{string.Join(",", host.Unknown.Select(u => u.ToString("X")))}]");
        output.WriteLine(host.Out.ToString()[..Math.Min(400, host.Out.Length)]);
        Assert.False(vm.Halted, "the game quit before asking for input");
        Assert.True(host.Out.Length > 20, "no opening text");
    }
}
