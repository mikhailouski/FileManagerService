@echo off
echo Uninstalling FileManagerService...

sc query FileManagerService >nul 2>&1
if %errorlevel% neq 0 (
    echo Service not found.
    pause
    exit /b 0
)

echo Stopping service...
sc stop FileManagerService
timeout /t 3 /nobreak >nul

echo Deleting service...
sc delete FileManagerService

echo.
echo Service removed successfully.
pause
