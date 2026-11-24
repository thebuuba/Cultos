@echo off
setlocal
set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.28\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.27\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.26\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.25\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.24\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.23\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.22\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.21\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.20\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-0.44.19\CultoStudio.exe"
if not exist "%CULTOTRIAL%" set "CULTOTRIAL=%~dp0artifacts\CultoStudio-TemaLima\CultoStudio.exe"
if exist "%CULTOTRIAL%" (
    start "" "%CULTOTRIAL%"
    exit /b 0
)
echo No se encontro la prueba del tema lima.
pause
