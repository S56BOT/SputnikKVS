# Sputnik KVS: prijava zunanjih uporabnikov (brez računa v domeni) prek Admin KVS, kot v Tržnici.
# Predpogoj: v Admin KVS je portal s kodo SPUTNIK in njegov API ključ (Portali → Nov portal → Uredi → Generiraj nov API ključ).
# Zaženite v PowerShell kot skrbnik na lori:
#   powershell -ExecutionPolicy Bypass -File C:\Projekti\SputnikKVS\nastavi-adminkvs.ps1 -ApiKey '<ključ>' -SmtpHost '<smtp relay>'
# Brez -SmtpHost deluje vse razen »Pozabljeno geslo« (povezave ni mogoče poslati).
param(
    [Parameter(Mandatory)][string]$ApiKey,
    [string]$Url = 'https://adminkvs.kvs.local/',
    [string]$SmtpHost = '',
    [int]$SmtpPort = 25,
    [string]$Od = 'sputnik@kvs.local',
    [string]$AppUrl = 'https://sputnik.kvs.local'
)
$ErrorActionPreference = 'Stop'
$izvor = 'C:\Projekti\SputnikKVS'
$cilj  = 'C:\inetpub\SputnikKVS'

function Nastavi($obj, [string]$ime, $vrednost) {
    if ($obj.PSObject.Properties[$ime]) { $obj.$ime = $vrednost } else { $obj | Add-Member -NotePropertyName $ime -NotePropertyValue $vrednost }
}

$najdeno = $false
foreach ($pot in "$izvor\appsettings.Production.json", "$cilj\appsettings.Production.json") {
    if (-not (Test-Path $pot)) { continue }
    $najdeno = $true
    $j = Get-Content $pot -Raw -Encoding UTF8 | ConvertFrom-Json
    Nastavi $j 'AdminKvs' ([pscustomobject]@{ Url = $Url; ApiKey = $ApiKey })
    $smtp = if ($j.PSObject.Properties['Smtp']) { $j.Smtp } else { [pscustomobject]@{} }
    if ($SmtpHost) { Nastavi $smtp 'Host' $SmtpHost; Nastavi $smtp 'Port' $SmtpPort }
    Nastavi $smtp 'From' $Od
    Nastavi $j 'Smtp' $smtp
    $app = if ($j.PSObject.Properties['App']) { $j.App } else { [pscustomobject]@{} }
    Nastavi $app 'Url' $AppUrl
    Nastavi $j 'App' $app
    [IO.File]::WriteAllText($pot, ($j | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding $false))
    Write-Host "AdminKvs, Smtp in App:Url zapisani v $pot"
}
if (-not $najdeno) { throw "Ni appsettings.Production.json. Najprej zaženite objavi.ps1." }

# Zunanji uporabniki potrebujejo prijavno okno (Obrazec); zaposleni še vedno z AD geslom ali samodejno (računalnik v domeni).
& "$izvor\nastavi-prijavo.ps1" -Nacin Obrazec

# Preizkus API ključa
try {
    $null = Invoke-RestMethod -Uri ($Url.TrimEnd('/') + '/api/v1/settings') -Headers @{ 'X-Api-Key' = $ApiKey } -UseBasicParsing
    Write-Host 'Admin KVS: API ključ deluje.' -ForegroundColor Green
} catch {
    Write-Warning "Admin KVS ne sprejme ključa ali ni dosegljiv: $($_.Exception.Message)"
}
