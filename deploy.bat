@echo off
echo Deploying FileManagerService...

set TARGET_DIR=C:\Services\FileManagerService

if not exist "%TARGET_DIR%" mkdir "%TARGET_DIR%"

echo Copying service files...
xcopy /E /I /Y "%~dp0bin\Release\net10.0-windows\*" "%TARGET_DIR%\"

echo Copying configuration...
copy /Y "%~dp0appsettings.json" "%TARGET_DIR%\"

echo Copying install scripts...
copy /Y "%~dp0install.bat" "%TARGET_DIR%\"
copy /Y "%~dp0uninstall.bat" "%TARGET_DIR%\"

echo.
echo Files deployed to: %TARGET_DIR%
echo.
echo To install the service:
echo 1. Open Command Prompt as Administrator
echo 2. Navigate to: %TARGET_DIR%
echo 3. Run: install.bat
echo.
pause
