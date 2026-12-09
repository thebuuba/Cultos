# Crear e importar paquetes propios en CultoPro (`.cultopack`)

CultoPro permite que cualquier iglesia o diseñador cree e importe sus propios **logos animados** y **transiciones** sin modificar el código del programa.

Todos los paquetes se instalan localmente en:
```text
%LocalAppData%\CultoStudio\Paquetes\
├── Logos\          ← Logos animados en HTML/CSS/JS
├── Transiciones\   ← Videos Stinger, máscaras Luma Wipe y presets
└── Extensiones\    ← Extensiones nativas WPF (.dll)
```

> Los paquetes viven fuera de la carpeta de instalación de CultoPro, por lo que **nunca se borran al actualizar el programa**.

---

## 1. Crear un Logo Animado en HTML/CSS/JS (transparente a 60 FPS)

Un paquete de logo HTML es una carpeta (o `.zip` renombrado a `.cultopack`) con dos archivos:
- `manifest.json`
- `index.html` (y opcionalmente imágenes, fuentes o CSS locales)

> Desde **Configuración → Paquetes de logos y transiciones… → Crear plantilla HTML de ejemplo** puedes generar un paquete funcional listo para editar.

### Ejemplo de `manifest.json`
```json
{
  "schemaVersion": 1,
  "id": "mi-iglesia-logo",
  "name": "Logo Animado de Mi Iglesia",
  "kind": "logo-web",
  "version": "1.0.0",
  "author": "Tu Nombre",
  "description": "Logo animado transparente con entrada y salida suave.",
  "catalog": "Primary",
  "entry": "index.html",
  "transitionLabel": "Mi Logo",
  "supportsChurchText": true,
  "supportsCustomSymbol": true,
  "defaultEntranceMilliseconds": 2400,
  "defaultExitMilliseconds": 1100,
  "outgoingFadeStart": 0.28,
  "outgoingFadeEnd": 0.56,
  "incomingRevealStart": 0.16,
  "incomingRevealEnd": 0.58,
  "themes": [
    { "id": "royal", "label": "Azul Real" },
    { "id": "gold", "label": "Dorado" }
  ]
}
```

### Contrato JavaScript (`window.CultoLogo`)
Tu `index.html` debe mantener `background: transparent` en `html, body` e implementar el objeto global `window.CultoLogo`:

```javascript
window.CultoLogo = {
  // Recibe la configuración elegida por el operador en CultoPro
  configure(cfg) {
    // cfg.churchName, cfg.showText, cfg.theme, cfg.customLogoUrl, cfg.params
  },
  // Entrada transparente sobre la escena saliente (p va de 0 a 1)
  onEnter(p, seconds) {},
  // Animación continua mientras el logo permanece en vivo
  onTick(seconds) {},
  // Salida transparente revelando la escena entrante (e va de 0 a 1)
  onExit(e, seconds) {}
};
```

Comprime el contenido de la carpeta (con `manifest.json` en la raíz del `.zip`), cambia la extensión a `.cultopack` e impórtalo desde **Logo → + Importar paquete…**.

---

## 2. Crear paquetes de Transición (Video Stinger, Luma Wipe o Preset)

### Transición Video Stinger (`transition-stinger`)
```json
{
  "schemaVersion": 1,
  "id": "mi-stinger-dorado",
  "name": "Stinger Dorado",
  "kind": "transition-stinger",
  "entry": "stinger.webm",
  "durationMilliseconds": 1100,
  "cutPointPercent": 50,
  "matteMode": "Auto"
}
```

### Máscara Luma Wipe (`transition-luma`)
```json
{
  "schemaVersion": 1,
  "id": "mi-luma-pincel",
  "name": "Barrido Pincel",
  "kind": "transition-luma",
  "entry": "mascara.png",
  "durationMilliseconds": 850,
  "lumaSoftness": 0.25
}
```

---

## 3. Respaldo y traslado a otra PC (`.cultobackup`)

En **Configuración → Paquetes de logos y transiciones…**:
- Pulsa **Exportar respaldo (.cultobackup)…** para guardar una copia completa de todos tus paquetes en un solo archivo (ideal para USB o nube).
- En otra PC, pulsa **Restaurar respaldo…** y todos tus paquetes quedarán instalados al instante.
