$Host.UI.RawUI.WindowTitle='SkaldJourney'; cd 'C:\ai\Skald\src\Skald.Terminal\bin\Debug\net10.0\win-x64'; $env:SKALD_FRAME_BG='1'; $env:SKALD_TRACE_OPS='1'; $env:SKALD_TRACE_OPS_ALL='1'; $env:SKALD_AUTOMATION_PORT='5199'; $env:SKALD_IO_TRACE='C:\ai\Skald\journey-trace.log'; .\Skald.exe --story Journey.z6 2> C:\ai\Skald\journey-err.log; Start-Sleep 600













