@echo off
setlocal
set "ERP=%~1"
if "%ERP%"=="" set "ERP=http://127.0.0.1:5000"
set "DIR=%LOCALAPPDATA%\PakistanAccountingERP\whatsapp-group"
if not exist "%DIR%" mkdir "%DIR%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-WebRequest -Uri '%ERP%/whatsapp/send-one-by-one.ps1' -Headers @{ 'ngrok-skip-browser-warning' = '1' } -OutFile '%DIR%\send-one-by-one.ps1'"
if errorlevel 1 (
  echo Could not download the WhatsApp helper from %ERP%.
  pause
  exit /b 1
)
start "" powershell -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "%DIR%\send-one-by-one.ps1" -Listen
echo WhatsApp helper started on this computer.
echo Connect your phone to WhatsApp Web, then return to the ERP and click Send.
timeout /t 4 >nul
