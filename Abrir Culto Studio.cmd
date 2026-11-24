@echo off
setlocal
set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.28\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.27\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.26\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.25\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.24\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.23\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.22\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.21\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.20\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.19\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio-0.44.7\CultoStudio.exe"
if not exist "%CULTOPROGRAM%" set "CULTOPROGRAM=%~dp0artifacts\CultoStudio\CultoStudio.exe"
if exist "%CULTOPROGRAM%" (
    start "" "%CULTOPROGRAM%"
    exit /b 0
)
echo No se encontro la distribucion del programa.
echo Ejecuta scripts\build.ps1 -Publish para crearla.
pause
