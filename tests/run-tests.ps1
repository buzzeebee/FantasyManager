$d = Split-Path $PSScriptRoot -Parent
$out = Join-Path $env:TEMP "fantasy_tests.exe"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
# logic files only (no UI); files that do not exist yet are skipped so tests can run task by task
$logic = "Models","Json","AppSettings","EspnParse","EspnClient","Stadiums","Weather","News","Packet","Claude","Briefing","Snapshot","Commands","Notifier","Lineup","Live","LiveSession","Tiers","TiersStore","Updater" |
    ForEach-Object { Join-Path $d "$_.cs" } | Where-Object { Test-Path $_ }
Remove-Item $out -ErrorAction SilentlyContinue
& $csc /nologo /debug /nowarn:649 /out:$out /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Xml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "$PSScriptRoot\Tests.cs" "$PSScriptRoot\LiveTests.cs" "$PSScriptRoot\TiersTests.cs" "$PSScriptRoot\UpdaterTests.cs" $logic
$env:FF_FIXTURES = Join-Path $PSScriptRoot "fixtures"
if (Test-Path $out) { & $out; exit $LASTEXITCODE } else { exit 2 }
