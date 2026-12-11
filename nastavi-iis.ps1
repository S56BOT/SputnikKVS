# Sputnik KVS: prva namestitev na IIS (računalnik lora) – app pool, spletna stran, https 8461, avtentikacija, požarni zid.
# Zaženite v PowerShell kot skrbnik PO prvem zagonu objavi.ps1 (mapa C:\inetpub\SputnikKVS mora obstajati):
#   powershell -ExecutionPolicy Bypass -File C:\Projekti\SputnikKVS\nastavi-iis.ps1
# Neobvezno: -Odtis <thumbprint>, -Port 8461, -Stran SputnikKVS. Varno za ponovni zagon.
param(
    [string]$Stran = 'SputnikKVS',
    [int]$Port = 8461,
    [string]$Pot = 'C:\inetpub\SputnikKVS',
    [string]$Domena = 'kvs.local',
    [string]$Odtis = ''
)
$ErrorActionPreference = 'Stop'
Import-Module WebAdministration
if (-not (Test-Path $Pot)) { throw "Mapa $Pot ne obstaja. Najprej zaženite objavi.ps1." }

# 1) App pool: No Managed Code, ApplicationPoolIdentity (na SQL nastopa kot KVS\LORA$), AlwaysRunning
$pool = "IIS:\AppPools\$Stran"
if (-not (Test-Path $pool)) { New-WebAppPool -Name $Stran | Out-Null; Write-Host "App pool $Stran ustvarjen." }
Set-ItemProperty $pool -Name managedRuntimeVersion -Value ''
Set-ItemProperty $pool -Name processModel.identityType -Value 'ApplicationPoolIdentity'
Set-ItemProperty $pool -Name startMode -Value 'AlwaysRunning'
Set-ItemProperty $pool -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)

# 2) Certifikat *.kvs.local
if ($Odtis) { $cert = Get-Item "Cert:\LocalMachine\My\$($Odtis -replace '\s','')" }
else {
    $cert = Get-ChildItem Cert:\LocalMachine\My | Where-Object {
        $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) -and "*.$Domena" -in $_.DnsNameList.Unicode
    } | Sort-Object NotAfter -Descending | Select-Object -First 1
}
if (-not $cert) { throw "Certifikat *.$Domena ni najden v LocalMachine\My. Zaženite nastavi-certifikat-kvs.ps1 ali podajte -Odtis." }
Write-Host "Certifikat: $($cert.Subject), velja do $($cert.NotAfter.ToString('d. M. yyyy'))"

# 3) Spletna stran z vezavo https na vratih $Port
if (-not (Get-Website -Name $Stran)) {
    $zasedena = Get-WebBinding | Where-Object { $_.bindingInformation -like "*:$Port`:*" }
    if ($zasedena) {
        $prosta = $Port + 1
        while (Get-WebBinding | Where-Object { $_.bindingInformation -like "*:$prosta`:*" }) { $prosta++ }
        throw "Vrata $Port že uporablja druga spletna stran ($($zasedena.ItemXPath)). Prva prosta: $prosta. Zaženite znova z -Port $prosta."
    }
    New-Website -Name $Stran -PhysicalPath $Pot -ApplicationPool $Stran -Port $Port -Ssl -IPAddress '*' | Out-Null
    Write-Host "Spletna stran $Stran ustvarjena."
} else {
    Set-ItemProperty "IIS:\Sites\$Stran" -Name physicalPath -Value $Pot
    Set-ItemProperty "IIS:\Sites\$Stran" -Name applicationPool -Value $Stran
    if (-not (Get-WebBinding -Name $Stran -Protocol https -Port $Port)) {
        New-WebBinding -Name $Stran -Protocol https -Port $Port -IPAddress '*' -SslFlags 0
    }
}
Get-WebBinding -Name $Stran -Protocol http -ErrorAction SilentlyContinue | Where-Object { $_.bindingInformation -eq '*:80:' } |
    ForEach-Object { Remove-WebBinding -Name $Stran -Protocol http -Port 80 -IPAddress '*' }
Set-ItemProperty "IIS:\Sites\$Stran" -Name applicationDefaults.preloadEnabled -Value $true
Remove-Item "IIS:\SslBindings\0.0.0.0!$Port" -ErrorAction SilentlyContinue
(Get-WebBinding -Name $Stran -Protocol https -Port $Port).AddSslCertificate($cert.Thumbprint, 'My')

# 4) Avtentikacija po načinu prijave (Prijava:Nacin v appsettings.Production.json, privzeto Windows)
$nacin = 'Windows'
$prod = 'C:\Projekti\SputnikKVS\appsettings.Production.json'
if (Test-Path $prod) {
    try { $j = Get-Content $prod -Raw -Encoding UTF8 | ConvertFrom-Json; if ($j.Prijava.Nacin) { $nacin = $j.Prijava.Nacin } } catch { }
}
& (Join-Path $PSScriptRoot 'nastavi-prijavo.ps1') -Nacin $nacin -Stran $Stran

# 5) Požarni zid
foreach ($v in $Port, 443) {
    $pravilo = "SputnikKVS $v"
    if (-not (Get-NetFirewallRule -DisplayName $pravilo -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName $pravilo -Direction Inbound -Protocol TCP -LocalPort $v -Action Allow | Out-Null
    }
}

# 6) Ponovni zagon
if ((Get-WebAppPoolState -Name $Stran).Value -eq 'Started') { Stop-WebAppPool -Name $Stran; Start-Sleep -Seconds 3 }
Start-WebAppPool -Name $Stran
Start-Website -Name $Stran -ErrorAction SilentlyContinue
Write-Host "Končano. Preizkus: https://lora:$Port/zdravje (mora vrniti ""OK""). Naslednji korak: nastavi-https.ps1" -ForegroundColor Green
