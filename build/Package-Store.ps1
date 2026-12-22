$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$storeDir = Join-Path $repoRoot 'artifacts\store'
$msixOut = Join-Path $repoRoot 'artifacts\Apri P7M x64.msix'
$uploadOut = Join-Path $repoRoot 'artifacts\Apri P7M StoreUpload x64.msixupload'

Set-Location $repoRoot

# Voce del tasto destro nel menu breve di Windows 11 (DLL C++ dichiarata nel
# manifesto): senza, il pacchetto si installerebbe con una voce che non funziona.
& (Join-Path $PSScriptRoot 'Build-ShellMenu.ps1')

# Self-contained: lo Store NON installa .NET per conto dell'app. Senza
# runtime incluso, sui PC senza .NET 10 l'app chiede di installare il
# Desktop Runtime al primo avvio.
dotnet publish src\ApriP7M.App\ApriP7M.App.csproj `
    -c Release `
    -p:Platform=x64 `
    -r win-x64 `
    --self-contained true `
    -p:UapAppxPackageBuildMode=StoreUpload `
    -p:AppxBundle=Never `
    -p:AppxPackageSigningEnabled=false `
    -p:AppxSymbolPackageEnabled=false `
    -p:DebugType=portable `
    -o $storeDir

# Senza questo controllo un errore di pacchettizzazione passava inosservato e
# lo script copiava il pacchetto della volta prima come se fosse nuovo.
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish non è riuscito (codice $LASTEXITCODE): pacchetto per lo Store non creato."
}

$msix = Get-ChildItem src\ApriP7M.App\AppPackages -Recurse -Filter *.msix |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

$upload = Get-ChildItem src\ApriP7M.App\AppPackages -Recurse -Filter *.msixupload |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($null -eq $msix) {
    throw 'Pacchetto MSIX non trovato.'
}

if ($null -eq $upload) {
    throw 'Pacchetto MSIXUPLOAD non trovato.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$pkg = [System.IO.Compression.ZipFile]::OpenRead($msix.FullName)
try {
    if (-not ($pkg.Entries | Where-Object { $_.FullName -eq 'ApriP7M.ShellMenu.dll' })) {
        throw "Il pacchetto non contiene ApriP7M.ShellMenu.dll: la voce del tasto destro nel menu breve non funzionerebbe."
    }
}
finally {
    $pkg.Dispose()
}

Copy-Item -LiteralPath $msix.FullName -Destination $msixOut -Force
Copy-Item -LiteralPath $upload.FullName -Destination $uploadOut -Force

# Simboli per lo Store. La creazione automatica (AppxSymbolPackageEnabled)
# richiede strumenti di Visual Studio (mspdbcmf.exe) che con la sola riga di
# comando dotnet mancano, e fallisce. Il file .appxsym è un archivio con i PDB
# dell'app: lo costruiamo noi e lo aggiungiamo al .msixupload. Va solo a
# Microsoft: serve a collegare i crash al punto del codice, altrimenti nel
# Partner Center restano "Uncategorized".
$pdbs = Get-ChildItem -LiteralPath $storeDir -Filter 'ApriP7M.*.pdb'
if ($pdbs.Count -lt 3) {
    throw "PDB dell'app non trovati in $storeDir (servono ApriP7M.App, ApriP7M.Core, ApriP7M.Store)."
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$symName = [System.IO.Path]::GetFileNameWithoutExtension($msix.Name) + '.appxsym'
$symPath = Join-Path $repoRoot "artifacts\$symName"
if (Test-Path -LiteralPath $symPath) {
    Remove-Item -LiteralPath $symPath -Force
}
$sym = [System.IO.Compression.ZipFile]::Open($symPath, 'Create')
try {
    foreach ($pdb in $pdbs) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($sym, $pdb.FullName, $pdb.Name) | Out-Null
    }
}
finally {
    $sym.Dispose()
}

$zip = [System.IO.Compression.ZipFile]::Open($uploadOut, 'Update')
try {
    $zip.Entries | Where-Object { $_.Name -like '*.appxsym' } | ForEach-Object { $_.Delete() }
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $symPath, $symName) | Out-Null
}
finally {
    $zip.Dispose()
}
Remove-Item -LiteralPath $symPath -Force

$check = [System.IO.Compression.ZipFile]::OpenRead($uploadOut)
try {
    if (-not ($check.Entries | Where-Object { $_.Name -like '*.appxsym' })) {
        throw "Il .msixupload non contiene i simboli (.appxsym): i crash nello Store resterebbero 'Uncategorized'."
    }
}
finally {
    $check.Dispose()
}
Write-Host "Simboli inclusi nel pacchetto per lo Store ($($pdbs.Count) PDB)."

Get-Item -LiteralPath $msixOut, $uploadOut | Select-Object FullName, Length, LastWriteTime
