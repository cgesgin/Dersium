# Ortak yollar ve sürümler. Diğer betikler tarafından ". $PSScriptRoot\common.ps1" ile yüklenir.
# Windows PowerShell 5.1 ve PowerShell 7+ ile uyumludur.

$ErrorActionPreference = 'Stop'

$RepoRoot       = Split-Path -Parent $PSScriptRoot
$ProjectDir     = Join-Path $RepoRoot 'src\SchoolPlatform'
$ProjectFile    = Join-Path $ProjectDir 'SchoolPlatform.csproj'
$TailwindInput  = Join-Path $ProjectDir 'Styles\app.css'
$TailwindOutput = Join-Path $ProjectDir 'wwwroot\css\app.css'
$ToolsDir       = Join-Path $RepoRoot 'tools\bin'

# Tailwind sürümü tek bir yerde tanımlıdır: SchoolPlatform.csproj → <TailwindVersion>
$TailwindVersion = ([xml](Get-Content -Raw $ProjectFile)).Project.PropertyGroup |
    Where-Object { $_.TailwindVersion } | Select-Object -First 1 -ExpandProperty TailwindVersion

function Get-TailwindAssetName {
    if ($env:OS -eq 'Windows_NT') {
        $arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
        if ($arch -ne 'x64') { throw "Tailwind standalone CLI için Windows '$arch' desteklenmiyor (yalnızca x64)." }
        return 'tailwindcss-windows-x64.exe'
    }
    $arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    $os   = if ($IsMacOS) { 'macos' } else { 'linux' }
    return "tailwindcss-$os-$arch"
}

function Get-TailwindPath {
    $ext = [System.IO.Path]::GetExtension((Get-TailwindAssetName))
    return Join-Path $ToolsDir ("tailwindcss-$TailwindVersion" + $ext)
}

function Assert-Tailwind {
    $path = Get-TailwindPath
    if (-not (Test-Path $path)) {
        throw "Tailwind CLI bulunamadı ($path). Önce şu komutu çalıştırın: .\scripts\install-tailwind.ps1"
    }
    return $path
}
