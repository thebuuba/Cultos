# CultoPro

Consola nativa para Windows (WPF / .NET 10) diseñada para preparar, proyectar y controlar cultos en vivo sin depender de servicios externos.

## Inicio rápido

- **Desde el instalador (recomendado):** descarga la última versión desde [GitHub Releases (`thebuuba/Cultos`)](https://github.com/thebuuba/Cultos/releases/latest) y ejecuta `CultoPro-<version>-Windows-x64-Setup.exe`.
- **Desde esta carpeta de desarrollo:** abre `Abrir CultoPro.cmd` (ejecuta la compilación publicada en `artifacts/CultoPro/CultoStudio.exe`).
- **Datos personales:** tus cultos, ajustes, Biblias y biblioteca local se guardan por separado en `%LOCALAPPDATA%\CultoStudio` y se conservan al actualizar o desinstalar el programa.

## Funciones principales (v0.46.0)

- **Proyección en vivo a 60 FPS y doble monitor:** Vista previa y Programa independientes, salidas HDMI/pantalla completa, fondos animados y modo Negro/Logo.
- **Biblia completa y modo Biblia abierta:** búsqueda por libro/capítulo/verso o frase, múltiples versiones locales, estilos tipográficos y efecto fotorrealista de Biblia abierta con pase inteligente de hojas y zoom adaptativo.
- **Logo animado a 60 FPS:** proyección animada con entrada transparente, fondo celestial dinámico, identidad personalizable de la iglesia y modo *Stop Motion*.
- **Transiciones cinematográficas y enrutamiento por escena:** catálogo con *Luma Wipe*, *Light Leak*, *Stinger*, *Cube 3D*, *Blur*, *Split*, *Swipe*, *FadeToColor*, motor nativo *OBS Move*, palanca manual *T-Bar* y reglas automáticas según el tipo de contenido.
- **Escenas por capas y reloj Broadcast:** editor de escenas animadas por capa y reloj/temporizador en pantalla completa o superpuesto en esquina.
- **Multimedia, PowerPoint y YouTube:** reproducción de video/audio con fundidos suaves y adelanto en vista previa, integración nativa con PowerPoint (incluyendo vista de moderador) y soporte de enlaces de YouTube y fuentes web.
- **Control remoto y Stream Deck:** mando móvil local con lector QR (sin internet) y plugin nativo para Elgato Stream Deck.
- **Actualizaciones integradas:** aviso automático desde GitHub Releases con verificación SHA-256 e instalación silenciosa en 1 clic.

## Estructura del proyecto

```text
├── src/
│   ├── Culto.Core/           # Lógica de negocio, modelos, Biblia, transiciones y actualizador
│   ├── Culto.Desktop/        # Aplicación WPF principal, proyección y diálogos
│   ├── Culto.MoveHost/       # Proceso nativo para transiciones OBS Move
│   └── Culto.Remote/         # Servidor y aplicación web del mando móvil
├── tests/
│   ├── Culto.Core.Tests/     # Pruebas unitarias del núcleo
│   ├── Culto.Remote.Tests/   # Pruebas del mando remoto
│   ├── Culto.Desktop.Smoke/  # Pruebas headless y de interfaz WPF
│   ├── Culto.Renderer.Smoke/ # Pruebas del reproductor y audio
│   ├── Culto.CaptureAudio.Smoke/
│   └── installer-smoke.ps1   # Verificación del instalador Windows
├── integrations/streamdeck/  # Plugin nativo de Stream Deck
├── packaging/                # Script de Inno Setup, instalador y canal de actualizaciones
├── scripts/                  # Scripts de compilación, empaquetado y publicación
├── docs/                     # Guías de usuario, arquitectura y notas de versión
├── artifacts/                # Salidas locales (ignorado en Git): CultoPro, releases, ObsMoveRuntime, CompleteContent
└── .tools/                   # Herramientas locales (ignorado en Git): SDK .NET 10, Inno Setup, fuentes bíblicas
```

## Compilación, pruebas y publicación

```powershell
# Compilar en Release y ejecutar pruebas unitarias (Core + Remote)
./scripts/build.ps1

# Publicar compilación limpia local en artifacts/CultoPro
./scripts/build.ps1 -Publish

# Generar instalador EXE + SHA-256 + update.json (requiere Inno Setup 6)
./scripts/package-release.ps1 -SourceDirectory artifacts/CultoPro -OutputDirectory artifacts/releases/v0.46.0 -Installer

# Publicar release oficial en GitHub (requiere gh CLI autenticado)
./scripts/publish-update.ps1 -InstallerPath artifacts/releases/v0.46.0/CultoPro-0.46.0.0-Windows-x64-Setup.exe -NotesFile docs/releases/0.46.0.md -Publish
```

## Documentación adicional

- [Primeros pasos](docs/PRIMEROS-PASOS.md)
- [Instalador para Windows](docs/instalador-exe.md)
- [Actualizaciones automáticas](docs/actualizaciones.md)
- [Mando móvil](docs/mando-movil.md)
- [Integración Stream Deck](docs/stream-deck.md)
- [Formato y versiones de Biblia](docs/versiones-biblia.md)
- [YouTube en el orden del culto](docs/youtube-en-el-orden.md)
- [Motor nativo OBS Move](docs/obs-move-native.md)
- [Validación del sistema](docs/validacion.md)
- [Notas de versión](docs/releases/0.46.0.md)
