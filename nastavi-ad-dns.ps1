# Sputnik KVS: AD skupina skrbnikov in DNS zapis (enkrat). Zaženite kot skrbnik domene na DC ali računalniku z RSAT:
#   powershell -ExecutionPolicy Bypass -File nastavi-ad-dns.ps1 -Skrbniki borut.hocevar
#   neobvezno: -OU "OU=Skupine,DC=kvs,DC=local"  -DnsStreznik KVS-DC1  -SPN  -BrezDns
# Varno za ponovni zagon.
param(
    [string]$OU = '',
    [string]$DnsStreznik = '',
    [string]$Cilj = 'lora.kvs.local',
    [string]$Ime = 'sputnik',
    [string[]]$Skrbniki = @(),
    [switch]$SPN,
    [switch]$BrezDns
)
$ErrorActionPreference = 'Stop'
Import-Module ActiveDirectory
$domena = Get-ADDomain
if (-not $OU) { $OU = $domena.UsersContainer }
$cona = $domena.DNSRoot
if (-not $DnsStreznik) { $DnsStreznik = $domena.PDCEmulator }

# 1) AD skupina (globalna, varnostna). Ime = SamAccountName; aplikacija preverja KVS\SPUTNIK_Skrbniki.
$s = 'SPUTNIK_Skrbniki'
if (Get-ADGroup -Filter "SamAccountName -eq '$s'" -ErrorAction SilentlyContinue) { Write-Host "Skupina $s že obstaja." }
else {
    New-ADGroup -Name $s -SamAccountName $s -GroupScope Global -GroupCategory Security -Path $OU -Description 'Sputnik KVS: skrbniki (razpis dogodkov, ročna razporeditev prevozov, dnevnik)'
    Write-Host "Skupina $s ustvarjena v $OU." -ForegroundColor Green
}
if ($Skrbniki.Count) { Add-ADGroupMember -Identity $s -Members $Skrbniki; Write-Host "Skrbniki: $($Skrbniki -join ', ')" }

# 2) DNS: CNAME sputnik -> lora.kvs.local
if (-not $BrezDns) {
    Import-Module DnsServer
    $obst = Get-DnsServerResourceRecord -ComputerName $DnsStreznik -ZoneName $cona -Name $Ime -ErrorAction SilentlyContinue
    if ($obst) { Write-Host "DNS $Ime.$cona že obstaja ($($obst.RecordType))." }
    else {
        Add-DnsServerResourceRecordCName -ComputerName $DnsStreznik -ZoneName $cona -Name $Ime -HostNameAlias $Cilj
        Write-Host "DNS CNAME $Ime.$cona -> $Cilj dodan." -ForegroundColor Green
    }
}

# 3) SPN za Kerberos na računu lore
if ($SPN) {
    $racun = (Get-ADComputer ($Cilj.Split('.')[0])).SamAccountName
    setspn -S "HTTP/$Ime.$cona" "$($domena.NetBIOSName)\$racun"
}
Write-Host "Preizkus: Resolve-DnsName $Ime.$cona. Člani dobijo skupino ob naslednji prijavi v Windows." -ForegroundColor Cyan
