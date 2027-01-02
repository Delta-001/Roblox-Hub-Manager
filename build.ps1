# Compile l'app avec le compilateur C# livré avec Windows : rien à installer.
param([string]$Out = "$PSScriptRoot\dist")
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$src = "$PSScriptRoot\src"
New-Item -ItemType Directory -Force $Out | Out-Null

if (-not (Test-Path "$src\icon.ico")) {
    &"$fw\csc.exe" /nologo /codepage:65001 /target:exe /out:"$env:TEMP\rhm_icon.exe" /main:RobloxHub.IconMaker /r:System.Drawing.dll /r:System.Windows.Forms.dll `
(Get-ChildItem "$src\*.cs" | Where-Object Name -notin 'Program.cs', 'Ui.cs', 'DeckUi.cs', 'ReglagesUi.cs', 'StatsUi.cs', 'RecentUi.cs', 'SmoothUi.cs', 'BackUi.cs', 'LookUi.cs', 'KeysUi.cs', 'StylesUi.cs', 'PlacesUi.cs', 'FilmUi.cs' | ForEach-Object FullName)
    & "$env:TEMP\rhm_icon.exe" "$src\icon.ico"
    Remove-Item "$env:TEMP\rhm_icon.exe" -Force
}

$files = Get-ChildItem "$src\*.cs" | Where-Object Name -ne 'IconMaker.cs' | ForEach-Object FullName
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /out:"$Out\Roblox Hub Manager.exe" `
    /win32icon:"$src\icon.ico" /win32manifest:"$src\app.manifest" /resource:"$src\Ui.xaml,Ui.xaml" /resource:"$src\Nouveautes.txt,Nouveautes.txt" /resource:"$src\Nouveautes.en.txt,Nouveautes.en.txt" /resource:"$src\English.txt,English.txt" /main:RobloxHub.Program /lib:"$fw\WPF" `
    /r:System.dll /r:System.Core.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll $files
if ($LASTEXITCODE -ne 0) { throw 'La compilation a échoué.' }
'{0} ({1:N0} Ko)' -f "$Out\Roblox Hub Manager.exe", ((Get-Item "$Out\Roblox Hub Manager.exe").Length / 1KB)
