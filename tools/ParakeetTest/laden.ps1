# Laedt das Parakeet-Ultra-INT8-Modell (Drittanbieter-Export) nach models\.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # sonst ist der Download in PowerShell 5.1 sehr langsam

$repo = 'chrmongeau/sherpa-onnx-nemo-parakeet-ultra-int8'
$ziel = Join-Path $PSScriptRoot 'models'

$alle = Invoke-RestMethod "https://huggingface.co/api/models/$repo/tree/main?recursive=true"
$dateien = @($alle | Where-Object { $_.type -eq 'file' -and $_.path -match '\.(onnx|data|weights|txt|vocab|model|wav)$' })
$mb = ($dateien | Measure-Object size -Sum).Sum / 1MB
Write-Host ("{0} Dateien, {1:N0} MB von huggingface.co/{2}" -f $dateien.Count, $mb, $repo)

foreach ($d in $dateien) {
    $pfad = Join-Path $ziel $d.path
    if ((Test-Path $pfad) -and (Get-Item $pfad).Length -eq $d.size) { continue }
    New-Item -ItemType Directory -Force (Split-Path $pfad) | Out-Null
    Write-Host ("  lade {0} ({1:N1} MB)" -f $d.path, ($d.size / 1MB))
    Invoke-WebRequest "https://huggingface.co/$repo/resolve/main/$($d.path)" -OutFile "$pfad.part" -UseBasicParsing
    if ((Get-Item "$pfad.part").Length -ne $d.size) { throw "Groesse falsch: $($d.path)" }
    Move-Item -Force "$pfad.part" $pfad
}
Write-Host 'Fertig.'
