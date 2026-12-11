<#
  Sputnik KVS – objava nove verzije
  Zaženi v PowerShell na računalniku z .NET 10 SDK in klonom repozitorija.
  Cilj je mapa spletnega mesta (lokalno ali UNC, npr. \\STREZNIK\c$\inetpub\SputnikKVS).
  Med kopiranjem je aplikacija ustavljena z app_offline.htm.
#>
param(
    [string]$Repo = 'C:\Projekti\SputnikKVS',
    [string]$Cilj = 'C:\inetpub\SputnikKVS',
    [string]$Veja = 'main'
)
$ErrorActionPreference = 'Stop'

Push-Location $Repo
try {
    git fetch origin
    git checkout $Veja
    git pull --ff-only origin $Veja

    $izhod = Join-Path $env:TEMP 'SputnikKVS-publish'
    if (Test-Path $izhod) { Remove-Item $izhod -Recurse -Force }
    dotnet publish src\SputnikKVS.Web -c Release -o $izhod
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish ni uspel.' }
}
finally { Pop-Location }

$offline = Join-Path $Cilj 'app_offline.htm'
'<html><body><h1>Posodabljanje</h1><p>Portal bo na voljo v nekaj sekundah.</p></body></html>' |
    Set-Content -Path $offline -Encoding UTF8
Start-Sleep -Seconds 3

# appsettings.Production.json na strežniku ostane (lokalne nastavitve), baze SQLite se ne dotikamo.
robocopy $izhod $Cilj /MIR /R:3 /W:2 /NFL /NDL /NP /XF app_offline.htm appsettings.Production.json *.db /XD logs
if ($LASTEXITCODE -ge 8) { throw "robocopy napaka ($LASTEXITCODE)" }

Remove-Item $offline
$verzija = git -C $Repo rev-parse --short HEAD
Write-Host "Objavljeno: $Veja @ $verzija -> $Cilj" -ForegroundColor Green
