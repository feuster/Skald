cd C:\AI\Skald
$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace4.log"
dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story ZorkZero.z6 --graphics halfBlock
