@echo off
echo Installing FileManagerService...

cd /d "%~dp0"

REM Remove service if exists
sc query FileManagerService >nul 2>&1
if %errorlevel% equ 0 (
    echo Stopping existing service...
    sc stop FileManagerService >nul 2>&1
    timeout /t 2 /nobreak >nul
    sc delete FileManagerService >nul 2>&1
    timeout /t 2 /nobreak >nul
)

REM Create service with correct path
sc create FileManagerService binPath= "\"%cd%\FileManagerService.exe\"" start= auto

REM Set description (English to avoid encoding issues)
sc description FileManagerService "File management service: moves files from exchange folders to archive after 1 hour, deletes after 7 days"

REM Configure recovery on failure
sc failure FileManagerService reset= 86400 actions= restart/60000/restart/120000/restart/300000

REM Start service
echo Starting service...
sc start FileManagerService

echo.
echo Service installed and started successfully.
echo.
echo To check status: sc query FileManagerService
echo To view logs: D:\SCANCOPY\logs\
echo.
pause
