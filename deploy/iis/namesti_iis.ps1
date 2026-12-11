<#
  Sputnik KVS – priprava IIS (enkratno)
  Zaženi v PowerShell kot administrator NA SPLETNEM STREŽNIKU.
  Predpogoj: IIS (Web-Server) in ASP.NET Core 10 Hosting Bundle.
  Varno za ponovni zagon.
#>
param(
    [string]$Ime = 'SputnikKVS',
    [string]$Pot = 'C:\inetpub\SputnikKVS',
    [int]$Port = 80,
    [string]$HostName = ''          # npr. 'prevozi.kvs.local'; prazno = vsi naslovi
)
$ErrorActionPreference = 'Stop'

# 1) ASP.NET Core Module (Hosting Bundle)
$ancm = Join-Path $env:ProgramFiles 'IIS\Asp.Net Core Module\V2\aspnetcorev2.dll'
if (-not (Test-Path $ancm)) {
    throw 'Manjka ASP.NET Core Hosting Bundle 10. Namesti ga (https://dotnet.microsoft.com/download/dotnet/10.0) in ponovno zaženi skripto.'
}
$runtimes = & "$env:ProgramFiles\dotnet\dotnet.exe" --list-runtimes
if (-not ($runtimes -match '^Microsoft\.AspNetCore\.App 10\.')) {
    throw 'Hosting Bundle je nameščen, a manjka runtime Microsoft.AspNetCore.App 10.x.'
}
Write-Host 'Hosting Bundle 10: OK' -ForegroundColor Green

Import-Module WebAdministration

# 2) Mapa
if (-not (Test-Path $Pot)) { New-Item -ItemType Directory -Path $Pot | Out-Null }
Write-Host "Mapa: $Pot"

# 3) Aplikacijski bazen (brez .NET CLR, ApplicationPoolIdentity, profil za ključe piškotkov)
$poolPath = "IIS:\AppPools\$Ime"
if (-not (Test-Path $poolPath)) { New-WebAppPool -Name $Ime | Out-Null }
Set-ItemProperty $poolPath -Name managedRuntimeVersion -Value ''
Set-ItemProperty $poolPath -Name processModel.identityType -Value ApplicationPoolIdentity
Set-ItemProperty $poolPath -Name processModel.loadUserProfile -Value $true
Set-ItemProperty $poolPath -Name startMode -Value AlwaysRunning
Write-Host "Aplikacijski bazen: $Ime"

# 4) Pravice branja na mapo za identiteto bazena
$acl = Get-Acl $Pot
$rule = New-Object System.Security.AccessControl.FileSystemAccessRule("IIS AppPool\$Ime", 'ReadAndExecute', 'ContainerInherit,ObjectInherit', 'None', 'Allow')
$acl.SetAccessRule($rule)
Set-Acl $Pot $acl

# 5) Spletno mesto
if (-not (Get-Website -Name $Ime -ErrorAction SilentlyContinue)) {
    New-Website -Name $Ime -PhysicalPath $Pot -ApplicationPool $Ime -Port $Port -HostHeader $HostName | Out-Null
    Write-Host "Spletno mesto ustvarjeno: $Ime (port $Port, host '$HostName')"
} else {
    Set-ItemProperty "IIS:\Sites\$Ime" -Name physicalPath -Value $Pot
    Set-ItemProperty "IIS:\Sites\$Ime" -Name applicationPool -Value $Ime
    Write-Host "Spletno mesto že obstaja: $Ime"
}

Write-Host ''
Write-Host "Računalniški račun za SQL (02_pravice.sql): $env:USERDOMAIN\$env:COMPUTERNAME`$" -ForegroundColor Yellow
