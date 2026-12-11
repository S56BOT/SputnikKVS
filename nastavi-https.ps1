# Sputnik KVS: naslov https://sputnik.kvs.local na IIS (lora): dodatna vezava 443 z imenom gostitelja in SNI, certifikat *.kvs.local.
# Zaženite v PowerShell kot skrbnik na lora:
#   powershell -ExecutionPolicy Bypass -File C:\Projekti\SputnikKVS\nastavi-https.ps1
# Varno za ponovni zagon.
param(
    [string]$Ime = 'sputnik.kvs.local',
    [string]$Stran = 'SputnikKVS',
    [string]$Domena = 'kvs.local',
    [string]$Odtis = ''
)
$ErrorActionPreference = 'Stop'
Import-Module WebAdministration
if (-not (Get-Website -Name $Stran)) { throw "Spletne strani '$Stran' v IIS ni. Najprej nastavi-iis.ps1." }
if ($Odtis) { $cert = Get-Item "Cert:\LocalMachine\My\$($Odtis -replace '\s','')" }
else {
    $cert = Get-ChildItem Cert:\LocalMachine\My | Where-Object {
        $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) -and "*.$Domena" -in $_.DnsNameList.Unicode
    } | Sort-Object NotAfter -Descending | Select-Object -First 1
}
if (-not $cert) { throw "Certifikat *.$Domena ni najden. Zaženite nastavi-certifikat-kvs.ps1 ali podajte -Odtis." }

$drugje = Get-WebBinding -Protocol https -Port 443 -HostHeader $Ime | Where-Object { $_.ItemXPath -notmatch "@name='$Stran'" }
if ($drugje) { throw "Ime $Ime na vratih 443 že uporablja druga spletna stran ($($drugje.ItemXPath))." }
if (-not (Get-WebBinding -Name $Stran -Protocol https -Port 443 -HostHeader $Ime)) {
    New-WebBinding -Name $Stran -Protocol https -Port 443 -IPAddress '*' -HostHeader $Ime -SslFlags 1
}
Remove-Item "IIS:\SslBindings\!443!$Ime" -ErrorAction SilentlyContinue
(Get-WebBinding -Name $Stran -Protocol https -Port 443 -HostHeader $Ime).AddSslCertificate($cert.Thumbprint, 'My')
Restart-WebAppPool -Name (Get-Item "IIS:\Sites\$Stran").applicationPool
Write-Host "Vezava https://$Ime (443, SNI) nastavljena. Preizkus: https://$Ime/zdravje" -ForegroundColor Green
