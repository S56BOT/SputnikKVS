# Sputnik KVS: način prijave na IIS (računalnik lora).
#   Windows = samodejna prijava z Windows računom (Kerberos/NTLM), brez okna
#   Obrazec = prijavno okno: ime in geslo domene (AD) ali zunanji uporabnik iz Admin KVS (nastavi-adminkvs.ps1)
# Zaženite v PowerShell kot skrbnik:
#   powershell -ExecutionPolicy Bypass -File C:\Projekti\SputnikKVS\nastavi-prijavo.ps1 -Nacin Windows
param(
    [Parameter(Mandatory)][ValidateSet('Obrazec', 'Windows')][string]$Nacin,
    [string]$Stran = 'SputnikKVS',
    [string]$Domena = 'KVS'
)
$ErrorActionPreference = 'Stop'
$izvor = 'C:\Projekti\SputnikKVS'
$cilj  = 'C:\inetpub\SputnikKVS'

# 1) Nastavitev v appsettings.Production.json (izvor in objavljena aplikacija)
foreach ($pot in "$izvor\appsettings.Production.json", "$cilj\appsettings.Production.json") {
    if (-not (Test-Path $pot)) { continue }
    # besedilo se spremeni na mestu (ConvertTo-Json v PowerShell 5 datoteko grdo preoblikuje)
    $t = Get-Content $pot -Raw -Encoding UTF8
    if ($t -match '"Nacin"\s*:\s*"[^"]*"') {
        $t = $t -replace '"Nacin"(\s*):(\s*)"[^"]*"', ('"Nacin"$1:$2"' + $Nacin + '"')
    } else {
        $t = $t -replace '^\s*\{', ("{`r`n  `"Prijava`": { `"Nacin`": `"$Nacin`", `"Domena`": `"$Domena`" },")
    }
    $null = $t | ConvertFrom-Json   # preveri, da je JSON veljaven
    [IO.File]::WriteAllText($pot, $t, (New-Object Text.UTF8Encoding $false))
    Write-Host "Prijava:Nacin = $Nacin v $pot"
}

# 2) IIS: Anonymous (/zdravje, /prijava, zunanji uporabniki) in Windows Authentication (pri Obrazec za povezavo
#    »Samodejna prijava (računalnik v domeni)« = /prijava/windows). Kdo mora biti prijavljen, odloča aplikacija.
$win = $true
Import-Module WebAdministration
$f = 'system.webServer/security/authentication'
Set-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Location $Stran -Filter "$f/anonymousAuthentication" -Name enabled -Value $true
Set-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Location $Stran -Filter "$f/windowsAuthentication" -Name enabled -Value $win
Write-Host "IIS: Anonymous = True, Windows = $win."

# 3) Mapa s ključi piškotka prijave – pravica pisanja za app pool
$kljuci = "$cilj\kljuci"
if (-not (Test-Path $kljuci)) { New-Item -ItemType Directory $kljuci | Out-Null }
icacls $kljuci /grant 'IIS_IUSRS:(OI)(CI)M' /T /Q | Out-Null

# 4) Ponovni zagon aplikacije
if (Test-Path "$cilj\web.config") { (Get-Item "$cilj\web.config").LastWriteTime = Get-Date }
Write-Host "Način prijave: $Nacin. Odprite https://sputnik.kvs.local in preverite." -ForegroundColor Green
