$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:x64 /out:"$PSScriptRoot\FantasyAssistant.exe" `
  /win32icon:"$PSScriptRoot\logo.ico" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Xml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
  /r:"$PSScriptRoot\Microsoft.Web.WebView2.Core.dll" /r:"$PSScriptRoot\Microsoft.Web.WebView2.WinForms.dll" `
  "$PSScriptRoot\Program.cs" "$PSScriptRoot\MainForm.cs" "$PSScriptRoot\EspnLogin.cs" "$PSScriptRoot\Snapshot.cs" "$PSScriptRoot\Commands.cs" "$PSScriptRoot\Notifier.cs" "$PSScriptRoot\Lineup.cs" "$PSScriptRoot\Live.cs" "$PSScriptRoot\LiveSession.cs" "$PSScriptRoot\LivePoller.cs" `
  "$PSScriptRoot\Models.cs" "$PSScriptRoot\Json.cs" "$PSScriptRoot\AppSettings.cs" "$PSScriptRoot\EspnParse.cs" "$PSScriptRoot\EspnClient.cs" `
  "$PSScriptRoot\Stadiums.cs" "$PSScriptRoot\Weather.cs" "$PSScriptRoot\News.cs" "$PSScriptRoot\Packet.cs" "$PSScriptRoot\Claude.cs" "$PSScriptRoot\Briefing.cs" "$PSScriptRoot\Tiers.cs" "$PSScriptRoot\TiersStore.cs" "$PSScriptRoot\TiersHost.cs" "$PSScriptRoot\Updater.cs"
