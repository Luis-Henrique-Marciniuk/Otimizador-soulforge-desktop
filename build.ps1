$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Root = $PSScriptRoot
$WebView2Version = '1.0.4402.50'
$PackagesDir = Join-Path $Root '.packages'
$PackageDir = Join-Path $PackagesDir "Microsoft.Web.WebView2.$WebView2Version"
$NupkgPath = Join-Path $PackagesDir "Microsoft.Web.WebView2.$WebView2Version.nupkg"
$SrcDir = Join-Path $Root 'src'
$DistDir = Join-Path $Root 'dist'
$FxDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$Csc = Join-Path $FxDir 'csc.exe'

if (-not (Test-Path -LiteralPath $Csc)) {
    throw "Compilador csc.exe do .NET Framework 4.8 não encontrado em: $Csc"
}

Write-Host "==> Preparando pacote Microsoft.Web.WebView2 $WebView2Version"
if (-not (Test-Path -LiteralPath $PackagesDir)) {
    New-Item -ItemType Directory -Path $PackagesDir -Force | Out-Null
}

if (-not (Test-Path -LiteralPath $PackageDir)) {
    if (-not (Test-Path -LiteralPath $NupkgPath)) {
        $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$WebView2Version/microsoft.web.webview2.$WebView2Version.nupkg"
        Write-Host "    Baixando: $url"
        Invoke-WebRequest -Uri $url -OutFile $NupkgPath -UseBasicParsing
    }

    Write-Host "    Extraindo para: $PackageDir"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($NupkgPath, $PackageDir)
}

$LibDir = Join-Path $PackageDir 'lib\net462'
if (-not (Test-Path -LiteralPath $LibDir)) {
    $LibDir = Join-Path $PackageDir 'lib\net45'
}

$CoreDll = Join-Path $LibDir 'Microsoft.Web.WebView2.Core.dll'
$WinFormsDll = Join-Path $LibDir 'Microsoft.Web.WebView2.WinForms.dll'
$LoaderDll = Join-Path $PackageDir 'runtimes\win-x64\native\WebView2Loader.dll'

$Dlls = @($CoreDll, $WinFormsDll, $LoaderDll)

Write-Host "==> Validando assinaturas Authenticode da Microsoft"
foreach ($dll in $Dlls) {
    if (-not (Test-Path -LiteralPath $dll)) {
        throw "DLL esperada não encontrada no pacote: $dll"
    }

    $sig = Get-AuthenticodeSignature -FilePath $dll
    $subject = if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { '(sem certificado)' }
    $name = Split-Path -Leaf $dll
    Write-Host "    $name -> Status=$($sig.Status) | Signer=$subject"

    if ($sig.Status -ne 'Valid' -or $subject -notmatch 'CN=Microsoft Corporation') {
        throw "Assinatura inválida ou não-Microsoft para '$dll': Status=$($sig.Status), Signer=$subject"
    }
}

Write-Host "==> Preparando pasta dist\"
if (-not (Test-Path -LiteralPath $DistDir)) {
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null
}

foreach ($dll in $Dlls) {
    Copy-Item -LiteralPath $dll -Destination $DistDir -Force
}

$Sources = @(Get-ChildItem -LiteralPath $SrcDir -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
if ($Sources.Count -eq 0) {
    throw "Nenhum arquivo .cs encontrado em: $SrcDir"
}

$OutExe = Join-Path $DistDir 'OtimizadorSoulForge.exe'
$Refs = @(
    (Join-Path $FxDir 'System.dll'),
    (Join-Path $FxDir 'System.Core.dll'),
    (Join-Path $FxDir 'System.Drawing.dll'),
    (Join-Path $FxDir 'System.Windows.Forms.dll'),
    (Join-Path $FxDir 'System.Net.Http.dll'),
    (Join-Path $FxDir 'System.Web.Extensions.dll'),
    (Join-Path $DistDir 'Microsoft.Web.WebView2.Core.dll'),
    (Join-Path $DistDir 'Microsoft.Web.WebView2.WinForms.dll')
)

$CscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/warn:4',
    '/utf8output',
    "/out:$OutExe"
)
foreach ($r in $Refs) {
    $CscArgs += "/reference:$r"
}
$CscArgs += $Sources

Write-Host "==> Compilando $($Sources.Count) arquivo(s) para $OutExe"
& $Csc @CscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Falha na compilação (csc.exe retornou código $LASTEXITCODE)."
}

Write-Host "==> Copiando optimizer.user.js e update-source.txt para dist\"
Copy-Item -LiteralPath (Join-Path $Root 'optimizer.user.js') -Destination $DistDir -Force
Copy-Item -LiteralPath (Join-Path $Root 'update-source.txt') -Destination $DistDir -Force

Write-Host "==> Build concluído com sucesso: $OutExe"
Get-ChildItem -LiteralPath $DistDir | Select-Object Name, Length | Format-Table -AutoSize
