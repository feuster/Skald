$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace-bug53.log"
$env:SKALD_AUTOMATION_PORT = "5199"
$env:SKALD_DEBUG_TOKENISE = "1"
cd C:\AI\Skald
dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story ZorkZero.z6 2> C:\AI\Skald\tokenise-debug.log
