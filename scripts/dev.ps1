<#
.SYNOPSIS
  Geliştirme modu: uygulamayı "dotnet watch" ile, Tailwind CSS'i izleme (watch)
  modunda birlikte çalıştırır. Adres: http://localhost:5041 — Durdurmak için Ctrl+C.
#>
. "$PSScriptRoot\common.ps1"
$tailwind = Assert-Tailwind

Write-Host 'Tailwind izleme modu başlatılıyor...'
$twProcess = Start-Process -FilePath $tailwind -NoNewWindow -PassThru -ArgumentList @(
    '-i', "`"$TailwindInput`"", '-o', "`"$TailwindOutput`"", '--watch=always')

# CSS'i Tailwind izleyicisi ürettiği için derleme sırasındaki Tailwind adımı atlanır
# (MSBuild ortam değişkenlerini özellik olarak okur).
$env:SkipTailwind = 'true'
try {
    dotnet watch --project $ProjectFile run --launch-profile http
}
finally {
    Remove-Item Env:\SkipTailwind -ErrorAction SilentlyContinue
    if (-not $twProcess.HasExited) { Stop-Process -Id $twProcess.Id -Force }
}
