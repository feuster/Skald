// Skald.Hugo — MIT. Layout of a .hex file as described in The Hugo Book, Book II.

using System.Text;

namespace Skald.Hugo;

/// <summary>A loaded Hugo game file: header fields and the addresses of its tables.</summary>
public sealed class HugoImage
{
    public const int Globals = 240, ObjectSize = 24;

    public byte[] Mem { get; }
    public int Version { get; }
    /// <summary>Factor between an indexed code address and the byte address (16 from v3.1, else 4).</summary>
    public int Scale { get; }
    public string Serial { get; }
    /// <summary>Bytes of the length of a string in the code: one before v2.3, else two.</summary>
    public int LengthBytes => Version >= 23 ? 2 : 1;
    public int ObjectTable { get; }
    public int PropertyTable { get; }
    public int EventTable { get; }
    public int ArrayTable { get; }
    public int Dictionary { get; }
    public int Special { get; }
    public int TextBank { get; }
    public int Init { get; }
    public int Main { get; }
    public int Parse { get; }
    public int ParseError { get; }
    public int FindObject { get; }
    public int EndGame { get; }
    public int SpeakTo { get; }
    public int Perform { get; }
    public int ObjectCount { get; }
    public int PropertyCount { get; }

    /// <summary>Oldest format understood. 2.2 differs in one-byte string lengths and a plain "window"; 2.0 and older differ in the object table.</summary>
    public const int MinVersion = 22, MaxVersion = 31;

    HugoImage(byte[] d)
    {
        Mem = d;
        Version = d[0];
        Scale = Version >= 31 ? 16 : 4;
        Serial = Encoding.Latin1.GetString(d, 3, 8);
        ObjectTable = Word(0x0D) * 16;
        PropertyTable = Word(0x0F) * 16;
        EventTable = Word(0x11) * 16;
        ArrayTable = Word(0x13) * 16;
        Dictionary = Word(0x15) * 16;
        Special = Word(0x17) * 16;
        Init = Code(0x19);
        Main = Code(0x1B);
        Parse = Code(0x1D);
        ParseError = Code(0x1F);
        FindObject = Code(0x21);
        EndGame = Code(0x23);
        SpeakTo = Code(0x25);
        // before 2.5 there is no Perform routine, and the text bank offset takes its place
        Perform = Version >= 25 ? Code(0x27) : 0;
        TextBank = Word(TextField(d[0])) * 16;
        ObjectCount = Word(ObjectTable);
        PropertyCount = Word(PropertyTable);
    }

    static int TextField(int version) => version >= 25 ? 0x29 : 0x27;

    public int Word(int a) => Mem[a] | Mem[a + 1] << 8;
    int Code(int header) => Word(header) * Scale;

    /// <summary>A .hex name is also used for Intel HEX, so the header decides.</summary>
    public static bool IsHugo(ReadOnlySpan<byte> d)
    {
        if (d.Length < 0x50 || d[0] is < 1 or > 39) return false;
        for (int i = 3; i < 11; i++) if (d[i] is < 0x20 or > 0x7E) return false;   // serial "MM-DD-YY"
        return d[5] == '-' && d[8] == '-';
    }

    public static Result<HugoImage> Load(byte[] data)
    {
        if (!IsHugo(data)) return Result<HugoImage>.Fail("Not a Hugo game file");
        if (data[0] is < MinVersion or > MaxVersion)
            return Result<HugoImage>.Fail($"Unsupported Hugo format version {data[0] / 10}.{data[0] % 10} (supported: 2.2 to 3.1)");
        var copy = (byte[])data.Clone();
        int w(int a) => (copy[a] | copy[a + 1] << 8) * 16;
        // tables follow each other; anything else is a damaged file
        int[] order = [w(0x0D), w(0x0F), w(0x11), w(0x13), w(0x15), w(TextField(copy[0]))];
        for (int i = 0; i < order.Length; i++)
            if (order[i] < 0x40 || order[i] + (i < 5 ? 2 : 0) > copy.Length || (i > 0 && i < 5 && order[i] < order[i - 1]))   // the text bank may be empty
                return Result<HugoImage>.Fail("Damaged Hugo game file");
        return Result<HugoImage>.Ok(new HugoImage(copy));
    }

    /// <summary>Text is stored as Latin-1 plus 20.</summary>
    public string Text(int address, int length)
    {
        length = Math.Clamp(length, 0, Math.Max(0, Mem.Length - address));
        var c = new char[length];
        for (int i = 0; i < length; i++) c[i] = (char)(byte)(Mem[address + i] - 20);
        return new string(c);
    }
}
