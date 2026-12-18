<#
.SYNOPSIS
  Uygulamayı yerelde çalıştırır (izleme modu olmadan).
  Derleme sırasında Tailwind CSS otomatik üretilir. Adres: http://localhost:5041
#>
. "$PSScriptRoot\common.ps1"

dotnet run --project $ProjectFile --launch-profile http
