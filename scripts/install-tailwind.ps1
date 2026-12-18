<#
.SYNOPSIS
  Tailwind CSS standalone CLI'yi proje içine (tools/bin, git'e eklenmez) indirir.
.DESCRIPTION
  Sistem genelinde hiçbir şey kurmaz. İndirilen dosyanın SHA-256 özeti,
  resmi sürümdeki sha256sums.txt ile doğrulanır.
#>
. "$PSScriptRoot\common.ps1"

$asset  = Get-TailwindAssetName
$target = Get-TailwindPath

if (Test-Path $target) {
    Write-Host "Tailwind CLI zaten kurulu: $target"
    & $target --help | Select-Object -First 1
    return
}

$baseUrl = "https://github.com/tailwindlabs/tailwindcss/releases/download/$TailwindVersion"
New-Item -ItemType Directory -Force -Path $ToolsDir | Out-Null
$tmp = "$target.download"

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$ProgressPreference = 'SilentlyContinue'   # Windows PowerShell 5.1'de indirmeyi ciddi hızlandırır

Write-Host "İndiriliyor: $asset ($TailwindVersion)"
Invoke-WebRequest -Uri "$baseUrl/$asset" -OutFile $tmp -UseBasicParsing

$sums = (Invoke-WebRequest -Uri "$baseUrl/sha256sums.txt" -UseBasicParsing).Content
# Windows PowerShell 5.1, octet-stream yanıtlarını byte[] olarak döndürür.
if ($sums -is [byte[]]) { $sums = [System.Text.Encoding]::UTF8.GetString($sums) }
$line = ($sums -split "`n") | Where-Object { $_ -match "\s\.?/?$([regex]::Escape($asset))\s*$" } | Select-Object -First 1
if (-not $line) { Remove-Item $tmp -Force; throw "sha256sums.txt içinde $asset bulunamadı." }
$expected = ($line -split '\s+')[0].ToLowerInvariant()
$actual   = (Get-FileHash -Algorithm SHA256 -Path $tmp).Hash.ToLowerInvariant()

if ($expected -ne $actual) {
    Remove-Item $tmp -Force
    throw "SHA-256 doğrulaması başarısız! Beklenen $expected, bulunan $actual"
}

Move-Item -Force $tmp $target
if ($env:OS -ne 'Windows_NT') { chmod +x $target }
Write-Host "Kuruldu ve doğrulandı: $target"
