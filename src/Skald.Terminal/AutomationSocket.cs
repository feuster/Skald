using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace Skald.Terminal;

/// <summary>
/// Diagnostic-only TCP automation interface, opt-in via the <c>SKALD_AUTOMATION_PORT</c>
/// environment variable. Exists to make interactive debugging sessions (e.g. reproducing
/// v6 terminal-rendering bugs under SKALD_IO_TRACE) scriptable without relying on GUI
/// automation (SendKeys / Click+Type), which on this machine has repeatedly failed to
/// deliver keystrokes to a console window that lacks true desktop foreground focus
/// (see CLAUDE.md §0.5).
///
/// Instead of simulating OS-level keyboard/mouse input, this injects key events directly
/// into THIS PROCESS'S OWN console input buffer via the Win32 <c>WriteConsoleInput</c> API.
/// That buffer is a distinct kernel object from desktop input focus/routing, so injected
/// keys reach <see cref="Console.ReadKey"/> regardless of whether the console window is
/// focused, occluded, or even minimized. Screen state can be read back the same way, via
/// <c>ReadConsoleOutputCharacterW</c>, without needing a screenshot tool at all.
///
/// Protocol (line-based, UTF-8, localhost only):
///   Client sends a line of text  -> injected as keystrokes + Enter, server replies "OK".
///   Client sends "KEY:<chars>"   -> injected as raw keystrokes WITHOUT Enter ("KEY: " = space).
///   Client sends "SCREENDUMP"    -> server replies with the current screen buffer as
///                                   text (one line per console row), terminated by a
///                                   single 0x04 (EOT) byte followed by '\n'.
///
/// Never active unless SKALD_AUTOMATION_PORT is set -- zero risk to normal interactive
/// or production use.
/// </summary>
internal static class AutomationSocket
{
    private const int STD_INPUT_HANDLE  = -10;
    private const int STD_OUTPUT_HANDLE = -11;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [StructLayout(LayoutKind.Sequential)]
    private struct COORD { public short X; public short Y; }

    [StructLayout(LayoutKind.Explicit)]
    private struct KEY_EVENT_RECORD
    {
        [FieldOffset(0)]  public int  bKeyDown; // BOOL is 4 bytes in the raw INPUT_RECORD layout
        [FieldOffset(4)]  public short wRepeatCount;
        [FieldOffset(6)]  public short wVirtualKeyCode;
        [FieldOffset(8)]  public short wVirtualScanCode;
        [FieldOffset(10)] public char  UnicodeChar;
        [FieldOffset(12)] public int   dwControlKeyState;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT_RECORD
    {
        [FieldOffset(0)] public short EventType;
        [FieldOffset(4)] public KEY_EVENT_RECORD KeyEvent;
    }

    private const short KEY_EVENT = 0x0001;

    // CharSet.Unicode is critical here: without it, the embedded `char UnicodeChar`
    // field in KEY_EVENT_RECORD marshals as a 1-byte ANSI char by default, silently
    // corrupting the struct so Console.ReadKey sees a null/control character for
    // every injected key (WriteConsoleInput itself still reports success).
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool WriteConsoleInput(
        IntPtr hConsoleInput, INPUT_RECORD[] lpBuffer, uint nLength, out uint lpNumberOfEventsWritten);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ReadConsoleOutputCharacterW(
        IntPtr hConsoleOutput, [Out] char[] lpCharacter, uint nLength, COORD dwReadCoord, out uint lpNumberOfCharsRead);

    private const short VK_RETURN = 0x0D;

    private static string SendChar(IntPtr h, char c)
    {
        // Enter needs its real virtual-key code so Console.ReadKey's ConsoleKey
        // comes back as ConsoleKey.Enter (ReadLineInline switches on key.Key).
        short vk = c == '\r' ? VK_RETURN : (short)0;
        var down = new INPUT_RECORD
        {
            EventType = KEY_EVENT,
            KeyEvent  = new KEY_EVENT_RECORD { bKeyDown = 1, wRepeatCount = 1, wVirtualKeyCode = vk, UnicodeChar = c }
        };
        var up = down;
        up.KeyEvent.bKeyDown = 0;
        var arr = new[] { down, up };
        var ok = WriteConsoleInput(h, arr, 2, out var written);
        if (!ok)
        {
            var err = Marshal.GetLastWin32Error();
            return $"FAIL char='{c}' handle={h} err={err}";
        }
        return $"ok char='{c}' written={written}";
    }

    /// <summary>Injects a full line of text plus Enter into this process's console input buffer.</summary>
    public static string SendLine(string text)
    {
        var h = GetStdHandle(STD_INPUT_HANDLE);
        var diag = new StringBuilder();
        diag.Append($"handle={h} ");
        foreach (var c in text) diag.Append(SendChar(h, c)).Append(';');
        diag.Append(SendChar(h, '\r'));
        return diag.ToString();
    }

    /// <summary>Dumps the current visible console screen buffer as plain text, one line per row.</summary>
    public static string DumpScreen()
    {
        var hOut   = GetStdHandle(STD_OUTPUT_HANDLE);
        var width  = Math.Max(1, Console.WindowWidth);
        var height = Math.Max(1, Console.WindowHeight);
        var top    = (short)Console.WindowTop;
        var sb     = new StringBuilder();
        var buf    = new char[width];
        for (short row = 0; row < height; row++)
        {
            ReadConsoleOutputCharacterW(hOut, buf, (uint)width, new COORD { X = 0, Y = (short)(top + row) }, out _);
            sb.Append(buf).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>No-op unless SKALD_AUTOMATION_PORT is set. Starts a background TCP listener on localhost.</summary>
    public static void StartIfConfigured()
    {
        var portStr = Environment.GetEnvironmentVariable("SKALD_AUTOMATION_PORT");
        if (string.IsNullOrWhiteSpace(portStr) || !int.TryParse(portStr, out var port)) return;

        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AutomationSocket] Failed to start on port {port}: {ex.Message}");
            return;
        }

        Console.Error.WriteLine($"[AutomationSocket] Listening on 127.0.0.1:{port}");

        _ = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(); }
                catch { break; }
                _ = Task.Run(() => HandleClientAsync(client));
            }
        });
    }

    private static async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        using (var stream = client.GetStream())
        using (var reader = new StreamReader(stream, Encoding.UTF8))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true })
        {
            string? line;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                try
                {
                    if (line == "SCREENDUMP")
                    {
                        var dump = DumpScreen();
                        await writer.WriteAsync(dump);
                        await writer.WriteAsync('\u0004');
                        await writer.WriteAsync('\n');
                    }
                    else if (line.StartsWith("KEY:"))
                    {
                        // Raw keys WITHOUT Enter (title screens, char-mode prompts). "KEY: " = space.
                        var h = GetStdHandle(STD_INPUT_HANDLE);
                        foreach (var kc in line.Substring(4)) SendChar(h, kc);
                        await writer.WriteLineAsync("OK");
                    }
                    else
                    {
                        var diag = SendLine(line);
                        await writer.WriteLineAsync("OK " + diag);
                    }
                }
                catch (Exception ex)
                {
                    try { await writer.WriteLineAsync("ERR " + ex.Message); } catch { }
                }
            }
        }
    }
}
