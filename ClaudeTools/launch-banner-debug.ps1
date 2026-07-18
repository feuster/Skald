cd C:\AI\Skald
$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace3.log"
dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story ZorkZero.z6
