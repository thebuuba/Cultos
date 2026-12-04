# Validación de CultoPro

Resumen de la suite de verificación técnica del proyecto (actualizado para **v0.46.0**). El historial detallado de comprobaciones anteriores permanece archivado en el historial de Git.

## Comandos de verificación

```powershell
# 1. Compilación Release y pruebas unitarias (Core + Remote)
./scripts/build.ps1

# 2. Pruebas headless de escritorio y motor Move
./.tools/dotnet/dotnet.exe run --project tests/Culto.Desktop.Smoke -c Release -- --scene-config
./.tools/dotnet/dotnet.exe run --project tests/Culto.Desktop.Smoke -c Release -- --clock-headless
./.tools/dotnet/dotnet.exe run --project tests/Culto.Desktop.Smoke -c Release -- --preview-start-headless
./.tools/dotnet/dotnet.exe run --project tests/Culto.Desktop.Smoke -c Release -- --move-completion-headless
./.tools/dotnet/dotnet.exe run --project tests/Culto.Desktop.Smoke -c Release -- --media-layout-headless

# 3. Verificación de instalador EXE (en equipo sin instalación previa registrada)
./tests/installer-smoke.ps1 -InstallerPath artifacts/releases/v0.46.0/CultoPro-0.46.0.0-Windows-x64-Setup.exe
```

## Estado verificado en v0.46.0

- **Compilación `Release` (`CultoStudio.slnx`):** 0 errores, 0 advertencias.
- **`Culto.Core.Tests`:** 479 pruebas superadas (0 fallos), incluyendo `LogoSlideshowTests` y `TransitionRoutingTests`.
- **`Culto.Remote.Tests`:** 83 pruebas superadas (0 fallos).
- **`Culto.Desktop.Smoke` (suites headless):** 0 fallos en configuración de escenas, reloj Broadcast, inicio desde vista previa, finalización nativa de OBS Move (`move-transition.dll`) y virtualización de galería multimedia.
- **Empaquetado y publicación:** instalador `CultoPro-0.46.0.0-Windows-x64-Setup.exe` compilado con Inno Setup 6, verificación de recursos incrustados (`Assets/Transitions/*`), motor `ObsMoveRuntime`, checksum SHA-256 y manifiesto `update.json` publicado en GitHub Releases.
