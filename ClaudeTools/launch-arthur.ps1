cd C:\AI\Skald
Remove-Item C:\AI\Skald\io-trace.log -ErrorAction SilentlyContinue
Remove-Item Env:NO_COLOR -ErrorAction SilentlyContinue
$env:SKALD_AUTOMATION_PORT = "5199"
$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace.log"
$env:SKALD_TRACE_WIN3 = "1"; dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story Arthur.z6

