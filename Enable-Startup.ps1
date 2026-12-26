$ErrorActionPreference = 'Stop'
$exe = Join-Path $env:LOCALAPPDATA 'Programs\CallRecorder\Recorder.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Missing $exe" }
$path = Join-Path ([Environment]::GetFolderPath('Startup')) 'CallRecorder.lnk'
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
$link.TargetPath = $exe
$link.Arguments = '--tray'
$link.WorkingDirectory = Split-Path $exe
$link.Save()
