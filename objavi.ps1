# Sputnik KVS: prenos nove verzije z GitHuba in objava na IIS (računalnik lora).
# Zaženite v PowerShell kot skrbnik:  powershell -ExecutionPolicy Bypass -File C:\Projekti\SputnikKVS\objavi.ps1
$ErrorActionPreference = 'Stop'
$izvor = 'C:\Projekti\SputnikKVS'
$cilj  = 'C:\inetpub\SputnikKVS'
$repo  = 'https://github.com/S56BOT/SputnikKVS.git'
$projekt = "$izvor\src\SputnikKVS.Web\SputnikKVS.Web.csproj"

# 1) Prvič: kloniraj repozitorij
if (-not (Test-Path "$izvor\.git")) {
    if (Test-Path $izvor) { throw "Mapa $izvor obstaja, a ni git klon. Preimenujte jo in zaženite znova." }
    git clone $repo $izvor
    if ($LASTEXITCODE -ne 0) { throw 'git clone ni uspel (prijava v GitHub?)' }
}

# 2) Nova verzija z GitHuba
Set-Location $izvor
git pull
if ($LASTEXITCODE -ne 0) { throw 'git pull ni uspel' }

# 3) Lokalne nastavitve (povezava na SQL, način prijave, AD skupine vlog) v appsettings.Production.json (ni v gitu)
$prod = "$izvor\appsettings.Production.json"
if (-not (Test-Path $prod)) {
    if (Test-Path "$cilj\appsettings.Production.json") {
        Copy-Item "$cilj\appsettings.Production.json" $prod
        Write-Host 'Nastavitve prevzete iz objavljene aplikacije.'
    } else {
        @'
{
  "ConnectionStrings": {
    "Default": "Server=SQLSRV\\KVSSQL;Database=SputnikKVS;Integrated Security=true;TrustServerCertificate=true;Application Name=SputnikKVS"
  },
  "Prijava": { "Nacin": "Windows", "Domena": "KVS" },
  "Vloge": {
    "Uporabnik": [ "KVS\\Domain Users" ],
    "Skrbnik": [ "KVS\\SPUTNIK_Skrbniki" ]
  },
  "App": { "Url": "https://sputnik.kvs.local" },
  "AdminKvs": { "Url": "", "ApiKey": "" },
  "Smtp": { "Host": "", "Port": 25, "From": "sputnik@kvs.local" }
}
'@ | Set-Content $prod -Encoding UTF8
        Write-Host "Ustvarjen $prod s privzetimi nastavitvami (SQLSRV\KVSSQL, prijava Windows, KVS\SPUTNIK_Skrbniki)." -ForegroundColor Yellow
    }
}

# 4) Objava: app_offline.htm ustavi aplikacijo, da datoteke niso zaklenjene
if (-not (Test-Path $cilj)) { New-Item -ItemType Directory $cilj | Out-Null }
'Posodabljanje aplikacije ...' | Out-File "$cilj\app_offline.htm" -Encoding utf8
try {
    dotnet publish $projekt -c Release -o $cilj
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish ni uspel' }
    Copy-Item $prod "$cilj\appsettings.Production.json" -Force
} finally {
    Remove-Item "$cilj\app_offline.htm" -ErrorAction SilentlyContinue
}

# 5) Ključi piškotka prijave (Prijava:Nacin = Obrazec): app pool potrebuje pravico pisanja
$kljuci = "$cilj\kljuci"
if (-not (Test-Path $kljuci)) { New-Item -ItemType Directory $kljuci | Out-Null }
icacls $kljuci /grant 'IIS_IUSRS:(OI)(CI)M' /T /Q | Out-Null

# 6) App pool AlwaysRunning, brez izklopa ob nedejavnosti (če je stran že nastavljena z nastavi-iis.ps1)
try {
    Import-Module WebAdministration -ErrorAction Stop
    $site = Get-Website | Where-Object { [Environment]::ExpandEnvironmentVariables($_.physicalPath).TrimEnd('\') -eq $cilj } | Select-Object -First 1
    if ($site) {
        $pool = "IIS:\AppPools\$($site.applicationPool)"
        Set-ItemProperty $pool -Name startMode -Value 'AlwaysRunning'
        Set-ItemProperty $pool -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
        Set-ItemProperty "IIS:\Sites\$($site.name)" -Name applicationDefaults.preloadEnabled -Value $true
    } else { Write-Host "Spletna stran s potjo $cilj še ni nastavljena: zaženite nastavi-iis.ps1." -ForegroundColor Yellow }
} catch { Write-Host "Nastavitev app poola ni uspela: $($_.Exception.Message)" -ForegroundColor Yellow }

# 7) Različica na portalu
if (Test-Path 'C:\Projekti\PortalKVS\osvezi-verzije.ps1') { & 'C:\Projekti\PortalKVS\osvezi-verzije.ps1' }

Write-Host 'Objavljeno. Odprite https://sputnik.kvs.local (ali https://lora:8461/).' -ForegroundColor Green
