# Compila ApriP7M.ShellMenu.dll: la voce "Converti in PDF con Apri P7M" nel
# menu breve del tasto destro di Windows 11 (versione Store). Vedi
# src\ApriP7M.ShellMenu\ShellMenu.cpp.
#
# Serve Visual Studio con il compilatore C++ (componente "MSVC ... x64/x86
# build tools" e un Windows SDK). La DLL usa la libreria C++ statica (/MT):
# nel pacchetto non serve il runtime di Visual C++.
#
# Il progetto dell'app la include nel pacchetto se esiste
# (src\ApriP7M.ShellMenu\bin\x64\ApriP7M.ShellMenu.dll).

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $repoRoot 'src\ApriP7M.ShellMenu'
$outDir = Join-Path $srcDir 'bin\x64'
$objDir = Join-Path $srcDir 'obj\x64'
$dll = Join-Path $outDir 'ApriP7M.ShellMenu.dll'

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) {
    throw 'vswhere.exe non trovato: serve Visual Studio con il compilatore C++.'
}

$vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if ([string]::IsNullOrWhiteSpace($vsPath)) {
    throw 'Compilatore C++ non installato: in Visual Studio Installer aggiungi "Sviluppo di applicazioni desktop con C++" (o almeno MSVC x64/x86 e un Windows SDK).'
}

$vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'
if (-not (Test-Path -LiteralPath $vcvars)) {
    throw "vcvars64.bat non trovato in $vsPath."
}

New-Item -ItemType Directory -Force -Path $outDir, $objDir | Out-Null

$cpp = Join-Path $srcDir 'ShellMenu.cpp'
$def = Join-Path $srcDir 'ShellMenu.def'
# /Zi + /DEBUG: il PDB resta in obj\x64 (non va nel pacchetto) e serve a leggere
# un eventuale crash di dllhost. /OPT:REF,ICF: con /DEBUG vanno chiesti a parte.
$cl = "cl /nologo /std:c++17 /O2 /Zi /EHsc /MT /W4 /WX /permissive- /guard:cf /DUNICODE /D_UNICODE " +
      "/Fo`"$objDir\\`" /Fd`"$objDir\\`" /LD `"$cpp`" " +
      "/link /NOLOGO /DEF:`"$def`" /OUT:`"$dll`" /IMPLIB:`"$objDir\ApriP7M.ShellMenu.lib`" " +
      "/DEBUG /PDB:`"$objDir\ApriP7M.ShellMenu.pdb`" /OPT:REF /OPT:ICF " +
      "/DYNAMICBASE /NXCOMPAT /GUARD:CF /CETCOMPAT"

# vcvars cerca vswhere nel PATH: senza, stampa un errore innocuo.
$env:PATH = (Split-Path -Parent $vswhere) + ';' + $env:PATH
cmd.exe /d /s /c "`"$vcvars`" >nul && $cl"
if ($LASTEXITCODE -ne 0) {
    throw "Compilazione di ApriP7M.ShellMenu.dll non riuscita (codice $LASTEXITCODE)."
}

Get-Item -LiteralPath $dll | Select-Object FullName, Length, LastWriteTime
