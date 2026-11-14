param([string]$Flag='--no-scale2x',[string]$Title='SkaldShogun')
$Host.UI.RawUI.WindowTitle=$Title; cd 'C:\ai\Skald\src\Skald.Terminal\bin\Debug\net10.0\win-x64'; $env:SKALD_AUTOMATION_PORT='5199'; $env:SKALD_IO_TRACE='C:\ai\Skald\s2x-trace.log'; .\Skald.exe --story Shogun.z6 $Flag 2> C:\ai\Skald\shogun-err.log; Start-Sleep 600

