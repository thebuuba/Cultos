@echo off
setlocal
set "CULTOPROGRAM=%~dp0artifacts\CultoPro\CultoStudio.exe"
if exist "%CULTOPROGRAM%" goto launch
set "CULTOPROGRAM=%~dp0src\Culto.Desktop\bin\Release\net10.0-windows\CultoStudio.exe"
if exist "%~dp0.tools\dotnet\dotnet.exe" set "DOTNET_ROOT=%~dp0.tools\dotnet"
if exist "%CULTOPROGRAM%" goto launch
echo No se encontro CultoPro. Ejecuta scripts\build.ps1 -Publish para prepararlo.
pause
exit /b 1
:launch
for %%I in ("%CULTOPROGRAM%") do start "" /D "%%~dpI" "%CULTOPROGRAM%"
