using Skald.Sound;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var blbPath = args.Length > 0 ? args[0] : @"C:\AI\Skald\GAME\ZorkZero.blb";
var loadResult = BlorbResourceMap.Load(blbPath);
if (!loadResult.IsOk)
{
    Console.WriteLine($"Load failed: {loadResult.Error}");
    return 1;
}
var bm = loadResult.Value;

int[] picNums = { 17, 10, 11, 20, 13, 22, 15, 24, 481 };

const int targetRow = 6;
const int targetCol = 6;

Console.Clear();
Console.WriteLine("Isolierter Sixel-Compositing-Test: 9 echte ZorkZero-Kompass-Ebenen an derselben Position.");
Console.WriteLine("Erwartet (Ground-Truth-Komposit): bunter Kompass rot/grau/magenta/cyan mit E/S-Buchstaben.");
Console.WriteLine();

foreach (var num in picNums)
{
    var raw = bm.TryGetPicture(num);
    if (raw.Value is null)
    {
        Console.WriteLine($"pic={num}: nicht gefunden");
        continue;
    }
    var pngBytes = raw.Value[8..];
    var img = PngDecoder.Decode(pngBytes);

    // Cursor an die immer GLEICHE Position setzen, bevor das Bild geschrieben wird
    // (1-basiert: CUP row;col H)
    Console.Write($"\x1b[{targetRow};{targetCol}H");
    var sixel = SixelEncoder.Encode(img);
    Console.Write(sixel);
    Console.Out.Flush();
    Console.WriteLine();
    Console.WriteLine($"-> pic={num} geschrieben ({img.Width}x{img.Height})");
    Thread.Sleep(300); // sichtbar nacheinander, nicht alle im selben Frame
}

Console.WriteLine();
Console.WriteLine("Fertig. Fenster offen lassen fuer Screenshot. Taste druecken zum Beenden...");
Console.ReadKey();
return 0;
