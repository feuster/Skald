$env:SKALD_AUTOMATION_PORT = "5199"
$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace.log"
Set-Location "C:\AI\Skald\src\Skald.Terminal"
dotnet run --project "C:\AI\Skald\src\Skald.Terminal\Skald.Terminal.csproj" -c Debug -- --story ZorkZero.z6

