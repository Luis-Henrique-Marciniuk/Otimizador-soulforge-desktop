@echo off
setlocal
cd /d "%~dp0"

set "BUMP=%~1"
set "MSG=%~2"
set "INTERACTIVE=0"

if "%BUMP%"=="" (
  set "INTERACTIVE=1"
  set /p "BUMP=Tipo de bump [auto/patch/minor/major] (padrao: auto): "
  if "%BUMP%"=="" set "BUMP=auto"
)

if "%INTERACTIVE%"=="1" if "%MSG%"=="" (
  set /p "MSG=Mensagem do commit (Enter para padrao): "
)

echo.
echo Publicando release com bump=%BUMP%...
if "%MSG%"=="" (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\publish-release.ps1" -Bump %BUMP% -IncludeWorkflow -Push
) else (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\publish-release.ps1" -Bump %BUMP% -Message "%MSG%" -IncludeWorkflow -Push
)

set "EXITCODE=%ERRORLEVEL%"
echo.
if "%EXITCODE%"=="0" (
  echo [OK] Release enviada! Acompanhe em GitHub Actions / Releases.
) else (
  echo [ERRO] Falha ao publicar release (codigo %EXITCODE%).
)

if "%INTERACTIVE%"=="1" pause
exit /b %EXITCODE%
