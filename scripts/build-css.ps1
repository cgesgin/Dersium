<#
.SYNOPSIS
  Tailwind CSS çıktısını (wwwroot/css/app.css) tek seferlik üretir.
  Not: "dotnet build" bunu zaten otomatik yapar; bu betik yalnızca CSS'i ayrıca üretmek içindir.
.PARAMETER Minify
  Küçültülmüş (production) çıktı üretir.
#>
param([switch]$Minify)

. "$PSScriptRoot\common.ps1"
$tailwind = Assert-Tailwind

$twArgs = @('-i', $TailwindInput, '-o', $TailwindOutput)
if ($Minify) { $twArgs += '--minify' }

& $tailwind @twArgs
if ($LASTEXITCODE -ne 0) { throw "Tailwind derlemesi başarısız oldu (çıkış kodu $LASTEXITCODE)." }
Write-Host "CSS üretildi: $TailwindOutput"
