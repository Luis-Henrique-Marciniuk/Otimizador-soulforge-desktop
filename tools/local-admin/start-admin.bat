@echo off
setlocal EnableExtensions
chcp 65001 >nul

set "ADMIN_DIR=%~dp0"
if "%ADMIN_DIR:~-1%"=="\" set "ADMIN_DIR=%ADMIN_DIR:~0,-1%"

if not "%~1"=="" (
    set "PORT=%~1"
) else if not "%PANEL_PORT%"=="" (
    set "PORT=%PANEL_PORT%"
) else (
    set "PORT=8787"
)

where node >nul 2>&1
if errorlevel 1 (
    echo [ERRO] Node.js nao encontrado no PATH.
    echo Instale o Node.js LTS para usar o Soulforge Local Admin.
    pause
    exit /b 1
)

title Soulforge Local Admin (127.0.0.1:%PORT%)
node "%ADMIN_DIR%\server.mjs" --host 127.0.0.1 --port %PORT% --open
set "EXIT_CODE=%ERRORLEVEL%"

if not "%EXIT_CODE%"=="0" (
    echo.
    echo [ERRO] O servidor encerrou com codigo %EXIT_CODE%.
    pause
)

exit /b %EXIT_CODE%
