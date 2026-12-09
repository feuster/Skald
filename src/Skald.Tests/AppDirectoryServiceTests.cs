using Skald.Config;
using Xunit;

namespace Skald.Tests;

public sealed class AppDirectoryServiceTests
{
    [Fact]
    public void UnwritableBase_FallsBackToUserFolder()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "skald-dirs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var blocked = Path.Combine(tmp, "blocked");      // a file: subfolders cannot be created below it
            File.WriteAllText(blocked, "");
            var fallback = Path.Combine(tmp, "user");

            var dirs = new AppDirectoryService(blocked, fallback);

            Assert.Equal(Path.Combine(fallback, "GAME"), dirs.GamePath);
            Assert.Equal(Path.Combine(fallback, "SAVE"), dirs.SavePath);
            Assert.Equal(Path.Combine(fallback, "DATA"), dirs.DataPath);
            Assert.True(Directory.Exists(dirs.ThemePath));
        }
        finally { Directory.Delete(tmp, recursive: true); }
    }

    [Fact]
    public void WritableBase_IsKept()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "skald-dirs-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dirs = new AppDirectoryService(tmp, Path.Combine(tmp, "user"));
            Assert.Equal(Path.Combine(tmp, "GAME"), dirs.GamePath);
            Assert.Equal(Path.Combine(tmp, "DATA"), dirs.DataPath);
        }
        finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true); }
    }
}
