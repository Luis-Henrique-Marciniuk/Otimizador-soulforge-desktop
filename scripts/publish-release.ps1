param(
    [ValidateSet('auto', 'patch', 'minor', 'major')]
    [string]$Bump = 'auto',
    [string]$Version = '',
    [string]$Message = '',
    [switch]$IncludeWorkflow,
    [switch]$Push,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$versionPath = Join-Path $repoRoot 'VERSION'
$optimizerPath = Join-Path $repoRoot 'optimizer.user.js'
$genVersionPath = Join-Path $repoRoot 'src\GeneratedVersion.cs'
$distOptPath = Join-Path $repoRoot 'dist\optimizer.user.js'
$buildPath = Join-Path $repoRoot 'build.ps1'
$updateSourcePath = Join-Path $repoRoot 'update-source.txt'
$workflowRelPath = '.github/workflows/release.yml'

foreach ($req in @($versionPath, $optimizerPath, $buildPath, $updateSourcePath)) {
    if (-not (Test-Path -LiteralPath $req)) {
        throw "Arquivo obrigatorio nao encontrado: $req"
    }
}

$expectedRepo = 'Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop'
$actualRepo = (Get-Content -LiteralPath $updateSourcePath -Raw -Encoding UTF8).Trim()
if ($actualRepo -ne $expectedRepo) {
    throw "update-source.txt inesperado: '$actualRepo' (esperado: '$expectedRepo')."
}

$branch = (& git branch --show-current).Trim()
if ([string]::IsNullOrWhiteSpace($branch)) {
    throw "HEAD destacado (detached HEAD). Faca checkout de uma branch antes de publicar."
}

$updateSourceDiff = & git diff -- 'update-source.txt'
if ($updateSourceDiff) {
    throw "update-source.txt foi modificado. Reverta antes de publicar."
}

if (-not $IncludeWorkflow) {
    $wfDiff = & git diff -- $workflowRelPath
    if ($wfDiff) {
        Write-Host "[Aviso] $workflowRelPath possui alteracoes locais e NAO sera incluido (use -IncludeWorkflow para incluir)."
    }
}

function Compare-SemVer {
    param([string]$A, [string]$B)
    $pa = $A.Split('.') | ForEach-Object { [int]$_ }
    $pb = $B.Split('.') | ForEach-Object { [int]$_ }
    for ($i = 0; $i -lt 3; $i++) {
        if ($pa[$i] -ne $pb[$i]) {
            return [Math]::Sign($pa[$i] - $pb[$i])
        }
    }
    return 0
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$currentVersion = (Get-Content -LiteralPath $versionPath -Raw -Encoding UTF8).Trim()
if ($currentVersion -notmatch '^(\d+)\.(\d+)\.(\d+)$') {
    throw "Versao atual em VERSION ('$currentVersion') nao esta no formato SemVer X.Y.Z."
}

$maj = [int]$Matches[1]
$min = [int]$Matches[2]
$pat = [int]$Matches[3]

$resolvedBump = $Bump
$bumpReason = "solicitado manualmente (-Bump $Bump)"

if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $cleanTarget = $Version.Trim().TrimStart('v', 'V')
    if ($cleanTarget -notmatch '^\d+\.\d+\.\d+$') {
        throw "Parametro -Version invalido: '$Version'. Use o formato X.Y.Z."
    }
    $nextVersion = $cleanTarget
    $resolvedBump = 'explicit'
    $bumpReason = "definido explicitamente (-Version $cleanTarget)"
} else {
    if ($Bump -eq 'auto') {
        $lastTag = (& git describe --tags --abbrev=0 --match 'v*' 2>$null)
        if ($LASTEXITCODE -ne 0) {
            $lastTag = ''
        } else {
            $lastTag = "$lastTag".Trim()
        }

        $commitText = ''
        if (-not [string]::IsNullOrWhiteSpace($lastTag)) {
            $commitText = ((& git log "$lastTag..HEAD" --format='%s%n%b') -join "`n")
        } else {
            $commitText = ((& git log -n 20 --format='%s%n%b') -join "`n")
        }

        if (-not [string]::IsNullOrWhiteSpace($Message)) {
            $commitText = $Message.Trim() + "`n" + $commitText
        }

        if ($commitText -match '(?m)(BREAKING CHANGE:|^[a-z]+(\([^)]+\))?!:)') {
            $resolvedBump = 'major'
            $bumpReason = "auto: detectado BREAKING CHANGE / '!:'"
        } elseif ($commitText -match '(?m)^feat(\([^)]+\))?:') {
            $resolvedBump = 'minor'
            $bumpReason = "auto: detectado commit 'feat:'"
        } elseif ($commitText -match '(?m)^fix(\([^)]+\))?:') {
            $resolvedBump = 'patch'
            $bumpReason = "auto: detectado commit 'fix:'"
        } else {
            $resolvedBump = 'patch'
            $bumpReason = "auto: fallback padrao 'patch'"
        }
    }

    switch ($resolvedBump) {
        'major' { $nextVersion = "{0}.0.0" -f ($maj + 1) }
        'minor' { $nextVersion = "{0}.{1}.0" -f $maj, ($min + 1) }
        'patch' { $nextVersion = "{0}.{1}.{2}" -f $maj, $min, ($pat + 1) }
    }
}

if ((Compare-SemVer $nextVersion $currentVersion) -le 0) {
    throw "A proxima versao ($nextVersion) precisa ser estritamente maior que a versao atual ($currentVersion)."
}

$tag = "v$nextVersion"
$commitMsg = if ([string]::IsNullOrWhiteSpace($Message)) { "chore(release): $tag" } else { $Message.Trim() }

$existingTag = & git tag -l $tag
if ($existingTag) {
    throw "A tag '$tag' ja existe localmente."
}

if ($Push -and -not $DryRun) {
    $remoteTag = & git ls-remote --tags origin "refs/tags/$tag"
    if ($remoteTag) {
        throw "A tag '$tag' ja existe em origin."
    }
}

Write-Host "Verificando sintaxe de optimizer.user.js..."
& node --check $optimizerPath
if ($LASTEXITCODE -ne 0) {
    throw "node --check optimizer.user.js falhou (exit $LASTEXITCODE)."
}

Write-Host "Verificando referencias proibidas (juniorzz, workers.dev, creatorKey, jun)..."
$scanFiles = @($optimizerPath, (Join-Path $repoRoot 'README.md'))
$scanFiles += Get-ChildItem -LiteralPath (Join-Path $repoRoot 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName
$forbiddenPattern = 'juniorzz|workers\.dev|creatorKey|\bjun\b'
$hits = Select-String -LiteralPath $scanFiles -Pattern $forbiddenPattern -CaseSensitive:$false
if ($hits) {
    $hitList = ($hits | ForEach-Object { "$($_.Path):$($_.LineNumber): $($_.Line.Trim())" }) -join "`r`n"
    throw "Referencias proibidas encontradas:`r`n$hitList"
}

Write-Host "Branch ativa:    $branch"
Write-Host "Versao atual:    v$currentVersion"
Write-Host "Bump:            $resolvedBump ($bumpReason)"
Write-Host "Proxima tag:     $tag"
Write-Host "Commit msg:      $commitMsg"
Write-Host "Incluir workflow: $([bool]$IncludeWorkflow)"
Write-Host "Push automatico: $([bool]$Push)"

$stageTargets = @('VERSION', '.gitattributes', 'optimizer.user.js', 'build.ps1', 'publicar.bat', 'README.md', '.gitignore', 'src/', 'scripts/')
if ($IncludeWorkflow) {
    $stageTargets += $workflowRelPath
}

if ($DryRun) {
    $shaPreview = (Get-FileHash -LiteralPath $optimizerPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $sizePreview = (Get-Item -LiteralPath $optimizerPath).Length
    Write-Host ""
    Write-Host "[DryRun] Nenhum arquivo ou estado do Git foi alterado."
    Write-Host "[DryRun] Atualizaria:"
    Write-Host "  - VERSION -> $nextVersion"
    Write-Host "  - optimizer.user.js (@version + const VERSION -> $nextVersion)"
    Write-Host "  - src/GeneratedVersion.cs (gerado automaticamente pelo build.ps1 -> $nextVersion)"
    Write-Host "[DryRun] Preview do manifest.json que sera gerado na tag ${tag}:"
    Write-Host (@"
  {
    "version": "$nextVersion",
    "tag": "$tag",
    "optimizerVersion": "$nextVersion",
    "files": {
      "optimizer.user.js": {
        "url": "https://github.com/$expectedRepo/releases/download/$tag/optimizer.user.js",
        "sha256": "$shaPreview (recalculado apos bump)",
        "size": $sizePreview
      }
    }
  }
"@)
    Write-Host "[DryRun] Executaria:"
    Write-Host "  node --check optimizer.user.js"
    Write-Host "  powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1"
    Write-Host ("  git add -- " + ($stageTargets -join ' '))
    Write-Host "  git commit -m `"$commitMsg`""
    Write-Host "  git tag $tag"
    if ($Push) {
        Write-Host "  git push origin $branch"
        Write-Host "  git push origin $tag"
    }
    exit 0
}

# Atualiza VERSION (fonte unica de verdade)
[System.IO.File]::WriteAllText($versionPath, "$nextVersion`n", $utf8NoBom)

# Atualiza @version e const VERSION em optimizer.user.js
$optimizerContent = [System.IO.File]::ReadAllText($optimizerPath, [System.Text.Encoding]::UTF8)
$updatedOptimizer = [regex]::Replace($optimizerContent, '(?m)^(\s*//\s*@version\s+)\S+', "`${1}$nextVersion", 1)
$updatedOptimizer = [regex]::Replace($updatedOptimizer, "(const\s+VERSION\s*=\s*')[^']+(')", "`${1}$nextVersion`${2}", 1)
[System.IO.File]::WriteAllText($optimizerPath, $updatedOptimizer, $utf8NoBom)

Write-Host "Revalidando optimizer.user.js apos bump..."
& node --check $optimizerPath
if ($LASTEXITCODE -ne 0) {
    throw "node --check optimizer.user.js falhou apos bump (exit $LASTEXITCODE)."
}

Write-Host "Compilando aplicativo desktop com build.ps1..."
& powershell -NoProfile -ExecutionPolicy Bypass -File $buildPath
if ($LASTEXITCODE -ne 0) {
    throw "build.ps1 falhou (exit $LASTEXITCODE)."
}

# Verificacao estrita de consistencia pos-bump (5 pontos devem coincidir com $nextVersion)
$vFile = (Get-Content -LiteralPath $versionPath -Raw -Encoding UTF8).Trim()
$optNow = [System.IO.File]::ReadAllText($optimizerPath, [System.Text.Encoding]::UTF8)
$hdrMatch = [regex]::Match($optNow, '(?m)^\s*//\s*@version\s+(\S+)')
$constMatch = [regex]::Match($optNow, "const\s+VERSION\s*=\s*'([^']+)'")
$genNow = [System.IO.File]::ReadAllText($genVersionPath, [System.Text.Encoding]::UTF8)
$genMatch = [regex]::Match($genNow, 'AppVersion\s*=\s*"([^"]+)"')
$distOptNow = [System.IO.File]::ReadAllText($distOptPath, [System.Text.Encoding]::UTF8)
$distConstMatch = [regex]::Match($distOptNow, "const\s+VERSION\s*=\s*'([^']+)'")

$checks = @{
    'VERSION' = $vFile
    'optimizer.user.js (@version)' = $(if ($hdrMatch.Success) { $hdrMatch.Groups[1].Value } else { '' })
    'optimizer.user.js (const VERSION)' = $(if ($constMatch.Success) { $constMatch.Groups[1].Value } else { '' })
    'src/GeneratedVersion.cs' = $(if ($genMatch.Success) { $genMatch.Groups[1].Value } else { '' })
    'dist/optimizer.user.js (const VERSION)' = $(if ($distConstMatch.Success) { $distConstMatch.Groups[1].Value } else { '' })
}
foreach ($k in $checks.Keys) {
    if ($checks[$k] -ne $nextVersion) {
        throw "Divergencia de versao detectada em '$k': encontrado '$($checks[$k])', esperado '$nextVersion'."
    }
}

$finalSha = (Get-FileHash -LiteralPath $optimizerPath -Algorithm SHA256).Hash.ToLowerInvariant()
$finalSize = (Get-Item -LiteralPath $optimizerPath).Length
Write-Host ""
Write-Host "Consistencia validada em 5/5 arquivos (v$nextVersion)."
Write-Host "Preview do manifest.json para ${tag}:"
Write-Host (@"
{
  "version": "$nextVersion",
  "tag": "$tag",
  "optimizerVersion": "$nextVersion",
  "files": {
    "optimizer.user.js": {
      "url": "https://github.com/$expectedRepo/releases/download/$tag/optimizer.user.js",
      "sha256": "$finalSha",
      "size": $finalSize
    }
  }
}
"@)

$updateSourceDiffAfter = & git diff -- 'update-source.txt'
if ($updateSourceDiffAfter) {
    throw "update-source.txt foi alterado durante o processo."
}

Write-Host "Preparando staging apenas de arquivos-fonte permitidos..."
& git add -- @stageTargets
if ($LASTEXITCODE -ne 0) {
    throw "git add falhou (exit $LASTEXITCODE)."
}

$stagedFiles = & git diff --cached --name-only
$forbiddenStaged = $stagedFiles | Where-Object { $_ -match '(\.exe$|\.dll$|\.zip$|\.old$|^dist/|^\.packages/)' }
if ($forbiddenStaged) {
    throw "Binarios detectados no staging: $($forbiddenStaged -join ', ')"
}

& git commit -m $commitMsg
if ($LASTEXITCODE -ne 0) {
    throw "git commit falhou (exit $LASTEXITCODE)."
}

& git tag $tag
if ($LASTEXITCODE -ne 0) {
    throw "git tag $tag falhou (exit $LASTEXITCODE)."
}

if ($Push) {
    & git push origin $branch
    if ($LASTEXITCODE -ne 0) {
        throw "git push origin $branch falhou (exit $LASTEXITCODE)."
    }

    & git push origin $tag
    if ($LASTEXITCODE -ne 0) {
        throw "git push origin $tag falhou (exit $LASTEXITCODE)."
    }

    Write-Host ""
    Write-Host "Release $tag publicada com sucesso!"
    Write-Host "Actions:  https://github.com/$expectedRepo/actions"
    Write-Host "Releases: https://github.com/$expectedRepo/releases/tag/$tag"
} else {
    Write-Host ""
    Write-Host "Commit e tag $tag criados localmente (sem push)."
    Write-Host "Para enviar ao GitHub e disparar o workflow:"
    Write-Host "  git push origin $branch"
    Write-Host "  git push origin $tag"
}
