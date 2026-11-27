# Validación de Culto Studio

### Preparación y miniaturas desde el móvil — 24 de noviembre de 2026

Respaldo previo: `f23688b`. Los resultados de Buscar ofrecen Preparar. La consola confirma la preparación antes de mostrar su vista previa en En vivo; Biblia e himnos muestran el texto, y los videos una miniatura. Proyectar es una acción posterior e incluye el identificador preparado para rechazar cambios de selección entre operadores. Si falla la preparación o el usuario cambia de pestaña mientras espera, no se fuerza la navegación. Las acciones para conservar audio permanecen en la vista del preparado.

Las miniaturas se obtienen por identificadores del catálogo, orden o preparado mediante `/api/thumbnail/{id}`. Reutilizan el servicio local de imágenes/video, limitado a 256 px, sin transmitir rutas ni reproducir el video en el teléfono. Se cargan bajo demanda y usan un icono si el archivo no ofrece miniatura. El preparado tiene prioridad sobre las copias del orden/catálogo; una clave opaca por tipo y ruta actualiza la imagen cuando el archivo cambia conservando el GUID, como al pasar de tema a propósito. La consulta conserva la autenticación, el origen y la cancelación del resto de la API. Las notas privadas no exponen título, cuerpo, referencia ni miniatura en la vista preparada.

Verificación final: 83 pruebas Remote aprobadas; compilación sin advertencias ni errores; ensayo de escritorio `--remote-order` sin fallos, incluida preparación con salida cerrada/activa, selección cambiada, lectura bíblica, miniaturas PNG de imagen/video, reemplazo de archivo bajo el mismo GUID, privacidad y cancelación. La primera ejecución usó una compilación anterior a las correcciones de lectura y falló esas dos comprobaciones, además de una espera de reproducción HTTP; la compilación actual pasó todo el ensayo sin modificar el reproductor ni ampliar plazos.

Pasaron VM, escenas, controles contextuales, escenas editables, volumen, reconexión, búsqueda y lector QR. `browser/prepare-preview.cjs` pasó en Chromium y WebKit: preparación sin cambio de salida, texto completo, proyección explícita con ID, fallos, cambio de pestaña durante una solicitud, miniatura ausente, actualización de archivo con igual GUID y anchos de 320/390/540 px. Las regresiones de botón Preparar y de revisión de miniatura fallaron antes de su implementación y pasaron después. Se inspeccionaron capturas en `.tools/mobile-prepare/`; evidencias en `.tools/mobile-prepare-*.log`. Los ensayos usan datos y servidores propios, sin enviar acciones al mando real.

Se actualizó `artifacts/Eleva-0.44.29`, se verificó que los hashes de Desktop y Remote coincidieran con la compilación y se volvió a abrir Eleva. Tras el reinicio hay que activar el mando móvil y recargar el teléfono.

### Escaneo QR, búsqueda inmediata y textos breves — 24 de noviembre de 2026

Respaldo previo: `9f8f1d8`. El mando desconectado ofrece Escanear QR y Reconectar. Como el acceso local usa HTTP, el botón abre la captura nativa de una foto; el QR se decodifica en el teléfono con jsQR 1.4.0 incluido en la aplicación, sin CDN ni envío de imágenes. El lector ya cargado funciona cuando la consola deja de responder. Acepta enlaces HTTP(S) de IP privadas IPv4, raíz y token opcional; rechaza scripts, credenciales, dominios externos, otras rutas y consultas. No es una cámara continua mediante getUserMedia ni una página que pueda cargarse de cero con el servidor apagado. Se incluye licencia Apache-2.0 y aviso de terceros.

Buscar tiene tres botones: Biblia, Videos e Himnario. Las consultas se ejecutan tras 300 ms sin escribir, cancelan solicitudes anteriores y descartan respuestas obsoletas; no proyectan contenido por sí solas. Cada categoría conserva su consulta. Biblia separa Libro o texto, Capítulo y Versículo, con inputmode numérico en ambos números; Enter pasa del capítulo al versículo sin perder el foco al recibir resultados. Cambiar el libro/texto limpia los números anteriores para aceptar una cita completa o frase sin mezclarlas. Los fallos de consulta permanecen visibles y la reconexión consulta lo que se está escribiendo.

El catálogo de video comparte el escaneo en curso y reutiliza el resultado durante cinco segundos; cambiar las carpetas de origen invalida esa copia. Los himnos admiten prefijos numéricos, priorizan coincidencias exactas y buscan títulos ignorando tildes. Las referencias bíblicas incompletas devuelven una lista vacía mientras se escriben. Se retiraron explicaciones redundantes del mando, paneles y diálogos de escritorio, conservando etiquetas, validaciones y avisos necesarios.

Verificación: 79 pruebas Remote aprobadas, compilación sin advertencias ni errores y ensayos `--remote-order`, `--visual-theme`, `--order`, `--scene-config` y `--transition-settings` sin fallos. Pasaron las regresiones VM, escenas, escenas editables, volumen y reconexión; las nuevas pruebas `browser/live-search.cjs` y `browser/qr-scanner.cjs` pasaron en Chromium y WebKit con la página real. El lector decodificó PNG de QR reales con la red del navegador desactivada. Se verificaron referencias completas tras una búsqueda numérica, tiempos de espera, foco, consultas obsoletas y controles táctiles a 320/390/540 px. No se comprobó una cámara o teclado físico de iPhone/Android; se verificaron captura declarada, selector nativo de archivos, atributos de teclado y motores emulados.

Evidencias: `.tools/mobile-live-search-{red,reference-red,final}.log`, `.tools/mobile-simplify-*.log`, capturas en `.tools/mobile-search/`, `.tools/mobile-qr/` y `.tools/mobile-contextual/`. Las pruebas de navegador y escritorio usan datos y servidores propios.

Se publicó la copia local `artifacts/Eleva-0.44.29`, se verificaron los hashes de Desktop y Remote y se abrió el ejecutable actualizado. Tras reiniciar Eleva hay que activar el mando y recargar la página del teléfono para cargar esta versión.

### Medios vuelve a la vista plana — 24 de noviembre de 2026

Respaldo previo: `25a7e38`. Por petición del usuario se retira la navegación por subcarpetas, incluidos Inicio/Subir y el bloque de directorios. Medios vuelve a reunir los archivos de la categoría seleccionada y sus subdirectorios en la lista o galería habitual. Conserva búsqueda, categorías, carpeta personalizada, selección, miniaturas, actualización y arrastre al orden. Se mantiene el menú de notas privadas añadido en el mismo archivo.

Compilación sin advertencias ni errores. Pasaron `--media-folders` y `--reported-input`, con descubrimiento recursivo, búsqueda con acentos, cambios de vista, persistencia, reproducción y actualización de archivos. Evidencias: `.tools/media-flat-build.log`, `.tools/media-flat-folders.log` y `.tools/media-flat-input.log`.

Se publicó en `artifacts/Eleva-0.44.29`, se verificó el hash del binario y se abrió la copia correcta. La ventana real mostró 620 archivos sin el bloque de subcarpetas ni Inicio/Subir. Se cerró normalmente el diálogo remoto que impedía reiniciar. La herramienta de apertura intentó una copia antigua; se detuvo ese proceso recién creado y se abrió directamente el ejecutable actualizado. El mando requiere activarse de nuevo tras este reinicio. Registro: `.tools/media-flat-publish.log`.

### Mando móvil organizado y contextual — 24 de noviembre de 2026

Respaldo anterior al cambio: `5f2bf01`. El mando tiene cuatro vistas: En vivo, Orden, Buscar y Escenas. Mantiene el tema oscuro, acciones principales azules con texto blanco, controles táctiles grandes y navegación inferior. El estado recibido no cambia la pestaña elegida ni roba el foco. El catálogo, las escenas personalizadas y el orden conservan sus acciones e identificadores existentes.

En vivo muestra el contenido preparado, avance del culto o lectura, reproducción y retorno al medio según el estado confirmado. El volumen aparece también al preparar audio o video. Conservar audio y Solo audio se ofrecen cuando corresponden al contenido visible y a la reproducción disponible. Las confirmaciones desaparecen a los tres segundos y no reaparecen al consultar estado; los errores permanecen. Las notas privadas no exponen su título en Preparado ni habilitan Proyectar.

El estado remoto publica el cursor de navegación independiente del contenido visible. Así un reloj superpuesto conserva la imagen y permite avanzar desde su posición real en el orden, incluso sin contenido base o sobre un título del programa. Las confirmaciones reconocen esos cambios aunque no cambie la imagen. No se añadieron dependencias ni acciones automáticas de proyección.

Verificación: 78 pruebas Remote aprobadas; compilación sin errores ni advertencias; ensayo de escritorio `--remote-order` sin fallos, incluidas las nuevas regresiones del cursor. Pasaron `mobile-smoke.cjs`, `browser/contextual-mobile.cjs`, `scenes-browser-smoke.cjs`, `browser/editable-scenes.cjs`, las cuatro pruebas de volumen y la recuperación de conexión en Chromium y WebKit. Se revisaron capturas y geometrías a 320, 390, 540 y 1024 píxeles, con navegación, foco, estados sin conexión, notas privadas y controles contextuales. Las pruebas de navegador usan servidores propios; no envían comandos a la consola del usuario. No sustituyen un ensayo en un teléfono físico.

Evidencias: `.tools/mobile-contextual-vm.log`, `.tools/mobile-contextual-browser.log`, `.tools/mobile-remote-dotnet-final.log`, `.tools/mobile-desktop-build-final.log`, `.tools/mobile-desktop-remote-order-final.log` y capturas en `.tools/mobile-contextual/`. Se publicó localmente `artifacts/Eleva-0.44.29`, se comprobaron los hashes de Desktop y Remote y se abrió la aplicación actualizada. Registro de publicación: `.tools/mobile-contextual-publish.log`. El celular debe volver a cargar la página del mando.

### Carpetas, notas privadas y entrada bíblica — 24 de noviembre de 2026

Respaldo anterior al cambio: `6b65f1d`. Medios muestra las subcarpetas y los archivos de la ubicación actual, con navegación mediante doble clic o Enter y botones Inicio/Subir. La búsqueda incluye descendientes de esa ubicación; al borrarse una carpeta abierta se vuelve a un padre disponible. Las carpetas vacías también aparecen y la navegación no importa ni mueve archivos.

La acción Texto del orden ahora se llama Nota y crea un elemento privado: editor sin número de himno, cuerpo visible en el orden y acción Editar nota. No se prepara su cuerpo para la pantalla, no se proyecta desde el mando y el avance la salta. El tipo privado se conserva al copiar y guardar, y no se admite como capa de escena. Los textos anteriores no se migran automáticamente, pues también incluyen himnos y anuncios: el menú contextual ofrece Convertir en nota privada. La conversión se rechaza mientras ese mismo contenido siga en la salida, incluso si está oculto.

En los campos bíblicos, la flecha derecha acepta el libro y deja un espacio para el capítulo; después del capítulo añade dos puntos para escribir el versículo. Las flechas recorren los segmentos completos seleccionados y conservan la edición normal dentro del texto. Se retiró del panel Escenas la línea de nombres «Imagen: … · Audio: …».

Verificación: 452 pruebas Core y 78 Remote aprobadas; compilación sin errores ni advertencias. Pasaron los ensayos de escritorio `--media-folders`, `--order`, `--bible-tools`, `--compact-order`, `--visual-theme`, `--remote-order`, `--reported-input`, `--bible-to-video`, `--hymn-isolation` y `--split-controls`. Las regresiones de carpetas, notas y flechas fallaron antes del cambio y pasaron después. La prueba de carpetas comprueba que la primera miniatura y su nombre caben juntos, con carpetas presentes, a 1480×900 y 1200×680. Evidencias en `.tools/media-folders-*`, `.tools/private-notes-*`, `.tools/bible-arrows-*` y `.tools/requested-usability-*`.

La revisión de audio encontró una expectativa antigua que contradecía la prioridad del video preparado: se usa la acción explícita `return-media` para recuperar el archivo que sigue sonando. Además, el escenario largo usa el clip de tres segundos en bucle y espera que termine la pausa gradual antes de comparar posiciones. Se conservan las comprobaciones de decodificador, posición y pausa; no cambió el reproductor. Resultado final en `.tools/split-controls-pause-green.log`.

### Interfaz oscura más sencilla — 24 de noviembre de 2026

Respaldo anterior al cambio: `cc83d34`. La cabecera reúne menús, culto actual y estado de salida en una sola fila. El menú de distribución se llama Vista; los estados usan etiquetas como Vista local y En pantalla. Se mantienen el azul con texto blanco, con superficies oscuras más diferenciadas, controles de forma uniforme, una acción Proyectar más visible con su atajo F5 y orientación cuando el orden está vacío. No se recuperan el título Consola ni la fecha retirados.

El contenido del panel Orden ya no exige 180 px cuando el panel ofrece menos espacio: la lista se adapta y conserva visibles las acciones. La prueba de orden comprueba Agregar y las acciones del elemento seleccionado dentro del viewport del propio panel, a 1280×680 y 1200×680. Pasaron `--visual-theme`, `--compact-order`, `--compact-output` y `--remote-order`; la compilación terminó sin errores ni advertencias. Capturas en `.tools/friendly-dark/` y registros `.tools/friendly-dark-*.log`.

### Depuración de pruebas — 24 de noviembre de 2026

Respaldo previo de los cambios existentes: `bacfbc4`. La medición de transferencia Full HD falló dentro de la suite paralela (17,7792 ms frente al límite de 16,6667 ms), pero pasó en tres ejecuciones aisladas y en la suite completa sin paralelismo. `ObsLiveMoveTests` ahora usa una colección xUnit sin ejecución simultánea con otras colecciones; conserva el límite, las muestras y el código de transferencia. Con la configuración predeterminada pasaron las 448 pruebas del núcleo y las 78 del mando. También pasaron el smoke JavaScript del mando móvil y las seis pruebas de Stream Deck.

Los ensayos de escritorio `--scene-config`, `--clock-headless`, `--tab-text` y `--docking` pasaron. Las primeras ejecuciones de `--output-controls`, `--compact-output` y `--logo-startup` agotaron la espera de ocho segundos durante la preparación del motor; sus repeticiones pasaron sin modificar código. `--first-play` reprodujo inicialmente una pausa de interfaz de 2576 ms y, al repetir, pasó con video a los 1061 ms y pausa máxima de 424 ms. Esto apunta a latencia transitoria en frío; no identifica por sí solo qué operación la provoca. No se aumentaron los plazos ni se modificó el reproductor para ocultar esa observación.

Evidencias: `.tools/debug-2026-11-24-*.log` y `tests/Culto.Core.Tests/TestResults/debug-2026-11-24-core-isolated.trx`. Las pruebas usan perfiles temporales; los ensayos de salida no sustituyen la comprobación del HDMI, teléfono y Stream Deck físicos de la iglesia.

### Reloj y temporizador proyectables — 21 de noviembre de 2026, 0.44.24-lima

Panel de herramientas modeless desde Reloj, Espacio de trabajo y + Agregar del orden. Ofrece hora actual 12/24 h, segundos opcionales, cuenta regresiva entre 1 segundo y 24 horas, iniciar/pausar/reiniciar, preparar/proyectar/F5/añadir al orden y pantalla completa/superposición en cuatro esquinas. La superposición está encima del mezclador y mantiene la escena y su volumen; negro la oculta sin detener el contador. El cursor del orden permite avanzar después de un reloj superpuesto aunque la escena base siga en vivo. Las acciones del mando y escenas reconocen la superposición como fuente proyectada. Se avisa de que PowerPoint nativo requiere pantalla completa.

El contador calcula el tiempo restante con marcas monotónicas de TimeProvider, conserva fracciones al pausar y se detiene en cero sin sonido. Las copias del mismo cue comparten el tiempo en ejecución entre panel/vista previa/Programa; los duplicados del orden reciben un contador independiente detenido. JSON guarda configuración, no el estado de reproducción, y la comparación de vista previa reconoce una configuración de reloj distinta aunque conserve el identificador.

Las 21 pruebas nuevas Core cubren tiempo irregular, pausa/continuación, expiración, cambios del reloj civil, límites, formato 12/24 h, copias, JSON y seguimiento de vista previa. `--clock-headless` falló primero por ausencia del visor, la superposición y el panel (`.tools/clock-headless-red.log`). Con la implementación comprueba dibujo nativo, preservación de escena/volumen con y sin mezclador, negro/restauración, acciones explícitas, entradas inválidas, duración máxima, controles y duplicados independientes (`.tools/clock-headless-final.log`). Una regresión adicional falló al detectar que el mezclador se desconectaba para envolverlo al añadir el reloj (`.tools/clock-overlay-compositor-red.log`); ahora la capa se crea al construir la superficie y el mezclador permanece conectado. La compilación pasa sin advertencias ni errores, con 448 pruebas Core y 78 Remote aprobadas (`.tools/release-0.44.24-check.log`). Genera `.tools/clock-panel.png` para revisar el panel desconectado. Estas comprobaciones no crean Application, ventanas, reproductores ni perfiles, y no reproducen audio. La revisión independiente no encontró problemas importantes pendientes; la comprobación física en pantalla queda para después del uso en la iglesia.

### C de proyección para Culto Studio — 21 de noviembre de 2026, 0.44.23-lima

El símbolo aprobado usa dos cintas angulares que forman una C abierta hacia la derecha. Comparte el verde `#BEF264` y la geometría angular de Culto Deck, con una silueta diferente de su rombo. La separación entre cintas se conserva en los tamaños pequeños del ICO. Se regeneraron las nueve resoluciones desde el vector WPF y se revisaron la imagen de 256 píxeles y los tamaños pequeños. La distribución y los accesos directos se preparan sin reiniciar la sesión abierta ni reproducir audio.

### Símbolo propio de Culto Studio — 21 de noviembre de 2026, 0.44.22-lima

El icono de Studio se diferencia del rombo de Deck: representa una pantalla de proyección con un triángulo de reproducción. Ambos mantienen el verde lima `#BEF264` y el carbón `#191919`. Se regeneraron ICO y PNG desde el vector WPF con el script existente, conservando las nueve resoluciones y la transparencia. La imagen fuente se revisó visualmente; la distribución y los accesos directos usan la nueva versión. Se conserva la sesión abierta y no se reproducen medios para esta comprobación.

### Icono verde de la familia Culto — 21 de noviembre de 2026, 0.44.21-lima

El vector WPF reutiliza las proporciones del rombo de Culto Deck y sus colores `#BEF264` y `#191919`. Se regeneraron PNG e ICO con el script existente, conservando transparencia y nueve tamaños de 16 a 256 píxeles. Se verificaron la estructura del ICO y el símbolo de 32 píxeles extraído del ejecutable publicado (`.tools/published-green-icon.png`). La compilación Release y las 505 pruebas Core/Remote pasan (`.tools/release-0.44.21-check.log`). Los accesos directos existentes de escritorio e Inicio apuntan a la nueva distribución y su icono; se guardaron las copias anteriores en `.tools/shortcuts-before-green-icon`. La sesión abierta del usuario permanece intacta.

### Final de la animación Move — 21 de noviembre de 2026, 0.44.20-lima

La señal Complete del motor podía procesarse antes del callback de dibujo pendiente, que entonces descartaba el último fotograma por encontrar la transición terminada. Además, ocultar la imagen de Move antes del siguiente tick del mezclador podía dejar ver la superficie anterior. Se cede el turno al dibujado antes de marcar Complete; el mezclador oculta la imagen Move junto con la superficie saliente. La imagen final no se mantiene superpuesta durante fundidos de audio más largos, para que el video entrante continúe en vivo.

`--move-completion-headless` usa controles desconectados, imágenes sintéticas y el motor nativo fuera de pantalla, sin crear Application, ventanas ni fuentes de audio. Reproduce un hilo de interfaz ocupado durante los últimos fotogramas: falla antes porque Move oculta la imagen antes de entregarla al mezclador (`.tools/move-completion-red.log`); con la corrección comprueba que se conserva la imagen final azul y pasa (`.tools/move-completion-green.log`). También verifica que editar y recargar los controles conserve por separado posición, escala y suavizado de entrada/salida. Las pruebas no modifican el perfil del usuario. La revisión independiente confirmó el orden de callbacks y la protección al cancelar; queda pendiente la verificación visual en un monitor, respetando la petición de silencio y el uso en la iglesia.

### Buscadores, preparación de YouTube y apertura de Transiciones — 21 de noviembre de 2026, 0.44.19-lima

Biblia conserva la selección normal con ratón y Ctrl+A; Ctrl+F selecciona la consulta completa. Se mantiene Tab entre las partes de una referencia. Medios busca títulos y nombres de archivo ignorando mayúsculas y tildes, también cuando la consulta contiene un acento combinado.

Shift + doble clic en un enlace del orden prepara YouTube sin proyectarlo. La navegación excluye las ventanas que alimentan Programa, su contenido saliente o su audio conservado. F5, Proyectar y las escenas Video/YouTube usan la captura preparada sin volver a navegar; un doble clic normal del orden solicita de nuevo el enlace guardado. Las solicitudes reemplazadas se cancelan y liberan su propio token al terminar. El editor de Transiciones construye y dibuja sus controles por lotes entre actualizaciones de video; bloquea la interacción hasta terminar.

`--reported-input` reprodujo la selección parcial, el bloqueo de arrastre, las búsquedas con tildes y un intervalo de aproximadamente 179 ms entre fotogramas al abrir Transiciones. Las comprobaciones de entrada pasan tras los cambios y el último ensayo de apertura midió 71 ms como intervalo máximo. Esta medición demuestra una reducción, no ausencia absoluta de fotogramas omitidos. Guardar, Cancelar y las pruebas existentes de configuración de transiciones pasaron antes de la solicitud de pruebas silenciosas.

Compilación Release sin errores ni advertencias; 427 pruebas Core y 78 Remote aprobadas. Los ensayos sin ventanas `--youtube-sources` y `--video-scene-selection` pasan (`.tools/youtube-sources-0.44.19.log`, `.tools/video-scenes-0.44.19.log`). La comprobación completa nueva de preparar YouTube y enviarlo por ambas escenas/F5 está implementada en `YouTubeOrderLinkTests.cs`, pero queda pendiente: Chrome cerró el WebSocket de la instrumentación antes de completarla (`.tools/youtube-preparation-check.log`). Se suspendieron los ensayos con ventanas o reproducción al indicar el usuario que estaba en la iglesia; los ensayos nuevos fijan volumen cero y Chrome de prueba usa `--mute-audio`.

### Eliminación visible de notas — 20 de noviembre de 2026, 0.44.18-lima

Cada tarjeta tiene una papelera y el editor muestra Eliminar junto a Proyectar nota. Ambas acciones reutilizan la confirmación, que identifica el título y selecciona No por defecto. Se elimina la nota de la tarjeta elegida aunque otra esté abierta, se guardan los datos y se actualizan lista, filtros y moderador. Se conserva la opción del menú de puntos.

`--notes` falla antes por ausencia del control visible (`.tools/notes-delete-red.log`) y pasa con las nuevas acciones, selección correcta, persistencia, editor de otra nota, eliminación de la última nota y salida privada sin cambios (`.tools/notes-delete-final.log`). Capturas revisadas en `.tools/notes-reference-cards.png` y `.tools/notes/editor.png`. Compilación sin advertencias ni errores y 427 pruebas Core/78 Remote aprobadas (`.tools/notes-delete-release.log`). Las pruebas usan un perfil temporal; no eliminan las notas del usuario.

### Resaltado de botones al hacer clic — 20 de noviembre de 2026, 0.44.17-lima

Los botones compartidos, los controles del reproductor y los estilos de la consola muestran el indicador de foco solo tras entrada de teclado. Un clic conserva el foco lógico para los atajos, pero retira el círculo de foco verde. Se mantienen los estados de selección, reproducción y casillas activadas. El indicador sigue al control enfocado y se limpia al perder el foco; los campos de texto conservan su apariencia de edición.

La prueba `--focus-cues` reproduce el problema al restaurar el disparador anterior: falla en consola y reproductor ampliado por el círculo persistente (`.tools/focus-cues-red.log`). Con la corrección comprueba clic, teclado, traslado y pérdida del foco en pantalla completa y silencio de ambos reproductores (`.tools/focus-cues-final.log`). También pasan los controles de reproducción y arrastre (`.tools/focus-player.log`), compilación sin advertencias ni errores y 427 pruebas Core/78 Remote (`.tools/focus-cues-release.log`).

### Reproductores ampliados de Vista previa y Programa — 20 de noviembre de 2026, 0.44.16-lima

Las ventanas ampliadas comparten OutputPlayerWindow y la barra se superpone a la imagen con el degradado transparente/50/85 %, progreso de ancho completo, botones compactos de pausa, retroceso/avance diez segundos, volumen, tiempo y pantalla completa. Se retira el pie opaco separado, sin añadir Fundido. Repetir, Fijar y Volver al inicio permanecen en el menú contextual. Los controles de volumen aparecen sobre el altavoz. F11 y el botón de pantalla completa alternan el modo; Escape lo abandona conservando tamaño, reproducción y fuente.

Ambos encabezados tienen acceso directo a pantalla completa. La vista ampliada de Vista previa refleja la salida si la consola la está siguiendo; si tiene un video preparado independiente, controla solo su reproductor silencioso. No altera Programa ni habilita el volumen global en esa vista independiente. Si prepara un audio, muestra su carátula sin proyectarlo ni iniciar otro sonido. El botón de pantalla completa de la barra pequeña sigue el anfitrión Vista previa/Programa. Cerrar las ventanas ampliadas mantiene la salida activa. Al cerrar la aplicación se liberan ambas vistas.

`--output-player` aprobó apertura única, salida compartida, pausa/búsqueda, volumen, pantalla completa/restauración, geometría a 480 px, vista previa independiente con el mismo control y cierre sin interrumpir la salida (`.tools/fullscreen-players-test.log`). Se inspeccionó `.tools/preview-player-overlay.png`, con fotograma real y barra sobre la imagen. Se conserva la normalización y la corrección de búfer de audio de la versión anterior.

### Audio por doble clic y continuidad de formatos — 20 de noviembre de 2026, 0.44.15-lima

El doble clic de un archivo de audio en Himnario, Medios y el orden inicia solo su sonido y conserva la escena de Programa; su carátula permanece en Vista previa independiente. Medios usa la misma operación con Enter. Las acciones explícitas de proyectar conservan su intención anterior. Se reutiliza PlayAudioKeepingVisual, ahora admitiendo audio también sobre un video u otra fuente en movimiento: sustituye el sonido anterior sin reemplazar la imagen, y duración/posición/pausa/búsqueda se dirigen al audio elegido. El audio previo del video permanece silenciado durante la transición a otra escena; una transición conservando sonido no recupera ese video por error. PowerPoint nativo en pantalla queda sin sonido cuando se sustituye su canal por un archivo. No se convierten ni se reescriben los archivos del usuario.

Se reprodujeron interrupciones del búfer con señales sintéticas: la entrada se limitaba a 60 ms por delante del reloj y esperaba solo 50 ms para comenzar, aunque el dispositivo podía pedir bloques de 60 ms y FLAC entregaba paquetes de unos 85 ms. El ensayo registró hasta seis vaciados con FLAC (residuo −4 dB) y fallos intermitentes con MP3/Ogg. Ahora el margen cubre al menos un paquete y dos periodos del dispositivo; el arranque exige un bloque completo más 40 ms. El PCM conserva su timestamp y espera hasta el instante de presentación menos la latencia del dispositivo, también en clips que ya terminaron de decodificarse. No reproduce antes por haber decodificado más datos. La entrada suave tras carga/búsqueda pasa de 40 a 100 ms para atenuar el calentamiento variable del decodificador AAC.

La matriz nativa aislada reproduce una señal de 440 Hz codificada en MP3, WAV, FLAC, OGG, WMA, M4A, AAC, AIF, AIFF, OPUS, OGA y M4B; incluye WMA a 22050 Hz mono, 32000/44100/48000 Hz estéreo. Tras la corrección obtuvo cero vaciados en esas pruebas, con residuos de −42 a −77 dB según la compresión. Comprueba además que un paquete futuro permanezca en silencio hasta su timestamp. Evidencias: `.tools/audio-formats-baseline.txt`, `.tools/audio-fix-audio-formats.txt`. No equivale a comprobar cada archivo existente ni la acústica de todos los dispositivos físicos.

Pasaron continuidad de callbacks con bloques de 10/60 ms (`.tools/audio-fix-audio-callback-continuity.txt`), pausa/continuación/búsqueda en WAV/AAC/WMA y video AAC (`.tools/audio-fix-transport-pcm.txt`), conservación de escena/carátula y sustitución de sonido sobre video (`.tools/audio-fix-audio-scene.log`), y reproductor (`.tools/audio-fix-player.log`). Compilación final sin errores ni advertencias, 427 pruebas del núcleo y 78 del mando (`.tools/audio-fix-release.log`). El ensayo histórico split-controls conserva una expectativa de que Video prefiera el clip activo frente al preparado, incompatible con la política actual anterior a este cambio; falla en esa comprobación. Sus rutas nuevas de audio se verifican por separado. No se modifica el volumen global, las mejoras de audio ni los controladores de Windows.

### Opacidad y encaje del reproductor — 20 de noviembre de 2026, 0.44.14-lima

Se volvió a descargar el proyecto de referencia. Su barra usa `from-black/85 via-black/50 to-transparent`, con 40 px de espacio superior para extender suavemente el degradado, 10 px laterales y 8 px inferiores. Se trasladan esos valores a WPF: negro transparente arriba, alfa 128 a mitad y alfa 217 abajo. Se elimina el margen de 4 px de ambos anfitriones, y la barra queda a ras del monitor y recortada por sus esquinas existentes. No se añade el botón Fundido. `--player` aprobó las comprobaciones de alfa, encaje, progreso, controles, teclado y pantalla completa: `.tools/player-opacity.log`; captura `.tools/minimal-player.png`.

### Barra del reproductor según captura — 20 de noviembre de 2026, 0.44.13-lima

La barra compartida que ya controlaba la salida de Himnario y Medios tiene progreso de ancho completo arriba y controles compactos debajo: reproducir/pausar, retroceder/avanzar diez segundos, volumen, tiempo actual/duración y pantalla completa. No incluye botón Fundido; las transiciones del sistema conservan su configuración. El volumen aparece al pasar el cursor o enfocar el altavoz (flecha arriba entra al control), y Escape lo cierra. La barra muestra el tiempo bajo el puntero y el avance usa el verde del tema. Pantalla completa amplía la misma salida, sin un decodificador adicional. El control puede pasar entre Programa y Vista previa como antes.

Verificación: `.tools/reference-player.log` comprueba geometría en dos filas, ausencia de Fundido, volumen, pantalla completa sin reemplazar salida, teclado, traslado a vista previa, arrastre fuera del control, saltos y pausa. `.tools/reference-output-player.log` comprueba el reproductor ampliado. Compilación sin errores ni advertencias y 427 pruebas de núcleo/78 del mando (`.tools/reference-player-release.log`). Captura `.tools/minimal-player.png`. El ensayo histórico `--production-card` aún falla por expectativas anteriores de agrupación de paneles, cantidad de paneles y escenas de un clic; no se usa para validar la barra nueva. Sus comprobaciones de traslado y teclado se verifican directamente en `--player` con el flujo vigente.

### Presentador USB desplegable y Notas del culto — 20 de noviembre de 2026, 0.44.12-lima

El control USB deja de ocupar espacio como un bloque expandido: un botón compacto con icono Lucide USB, estado y teclas abre un panel blanco encima del botón, con interruptor, selección Av Pág/Re Pág o flechas y estado de escucha. Cierra al pulsar fuera o Escape, permite teclado y conserva los registros de teclas globales existentes. La lista solo está activa con el presentador encendido. La selección tiene su propia plantilla clara, sin heredar el fondo oscuro del programa.

Notas del culto incorpora búsqueda, filtros con cantidades y colores (Sermón, Anuncio, Oración, Recordatorio), tarjetas con dos líneas de contenido y fechas relativas, grupos Fijadas/Otras, edición, duplicado, guardado local y selección de notas para el moderador. Los filtros se ajustan en varias líneas si no caben. Los campos JSON son aditivos: conserva los identificadores, títulos, cuerpos y fechas de las notas anteriores. Las notas marcadas con el ojo se ven en una ventana privada y se añaden a las notas nativas del moderador de PowerPoint; las demás quedan fuera. Abrir, editar, fijar o filtrar no cambia la salida. Proyectar nota es una acción explícita y usa el flujo de texto existente; detenerla conserva la presentación PowerPoint retenida.

Las nuevas comprobaciones fallaron primero por faltar filtros y mantenerse el Expander (`.tools/usb-notes-red.log`). Pasaron después guardado/reapertura conservando espacios, categorías, fijación, orden, filtros, proyección explícita, tarjetas con cuatro categorías y Popup USB (`.tools/usb-notes-notes.log`). También pasaron los registros y conflictos de teclas (`.tools/usb-notes-presenter.log`), navegador PowerPoint con geometría de 280/780 px y reproducción nativa (`.tools/usb-notes-powerpoint-card.log`) y moderador (`.tools/usb-notes-powerpoint-moderator.log`). Compilación sin errores ni advertencias, 427 pruebas del núcleo y 78 del mando (`.tools/usb-notes-release.log`). Capturas `.tools/notes-reference-cards.png` y `.tools/usb-popover-reference.png`; los ejemplos de cuatro notas solo se crean en el perfil aislado de pruebas.

### Escena PowerPoint y entrada con transición — 20 de noviembre de 2026, 0.44.11-lima

Se sustituyen los glifos de negro y moderador por los vectores Lucide `monitor-off` y `monitor` usados en la referencia, con licencia incluida. La nueva escena PowerPoint recupera solo presentaciones iniciadas desde Culto Studio, según la aclaración del usuario. Cambiar a otra escena pausa y oculta la copia propia de Office, y volver recupera la misma ventana, diapositiva y paso de animación. Detener o cerrar la salida libera esa copia. Una migración añade el acceso una sola vez sin sustituir las escenas existentes; si después se elimina no vuelve a aparecer.

La entrada usa un fotograma de la diapositiva a resolución de salida como destino del mezclador y conserva la transición del sistema o de la escena. Se elimina el destino negro anterior; al terminar se entrega la salida al reproductor nativo de Office. Para una presentación nueva Office exporta la diapositiva elegida; para una en curso se intenta capturar el HWND propio con sus animaciones y se recurre a la exportación si no entrega píxeles. Las miniaturas pequeñas no se usan para esta transición. Los fotogramas temporales se eliminan al cerrar la salida. En una salida externa se vuelve a mostrar el compositor antes de ocultar la ventana nativa.

Las regresiones fallaron primero por ausencia de la escena, destino vacío y cierre de la presentación al cambiar de escena (`.tools/powerpoint-handoff-red.log`). Pasaron después la conservación del HWND y pasos, entrada con Slide y duración activa, fundido y negro/restauración, reinicio durante una transición previamente pausada y visibilidad de la ventana de congregación. También pasaron biblioteca/miniaturas, moderador y migración conservando escenas y eliminación posterior: `.tools/powerpoint-scene-powerpoint-handoff.log`, `.tools/powerpoint-scene-powerpoint-card.log`, `.tools/powerpoint-scene-powerpoint-moderator.log`, `.tools/powerpoint-scene-scene-config.log`. Compilación sin errores ni advertencias, 427 pruebas de núcleo y 78 del mando: `.tools/powerpoint-scene-release.log`. La prueba de visibilidad de ventana es local; no sustituye una comprobación física con proyector HDMI.

### Explorador de PowerPoint de la referencia — 20 de noviembre de 2026, 0.44.10-lima

El usuario confirmó mostrar también varias presentaciones; esta preferencia sustituye la anterior de mostrar solo la actual. La prueba incorpora tarjetas sin contorno con portada, título legible, cantidad y fecha; búsqueda, importación múltiple y arrastre, renombrado y eliminación de referencias sin borrar originales ni el orden del culto. Incluye miniaturas reales exportadas por Office en un hilo STA, con cancelación y caché por archivo/modificación. La salida conserva PowerPoint nativo y sus animaciones y videos.

Las miniaturas permiten elegir el inicio antes de proyectar y saltar de diapositiva en vivo. Preparar otro archivo permite recorrerlo sin mover la presentación en pantalla. Incluye Proyectar/Detener, negro, pausa y moderador. Al seleccionar un archivo inexistente se vacían las miniaturas anteriores. Las pruebas usan un perfil aislado y presentaciones sintéticas; no modifican los archivos del usuario.

Evidencias: `.tools/powerpoint-browser-native.log`, captura `.tools/powerpoint-browser-native.png` y compilación `.tools/powerpoint-browser-release.log` (sin errores ni advertencias; 427 pruebas del núcleo y 78 del mando aprobadas). Se corrigieron durante la revisión el uso de una imagen del archivo anterior al cambiar la selección y la navegación que afectaba a otra presentación en vivo. La lectura de portadas usa un flujo seekable antes de congelar BitmapImage; las miniaturas no reemplazan la reproducción nativa.

Comprobación actualizada el 14 de noviembre de 2026 en esta PC Windows. Entrega actual 0.40.5 Windows x64 en la ubicación fija `artifacts/CultoStudio`; iniciador `Abrir Culto Studio.cmd`. Las secciones siguientes distinguen las comprobaciones de cada versión.

## Compilación y pruebas

### PowerPoint muestra solo la presentación actual — 20 de noviembre de 2026

El panel deja de reconstruir una lista a partir de la biblioteca y el orden guardados. Conserva únicamente la presentación abierta o preparada durante la sesión; abrir otra sustituye la entrada anterior. El botón Abrir PowerPoint admite un archivo y lo prepara sin incorporarlo automáticamente a la biblioteca. Añadirlo expresamente al orden mantiene el guardado normal del culto. Se conservan las referencias antiguas de la biblioteca y los archivos originales, sin mostrarlos como historial en este panel.

La selección usa un fondo suave sin borde. La plantilla general respeta BorderThickness y solo las filas de este panel usan cero, conservando el estilo de las demás listas. El ensayo `--powerpoint-card` falló primero por recuperar presentaciones guardadas; después aprobó el reemplazo de la presentación actual, el refresco sin acumular entradas, la ausencia de borde y la conservación de archivos y biblioteca. Registros `.tools/powerpoint-current-red.log`, `.tools/powerpoint-current-green.log`; captura `.tools/powerpoint-current-no-outline.png`.

### Prueba descartable del tema lima — 20 de noviembre de 2026

Rama `experiment/tema-lima`, basada en `eba4e36`. La prueba aplica el verde lima #BEF264 a acciones, selecciones y miniaturas; usa fondos #191919/#242424, controles con radio 16, tarjetas de diálogos con radio 24 y paneles de consola con radio 12. Conserva los colores verdes de estados activos, los colores de escenas y pestañas, y el estilo guardado de la Biblia. El mando móvil y su vista previa comparten la paleta.

Se mantiene intacta la distribución 0.44.7 y el iniciador habitual. `Probar diseño lima.cmd` abre la distribución separada `artifacts/CultoStudio-TemaLima`; cerrar la prueba y usar `Abrir Culto Studio.cmd` vuelve al diseño anterior. No se crea un ajuste permanente de tema ni se hace commit del experimento.

Pasaron `--visual-theme`, `--panel-geometry` y `--text-selection`, incluido contraste, geometría, tamaños compactos, texto seleccionado y diálogo remoto. Se corrigió una expectativa de la prueba de geometría: el título nativo de un grupo de pestañas está oculto y no aporta sus esquinas al panel visible. Capturas en `.tools/tema-lima-capturas`; registros `.tools/tema-lima--*.log`. El ensayo de JavaScript del mando móvil también pasó. La compilación completa terminó sin errores ni advertencias, con 427 pruebas del núcleo y 78 del mando aprobadas; registro `.tools/tema-lima-release.log`.

### Escena Video sin recuperación automática de videos guardados — 20 de noviembre de 2026, 0.44.7

La escena Video deja de recurrir a QuickSceneVideo y deja de actualizar ese acceso persistente al usar o elegir un video. Mantiene el orden de prioridad entre el video preparado y el activo, incluida la reproducción que sigue detrás de Logo. Sin ambos, no selecciona un video antiguo. Las escenas configuradas expresamente y el acceso de Imagen conservan su comportamiento.

El ensayo sin ventanas `--video-scene-selection` falló antes del cambio por recuperar el video antiguo y actualizar el acceso persistente. Después aprobaron sus tres comprobaciones: ignorar un video recordado, preferir el preparado y no recordar otro video. Evidencias: `.tools/video-scene-memory-red.log` y `.tools/video-scene-memory-green.log`. El ensayo comprueba la política de selección y guardado, sin abrir reproductores.

### Fondo tenue en pestañas activas — 20 de noviembre de 2026, 0.44.6

La plantilla compartida de las pestañas añade un fondo del color de selección con opacidad de 12 %, visible únicamente al seleccionar la pestaña. El texto, la línea inferior y los colores individuales conservan su funcionamiento. `--tab-text` aprobó las comprobaciones de colores, persistencia, tipografía y tamaño; se inspeccionó la captura `.tools/visual-theme/tab-text.png`. La compilación y el ensayo se registraron en `.tools/tab-background-build.log` y `.tools/tab-background-smoke.log`.

### Protección contra dos consolas con ajustes diferentes — 20 de noviembre de 2026, 0.44.5

El usuario confirmó que volvió a configurar hoy los colores de la Biblia y las transiciones después de encontrarlos restablecidos. El archivo actual contiene sus ajustes personalizados. En una copia aislada se verificó que sobreviven a tres ciclos de carga y guardado; también se reprodujo que una segunda ventana con datos antiguos puede sobrescribir los ajustes recién guardados por otra. Esto demuestra una vía de pérdida de datos, sin demostrar que fuera el origen histórico de este reporte.

La aplicación mantiene ahora un archivo abierto en exclusiva en la carpeta del perfil durante toda la sesión. Una segunda copia que incluya esta protección se detiene antes de crear su consola y cargar o guardar el espacio de trabajo. La exclusión depende del perfil, no de la carpeta del ejecutable; Windows la libera al terminar el proceso. Los perfiles aislados de pruebas pueden abrirse simultáneamente. Las versiones anteriores a esta protección deben cerrarse antes de usar la nueva.

La regresión falló primero porque permitía abrir dos sesiones sobre la misma carpeta. Con la exclusión activa pasó: segunda apertura rechazada, perfil independiente permitido y reapertura tras liberar el archivo. La compilación completa terminó sin errores ni advertencias, con 427 pruebas del núcleo y 78 del mando aprobadas. También pasaron el arranque nativo, las cuatro comprobaciones específicas del editor de Biblia y las ocho del editor de transiciones. Se ajustó el cierre del host de pruebas para liberar su sesión explícitamente, ya que usa Dispatcher.Run en lugar de Application.Run y no ejecuta OnExit.

Se respaldó el perfil actual en `%LOCALAPPDATA%/CultoStudio/Respaldos/Ajustes-20261120/workspace.json`. Se cerró normalmente la versión 0.44.4, se comprobó que los ajustes de Biblia, transiciones y perfiles no cambiaron al guardar y se inició 0.44.5. Evidencias: `.tools/settings-stale-window-repro.log`, `.tools/settings-session-red.log`, `.tools/settings-session-green.log`, `.tools/settings-release-build.log`, `.tools/settings--native-startup.log`, `.tools/settings--bible-style-save.log` y `.tools/settings--transition-settings.log`.

### Captura Full HD conservando la reducción de carga — 20 de noviembre de 2026, 0.44.4

Programa solicita ahora 1920 × 1080 al motor de captura. Se conservan los 30 FPS, la miniatura de YouTube a 320 × 180, las optimizaciones de copia y la cadencia original de los videos locales. La salida HDMI sigue usando el tamaño de la pantalla elegida; en una pantalla Full HD la captura ya no se amplía desde 720p.

La regresión `--capture-local` falló primero al exigir 1920 × 1080 a la captura anterior de 1280 × 720. Tras el cambio aprobó sus 37 comprobaciones, con 30,0 actualizaciones por segundo: captura Full HD, miniatura pequeña, imagen en ambos monitores locales y cambios de tamaño sin reiniciar el motor ni errores. Evidencias: `.tools/capture-1080-red.txt`, `.tools/capture-1080-green.txt` y `.tools/capture-1080-green.log`. La fuente es sintética; no demuestra por sí sola ausencia de lag con el contenido y la carga de Chrome y OBS del usuario.

La compilación completa terminó sin advertencias ni errores: 426 pruebas del núcleo y 78 del mando aprobadas. Se publicó la versión 0.44.4 en `artifacts/CultoStudio-0.44.4` y el iniciador habitual apunta a ella; el proceso anterior abierto no se cierra automáticamente. La suite adicional `--window-capture` falló dos veces esperando cambios de color en su fuente sintética de 320 × 180, antes de llegar al caso de 1080p; poner temporalmente esa fuente en primer plano no resolvió el fallo y se retiró ese cambio. Esta suite no se considera aprobada. Evidencias: `.tools/capture-1080-release-build.log`, `.tools/capture-1080-native.txt` y `.tools/capture-1080-native-visible.txt`.

### Reducción de carga con YouTube y OBS — 0.44.3

El usuario reportó lag en la PC y el reproductor tras activar 60 FPS. Se encontraron dos procesos de captura de 1280 × 720: Programa y la miniatura de la lista de YouTube. Las capturas y Move vuelven a 30 FPS; las fuentes HTML nuevas también usan 30 por defecto. Se conservan las copias en bloque, la conversión vectorial y la cadencia original de los videos locales.

La miniatura ahora solicita 320 × 180 al motor, sin reducir la captura de Programa. Para una miniatura y una captura en programa, el volumen BGRA configurado pasa de unos 442 MB/s a 117 MB/s antes de otras copias. Es un cálculo del tamaño y frecuencia de los cuadros, no una medición de CPU o GPU.

`--capture-local` falló primero porque la miniatura real seguía creando una imagen a 720p. Tras corregirla, aprobó sus 37 comprobaciones: miniatura real a 320 × 180, programa conservado a 1280 × 720, 30,0 actualizaciones por segundo y cambios de tamaño sin recrear el motor ni errores de reproducción. Evidencias: `.tools/capture-lag-thumbnail-red.txt`, `.tools/capture-lag-local-green.txt` y `.tools/capture-lag-local-green.log`. La prueba es sintética; la mejora percibida en la sesión de Chrome y OBS del usuario requiere su valoración.

Move aprobó sus 23 comprobaciones, con 29,2 FPS observados. La compilación completa terminó sin advertencias ni errores, con 426 pruebas del núcleo y 78 del mando aprobadas. Registros `.tools/capture-lag-move-green.txt` y `.tools/capture-lag-release-build.log`.

### Motor y transiciones a 60 FPS — 19 de noviembre de 2026, 0.44.2

La inicialización común de OBS ahora solicita 60 FPS tanto para captura como para Move. Las fuentes animadas de Move pasan de un temporizador de 33 ms a 1/60 s, y las fuentes HTML nuevas usan 60 FPS por defecto. Se respetan los FPS explícitos de fuentes HTML guardadas y la cadencia original de los archivos de video; en el perfil local no había fuentes HTML con FPS explícitos.

El ensayo con dos videos Full HD a 60 FPS detectó además trabajo excesivo al copiar memoria y establecer la opacidad. `SharedVideoFrame` usa copia en bloque con `Marshal.Copy`, reteniendo el handle de la vista durante el acceso; conserva las barreras de memoria y la comprobación de secuencia para no publicar cuadros incompletos. La conversión RV32 a BGRA opaco usa bloques vectoriales y una cola escalar; el callback nativo de imagen se compila con optimización desde su primera ejecución. No se cambian los tiempos del video ni el audio. Referencia primaria del bucle de copia genérico sustituido: [SafeBuffer de .NET 10](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/System/Runtime/InteropServices/SafeBuffer.cs).

Las regresiones iniciales detectaron Move a 29,4 FPS, el temporizador de 33 ms y una transferencia Full HD que tardaba 20,54 ms, por encima del presupuesto de 16,67 ms. La comprobación de copia y los 25 casos de navegador/protocolo compartido pasaron tras la corrección, incluida la concurrencia entre productor y lector. El ensayo final de video midió 60,0 FPS antes de Move; la transferencia de sus dos fuentes Full HD tardó 9,08 ms de mediana y 12,26 ms de máximo, sin asignaciones de imágenes completas en ese paso. Durante Move se observaron 166 imágenes y 54,3 FPS mediante sondeo de la salida WPF. Son mediciones de prueba, no una garantía de 60 cuadros únicos constantes con cualquier equipo, contenido o carga.

La compilación completa terminó sin advertencias ni errores, con 426 pruebas del núcleo y 78 del mando aprobadas. La regresión final de Move aprobó sus 23 comprobaciones y midió 58,8 FPS en la transición entre imágenes, incluida recuperación ante fallo del efecto e interrupción con Corte.

Evidencias: `.tools/all60-native-move-red.txt`, `.tools/all60-native-move-final.txt`, `.tools/all60-live-move-red.txt`, `.tools/all60-live-move-green.txt`, `.tools/all60-live-move-single-engine.txt`, `.tools/all60-live-move-vector.txt` y `.tools/all60-release-build.log`. La prueba final sustituye la consola abierta por el host de ensayo para no duplicar motores de reproducción durante la medición; YouTube y OBS permanecen abiertos.

### Captura de ventanas a 60 FPS — 19 de noviembre de 2026

OBS mostraba 60 FPS mientras el motor de captura de Culto Studio inicializaba su salida a 30 FPS. La captura ahora solicita 60 FPS; el proceso separado de transiciones Move conserva 30 FPS. La resolución, el recorte y el audio de Chrome mantienen sus contratos anteriores.

La regresión nativa `--window-capture` mide la entrega de BGRA a 1280 × 720 durante 2,2 segundos después del calentamiento: falló con 29,9 FPS antes y pasó con 60,1 FPS después. Pasaron sus 17 comprobaciones, incluidas oclusión, transformación, recorte y cierre de la fuente. `--capture-local` mide además las actualizaciones de la imagen WPF del programa: 30,0 por segundo con el motor anterior y 60,4 con el nuevo. Sus 34 comprobaciones incluyen los dos monitores locales y maximizar/restaurar sin reiniciar la captura. Son mediciones con una fuente sintética propia; no miden los cuadros únicos ni el retardo del video de YouTube del usuario.

Evidencias: `.tools/capture-60fps-red.txt`, `.tools/capture-60fps-green.txt`, `.tools/capture-60fps-native.log`, `.tools/capture-60fps-local.txt` y `.tools/capture-60fps-local-green.txt`. La ejecución final de los monitores usa `.tools/Capture60Smoke` con el motor de prueba aislado de la instalación abierta.

### Distribución completa sin internet — 16 de noviembre de 2026

El paquete completo añade `App/Content` con un manifiesto de rutas relativas, 613 himnos de la carpeta del himnario, 11 Biblias y 8 fondos. `prepare-complete-content.ps1` recibe esas fuentes explícitas; no copia el perfil, sus cultos, notas ni ajustes. `package-release.ps1 -ContentDirectory` incluye el contenido, lo registra con SHA-256 en el manifiesto general y produce una edición `-Completo.zip`. El instalador conserva el perfil existente y no inicia la aplicación automáticamente.

En un perfil nuevo, `WorkspaceStore` carga las referencias a los himnos desde la ubicación de esa instalación, instala las versiones bíblicas faltantes y selecciona RVR1960 como Biblia inicial. Los fondos quedan disponibles para elegirlos; no se hereda el logo de la iglesia que preparó el paquete. Se mantiene la bienvenida, la configuración de iglesia y el culto de ejemplo. En perfiles existentes no se carga ni se sustituye automáticamente la biblioteca. La edición ligera sigue funcionando sin `Content`.

`--bundled-content` pasó las pruebas sintéticas de rutas en otra PC, carga inicial, Biblia activa, ausencia de identidad personal, rechazo de rutas que escapan del contenido, perfil existente intacto y edición ligera. La prueba con el contenido real cargó todos los himnos, Biblias y fondos, comprobó rutas existentes y números de himno únicos, y confirmó la Biblia inicial de 1960. Registros `.tools/bundled-content-tests.log` y `.tools/complete-content-validation.log`. El instalador se probó en carpetas aisladas con y sin perfil existente, sin accesos directos ni inicio del programa (`.tools/complete-installer-validation.log`). La compilación aprobó 335 pruebas del núcleo y 66 del mando, sin advertencias ni errores (`.tools/complete-release-build.log`).

### Grano fino al reproducir audio de 44,1 kHz — 16 de noviembre de 2026

Se reprodujo una degradación que la prueba de continuidad no detectaba: no había pausas largas ni saltos grandes, pero la salida PCM de Catedral añadía ruido fino y alteraba la forma de onda al convertir AAC de 44,1 kHz a los 48 kHz de su proveedor. WAV de 48 kHz permanecía limpio. Uno de los himnos de la biblioteca también usa AAC de 44,1 kHz. El motor ahora selecciona explícitamente el remuestreador Speex de calidad 10, incluido en la distribución, en lugar de permitir la selección automática del conversor por vecino más cercano. No se añadió ningún paquete ni se retiró el efecto Catedral. Referencias primarias: [remuestreador de vecino más cercano](https://raw.githubusercontent.com/videolan/vlc/3.0.x/modules/audio_filter/resampler/ugly.c), [Speex y niveles de calidad](https://raw.githubusercontent.com/videolan/vlc/3.0.x/modules/audio_filter/resampler/speex.c).

`--audio-resampler` decodifica a memoria con el mismo contrato S16N/48 kHz de Catedral, sin reproducir sonido ni incluir audio de otras aplicaciones. Ajusta una senoide de referencia sobre tres segundos de muestras y mide el residuo. AAC falló antes con +6,66 dB de residuo respecto a la referencia y pasó después con −72,85 dB; WAV conservó −81,72 dB. Registros `.tools/audio-resampler-red.txt` y `.tools/audio-resampler-green.txt`. La diferencia del residuo incluye el error de fase/frecuencia introducido por la conversión; no representa una medición exclusiva de ruido acústico.

`--audio-noise` añade una comprobación audible mediante loopback de Windows con WAV, AAC y video Full HD: continuidad, saltos pequeños y fidelidad de la forma de onda. Requiere pausar las otras aplicaciones, porque captura el dispositivo completo. Las primeras medidas de continuidad por sí solas pasaron y no se consideraron suficientes para descartar los microchasquidos comunicados por el usuario; una repetición mientras sonaba otro medio quedó contaminada y no se usa para evaluar la corrección. Los archivos de diagnóstico se guardan en `.tools/audio-noise/`.

La comprobación final aisló temporalmente el canal de Chrome y lo restauró al terminar. Pasaron los seis casos de salida real (WAV/AAC/video Full HD por DirectSound y Catedral) sin saltos ni huecos: residuo AAC −74,79 dB en salida normal y −73,35 dB en Catedral; video −74,82 y −73,37 dB. Registro `.tools/audio-noise-isolated-final.txt`; restauración del canal en `.tools/audio-noise-isolated-final.log`. También se decodificaron a memoria muestras de un himno AAC de la biblioteca con el motor corregido (`.tools/audio-resampler-real-media.txt`). La compilación pasó con cero advertencias y errores, 335 pruebas del núcleo y 66 del mando. La DLL publicada quedó instalada en el acceso habitual, verificada por SHA256. La valoración auditiva con los medios del usuario sigue requiriendo su comprobación.

### Panel compacto de PowerPoint — 16 de noviembre de 2026

Se sustituyeron las filas de botones extendidos por acciones de ancho natural y una barra de transporte con los estilos de iconos del reproductor del sistema. El acceso al moderador es un botón de monitor con descripción y nombre accesible; las opciones del presentador USB se despliegan cuando se necesitan. La barra se ajusta al ancho disponible manteniendo sus controles agrupados. No se modificó la reproducción.

`--powerpoint-card` pasó sin fallos: controles visibles, opciones USB desplegables, restauración de espacios anteriores, importación y selección que conserva la salida actual. Se comprobaron los límites de todos los controles en paneles de 280 y 780 píxeles y se revisaron las capturas `.tools/powerpoint-card-280.png` y `.tools/powerpoint-card-780.png`. Registro `.tools/powerpoint-card-compact-final.log`. La comprobación de selección compara la salida previa, porque el arranque puede haber creado ya la salida negra de espera.

### Nitidez de la vista de moderador — 16 de noviembre de 2026

La vista local ampliaba el reflejo del monitor pequeño de la consola: el ensayo midió una ventana nativa de 306 × 172 píxeles para un área de moderador de 624 × 409. Ahora la presentación nativa se aloja directamente en la vista de moderador y se ajusta a sus píxeles físicos; la consola y su vista previa reflejan esa superficie. Con HDMI se conserva la ventana nativa de la pantalla externa. Al minimizar o cerrar el moderador se devuelve la presentación a la consola antes de destruir el HWND, conservando diapositiva y paso de animación. La miniatura siguiente usa reducción de imagen de alta calidad.

La regresión falló antes porque la superficie nativa era menor que el área mostrada. Después midió 624 × 409 para 624 × 409 y pasó el ensayo completo de moderador: cambios físicos de la animación, maximización sin ampliar una imagen menor, minimizar/restaurar sin reiniciar, notas, negro, nueva presentación y cierre sin detener la salida. Registros `.tools/powerpoint-moderator-resolution-red.log` y `.tools/powerpoint-moderator-resolution-final.log`. La comprobación corresponde al monitor local; no se realizó una comparación física de nitidez en HDMI.

### Vista de moderador de PowerPoint — 16 de noviembre de 2026

El botón «Vista de moderador» del panel PowerPoint abre una ventana de Culto Studio durante la presentación. Refleja la salida nativa actual sin otro reproductor y muestra una miniatura estática de la siguiente diapositiva y las notas del cuerpo de la página de notas, excluyendo cabeceras, pies y números. La lectura/exportación solo ocurre al abrir la vista o cambiar de diapositiva. Incluye navegación por animaciones, pausa/continuación, reinicio, negro y tamaño de notas ajustable. Cerrar esta ventana conserva la presentación; detener la salida borra sus notas y desactiva la navegación. No abre la ventana de edición de Office ni otra presentación.

`--powerpoint-moderator` falló inicialmente por la ausencia del acceso. El ensayo final pasó sin fallos: notas y miniatura, cambios de píxeles físicos en la vista actual al avanzar una animación, navegación al final sin miniaturas/notas anteriores, negro/restauración, apertura única, cierre sin detener la presentación, nueva presentación con la vista abierta y conservación de documentos ajenos. También se comprobaron los controles a 900 × 600 con notas largas a 36 puntos. Registro `.tools/powerpoint-moderator-final.log`; capturas `.tools/powerpoint-moderator-physical.png` y `.tools/powerpoint-moderator-compact.png`. La miniatura siguiente representa la siguiente diapositiva, no el siguiente paso de animación. La prueba física se realizó en el monitor local; el proyector HDMI queda pendiente de verificación del usuario.

La compilación/publicación pasó con cero advertencias y errores, 335 pruebas del núcleo y 66 del mando. El ensayo nativo completo de PowerPoint encontró inicialmente las teclas USB ocupadas mientras la aplicación habitual seguía abierta. Tras cerrarla pasó completo sin fallos, incluidos controles USB, animaciones y video con cambios de píxeles físicos (`.tools/powerpoint-moderator-regression-final.log`). Se instaló la DLL publicada en el acceso habitual y se verificó su SHA256 contra el paquete preparado.

### PowerPoint sin títulos en la salida — 16 de noviembre de 2026

Se reprodujo el fallo de arranque con una presentación abierta sin ventana de edición: Office reutilizaba su marco vacío al ejecutar la presentación y el programa lo descartaba porque solo aceptaba HWND nuevos. La detección ahora admite también un marco de PowerPoint existente cuyo título cambió al de la copia propia durante `Run`, conservando el rechazo de ventanas preexistentes sin cambios. La superficie de espera/salida de PowerPoint queda negra y no dibuja el nombre del archivo ni el cuerpo del cue. La ventana propia se oculta antes de cerrar la presentación.

La regresión del nombre falló antes del cambio, junto con cuatro pruebas nativas de arranque. Después pasaron la ausencia de texto en entrada/salida, apertura sin ventana de edición, animaciones por clic, avance/retroceso, video incrustado con cambios de píxeles reales, pausa, negro, controles y conservación del archivo original y de las presentaciones ajenas. Registro `.tools/powerpoint-green.log`. El motor sigue siendo Microsoft PowerPoint instalado, automatizado en segundo plano; no es un lector de PPTX independiente de Office. La salida HDMI física queda pendiente de comprobación del usuario.

### Cambios de salida de audio y selección de medios — 16 de noviembre de 2026

DirectSound y los proveedores WASAPI quedaban ligados al dispositivo inicial. Un seguimiento del dispositivo predeterminado de Windows, cada 500 ms, vuelve a seleccionar la salida de DirectSound o sustituye únicamente el destino WASAPI; conserva decodificador, posición, pausa, ganancia y procesamiento Catedral. No escribe volumen ni silencio global de Windows. Las dos pruebas de coordinación cubren cambios, desconexión/reconexión y reintentos. `--audio-device-rebind` pasó 12 comprobaciones nativas de reconexión al mismo dispositivo, posición, pausa/continuación, ganancia y volumen/silencio global intactos. El cambio con un adaptador físico queda pendiente de verificación del usuario. Registro `.tools/audio-device-rebind-result.txt`.

Se reprodujo una selección perdida cuando un escaneo de la carpeta sustituía el objeto del archivo entre pulsación y liberación: se comparaban referencias aunque el ID de archivo fuera el mismo. La liberación ahora reconoce el ID estable y utiliza los datos actualizados. La regresión falló antes y pasó después. `--bible-to-video` también verifica con eventos WPF el cambio con Biblia quieta o animada, miniaturas parcialmente visibles y actualización de carpeta; `--content-drag` comprueba los arrastres. La pérdida completa del doble clic comunicada por el usuario no se reprodujo de forma estable; no se atribuye exclusivamente a este caso. Registros `.tools/bible-to-video-regression-red.log` y `.tools/bible-to-video-green.log`.

### Catálogo de 291 efectos de texto — 16 de noviembre de 2026

`BibleTextTransitionCatalogTests` comprueba los 291 IDs únicos, las doce familias, los tres alcances y las ocho variantes, persistencia, compatibilidad con los tres efectos anteriores, valores inválidos y favoritos. Pasaron las 333 pruebas de Core. `--bible-tools` verifica búsqueda sin tildes, filtros sin perder selección, favoritos, guardado y cancelación, además de capturas a 1180 y 940 píxeles con nombres largos y duración visible.

`--bible-styles` recorre los 288 presets nuevos y verifica fragmentos animados y cancelación. Ensaya cada familia y alcance en salida directa y mezclada, conserva el fondo y el texto nativo al terminar, y cubre pasajes extensos, negro y sustitución por otro contenido. La reconstrucción de los fragmentos compara los píxeles originales para pasaje/líneas/palabras, cursiva, sombra/resplandor y las tres alineaciones: los 18 casos registraron diferencia máxima cero. Registros `.tools/bible-catalog-editor.log` y `.tools/bible-catalog-renderer.log`; capturas en `.tools/bible-preset-coverage/`.

### Volumen continuo desde el mando móvil

El mando envía el volumen durante el evento `input`, sin esperar a soltar el deslizador ni bloquearlo durante la petición. Agrupa los cambios con un intervalo de 50 ms, mantiene una sola petición de volumen activa y conserva únicamente el último valor pendiente. El evento `change` cubre también el valor final. Las lecturas de estado anteriores al movimiento o a su confirmación no sustituyen el porcentaje y la posición nuevos.

`tests/Culto.Remote.Tests/browser/volume.cjs` se ejecutó con Playwright y Edge sin interfaz. Falló antes del cambio porque no se enviaba nada antes de soltar. Después pasaron el arrastre continuo, control habilitado durante el envío, entrega del valor final con cambios de dirección y red lenta, ausencia de peticiones simultáneas, protección ante una lectura de estado retrasada y aviso de un comando rechazado.

### Notas locales y vaciado del orden

Notas sustituye a Texto conservando el identificador de panel para recuperar las distribuciones anteriores. Guarda una lista independiente de notas con título, cuerpo, fecha, búsqueda y autoguardado en el espacio local; el cierre también guarda la edición pendiente. Las notas no preparan ni proyectan contenido. Los anuncios siguen disponibles desde Agregar en el orden mediante su propio editor.

`--notes` verifica los controles retirados, creación de varias notas, guardado automático sin botón, conservación de sangrías y tildes, búsqueda por contenido y recuperación en una segunda ventana recién iniciada. Comprueba la eliminación de una nota y que vaciar el orden persista sin eliminar notas o biblioteca ni cambiar el contenido o la instancia de salida. Capturas en `.tools/notes/`. `--bible-projection` verifica envío, rangos, selección múltiple y arrastre al orden con los botones retirados.

### Colores de las pestañas seleccionadas

Himnario utiliza amarillo suave; Biblia, azul; YouTube, rojo; Medios, amarillo de carpeta; PowerPoint, naranja; Texto, violeta, y Lista de videos, verde menta. El texto seleccionado cambia a claro en YouTube y PowerPoint para conservar contraste. Los paneles adicionales reciben un color aleatorio que no coincide con los colores reservados ni con los ya asignados; se conserva en `WorkspaceData.PanelTabColors` al guardar el espacio de trabajo. `--tab-text` comprueba las siete selecciones, contraste, veinte asignaciones distintas, persistencia y un panel nuevo incorporado a la tira.

### Revisión completa de tipografía de la interfaz

`--text-audit` recorre las siete pestañas de fuentes a 1480×900 y 1200×680, los menús y submenús visibles, un panel desacoplado, la tarjeta de arrastre y quince ventanas y variantes de diálogo de la aplicación. Incluye tamaños compactos, el editor del mando, texto con acentos y cifras. El inventario y las capturas quedan en `.tools/text-audit/coverage.txt` y `.tools/text-audit/`. La comprobación exige la fuente de consola en las etiquetas, al menos 12 DIP y ausencia de transformaciones que reduzcan ese tamaño o sombras que rastericen contenedores con texto. Las fuentes de contenido proyectado elegidas por el usuario se verifican aparte con las pruebas de estilo y editor bíblico.

Se eliminaron las sombras de los contenedores con texto; las pestañas usan desplazamiento horizontal para conservar sus nombres y la vista del teléfono desplaza su contenido en lugar de reducir sus letras. También se revisaron las etiquetas creadas por código, las descripciones de listas, los estados desactivados y el contraste de la selección pastel. `--typography`, `--visual-theme`, `--panel-visibility`, `--content-drag` y `--output-player` pasaron.

Se normalizaron a UTF-8 tres archivos de la integración de navegador que usaban Windows-1252. La auditoría comprueba también la codificación del código de interfaz de escritorio y del mando, y utiliza muestras con tildes, ñ y cifras.

El mando web se comprobó con Edge sin interfaz a 320, 360, 390, 768 y 1200 píxeles de ancho, fuentes locales y nombres largos. No se detectaron etiquetas por debajo de 12 px, desbordamiento horizontal ni recortes de botones, nombres o estados. Resultados y capturas: `.tools/text-audit/web/`. Los controles del sistema operativo conservan el renderizado de Windows.

### Biblia: doble clic y fondo compartido - 0.40.5

La búsqueda reconoce prefijos únicos de al menos tres caracteres y errores de una letra en nombres de al menos cuatro caracteres (inserción, omisión, sustitución o inversión contigua). Los nombres y alias exactos conservan prioridad y los libros numerados no cambian de número. Las coincidencias ambiguas no se eligen automáticamente. TrySearchBook se comparte entre referencias, capítulos, búsqueda unificada y segmentación del editor; la importación conserva TryBook estricto. Las pruebas específicas de búsqueda, edición, capítulos y pasajes pasaron 71 casos, incluidos `hebreo 5 1`, prefijos, errores y ambigüedades. Registros bible-tolerant-red.log y bible-tolerant-green.log.

Se reprodujeron dos problemas de estado con --bible-projection: el segundo clic volvía a preparar el pasaje y la vista previa recién preparada se sustituía por la imagen anterior de la salida durante el fundido. PrepareBibleSelection reutiliza su selección preparada y SyncPreviewSource conserva el nuevo versículo hasta terminar la transición. El temporizador existente devuelve después la vista previa al monitor de salida.

Con el fondo bíblico real de unos 12 MB, sin modificar el archivo ni los datos del usuario, la preparación tardó 190,4 ms y el envío 207,0 ms antes de compartir la imagen decodificada. ReadBibleBackground conserva únicamente el último fondo congelado, identificado por ruta, fecha de modificación y tamaño. La prueba final midió 1,4 ms para preparar y 1,4 ms para enviar, sin contar el fundido configurado ni prometer ese tiempo para cualquier equipo. La primera carga sigue decodificando la imagen.

La prueba falló antes de cada corrección y pasó después. Se verificaron también reemplazo/eliminación del fondo, selección múltiple, rangos, Enter y adición/arrastre al orden. Registros .tools/bible-projection-red.log, bible-background-red.log y bible-projection-final.log; cero fallos en el ensayo final. No se ejecutaron suites generales. La percepción del parpadeo en la proyección física queda pendiente de confirmación del usuario.

### Clic real en la X del reproductor - 0.40.4

Se reprodujo el tirón al mantener brevemente pulsada la X nativa mediante un gesto de mouse real sobre una ventana de prueba, usando un himno Full HD disponible y una copia aislada del espacio de trabajo. Cerrar por código no ejercitaba ese recorrido: el seguimiento nativo del botón retenía las llamadas del Dispatcher que entregan imágenes a las dos salidas. Con el gesto nativo se midieron 149,3 ms entre imágenes y 132,5 ms entre ciclos de render en floating-caption-before.log. Interceptar WM_NCLBUTTONDOWN no lo evitó (floating-caption-after.log).

OutputPlayerWindow ahora usa WindowChrome y botones WPF para minimizar, maximizar y cerrar, sin el bucle nativo del botón de cierre. La barra conserva título, movimiento y redimensionado; desaparece en pantalla completa. Se retiraron la reutilización oculta de ventana y el TryLock añadidos en el intento anterior: no eran la causa comprobada. Con el mismo gesto real, himno y proyección, el resultado final fue 41,4 ms entre imágenes y 29,0 ms entre ciclos de render (floating-caption-final.log). El reproductor y el decodificador siguen siendo los mismos durante la prueba, y cerrar la vista no detiene el archivo. Se verificaron además los controles del reproductor en floating-player-controls-0404.log. No se ejecutaron suites generales.

Corrección del diagnóstico anterior: los intervalos de 80 ms del primer video sintético correspondían a huecos en sus marcas de tiempo al concatenarlo; no eran evidencia del fallo. Se generó un video continuo, se separó el cierre por código del clic nativo y se comprobó el gesto que produce el bloqueo antes de aplicar esta corrección. No se modificaron los archivos del himnario ni el espacio de trabajo real.

### Cierre del reproductor flotante - 0.40.3

La X oculta y reutiliza una única OutputPlayerWindow; desconecta sus fuentes de monitor y suspende las actualizaciones mientras está oculta. Cerrar Culto Studio sigue destruyendo esa ventana y liberando sus recursos. Así no se destruye el destino de render de una ventana compartiendo el video durante su reproducción. CompositedVideo usa TryLock con espera cero antes de copiar: si WPF aún utiliza esa imagen se omite esa presentación, sin bloquear el búfer compartido con VLC.

Prueba limitada al fallo: un video sintético Full HD de 15 segundos, cinco aperturas/cierres, identidad de ventana y decodificador, reproducción activa y entrega de imágenes. --floating-continuity reproduce la destrucción anterior (floating-view-red.log) y pasa con la vista reutilizada (floating-view-green.log). Los cierres bajaron de aproximadamente 6–9 ms a 5–7 ms en esta muestra; se siguieron observando intervalos aislados de hasta 80 ms entre imágenes, tanto antes como después. No se presenta esto como garantía de ausencia absoluta de tirones: falta confirmar el síntoma percibido por el usuario. --output-player pasó sus controles de pausa, seek, volumen, tamaño, pantalla completa y cierre. Registros .tools/floating-controls-final.log, floating-continuity-before.log y floating-continuity-after.log. No se repitieron suites generales de captura, PowerPoint o mando.

### Interfaz sencilla e instalación fija - 0.40.2

Se retiran Progreso, su cálculo periódico, el botón/editor de Notas y los eventos de edición asociados. Cue.Notes permanece en los datos para conservar archivos anteriores y cultos guardados. La selección del orden prepara el contenido directamente. El iniciador deja de referenciar una carpeta numerada y utiliza artifacts/CultoStudio, que es también el destino predeterminado de build.ps1 -Publish. Antes de publicar, el script comprueba que el ejecutable de ese destino no esté abierto. Se mantienen los directorios de datos existentes; no se incorpora descarga automática de actualizaciones.

Comprobación limitada al cambio: --simple-console falla antes y pasa después, confirmando ausencia de los controles y selección del orden; compilación/publicación en stable-install-publish.log. La prueba de cultos guardados deja de llamar al editor retirado y conserva sus comprobaciones de persistencia de notas antiguas. No se ejecutaron las suites de reproducción o captura para este cambio de interfaz y ruta de instalación.

### Limpieza y refresco de PowerPoint - 0.40.1

Se eliminan la casilla oculta KeepMediaAudioCheck, su persistencia y las ramas del modo permanente en el mezclador; permanecen las operaciones explícitas TransitionVisual/PlayAudioKeepingVisual y el retorno a la posición actual. Se retiran siete recursos XAML sin consumidores, eventos desconectados, la animación Reveal sin llamadas y el modo de videos inalcanzable del antiguo diálogo SavedSets. El diálogo de cultos guardados y la tarjeta real de listas permanecen. La lista activa se guarda en una referencia a SavedSet, sin construir un ComboBox invisible. Cue.Copy centraliza las copias independientes, incluidas las opciones de captura y navegador y la regeneración explícita de IDs para contenidos añadidos al orden. Reducción neta de código de producción: 216 líneas antes de documentación y versión; ninguna dependencia añadida o eliminada.

PowerPoint no enumera ni ordena biblioteca/orden cuando su pestaña está oculta: refresca al activarse y conserva la selección. Se comprueban cero notificaciones de colección durante cambios ocultos y la recuperación al activar. La instalación de Office se consulta una vez por proceso, en lugar de hasta dos consultas por actualización de 350 ms; instalar Office durante la sesión requiere reiniciar Culto Studio. Los cambios de imagen/audio y el control USB mantienen sus rutas actuales.

La prueba nueva de copias falla antes y pasa después; 263 pruebas del núcleo y 66 del mando aprobadas. --powerpoint-refresh reproduce la reconstrucción oculta antes del cambio y pasa después. Mezclador nativo: --split-media 83 comprobaciones, --persistent-media 49 con operaciones explícitas (incluye volumen nativo, fundido de salida de 1200 ms, identidad del decodificador y cancelación) y --ended-media 13 (ninguna lectura posterior revive un archivo terminado). Se actualizan pruebas antiguas de paneles: diez contenidos, monitor combinado fijo, fuente local compartida y mínimos de tamaño actuales; permanecen migraciones antiguas, rechazo de distribuciones inválidas, recuperación de ventanas flotantes, redimensionado en vivo y preservación de contenido. Registros de esta entrega: .tools/cleanup-*.log.

Verificación final: compilación/publicación sin advertencias ni errores en cleanup-release-build.log; PowerPoint nativo y canal de presentador USB aprobados en cleanup-powerpoint-final.log, incluido importar tras restaurar una distribución antigua y refrescar al abrir la pestaña. Pasaron workspace, panel-sizing, panel-visibility y docking; también split-controls, video-lists, saved-sets, hymn-playlist, backdrops, player y youtube-controls. Captura nativa --capture-recovery: 49 comprobaciones aprobadas de recuperación de imagen, identidad de origen, cambios de recorte, pausa/restauración con negro/logo y liberación de procesos/audio. No se midió una mejora global de FPS o RAM: la optimización verificada es la supresión de reconstrucciones de lista mientras PowerPoint está oculto y de consultas repetidas de disponibilidad de Office.

### Tarjeta PowerPoint y presentador USB - 0.40.0

PowerPoint tiene pestaña propia junto a Lista de videos en Principal, Compacta y Proyección. Importa la misma biblioteca existente, incluye las presentaciones del orden y conserva la selección como vista previa hasta pulsar Proyectar. La tarjeta reúne controles de archivo, Anterior/Siguiente, pausa, reinicio, estado de salida y contador de diapositivas. Se migra la distribución anterior añadiendo únicamente el nuevo panel. El selector USB comparte el registro global existente y permite Av Pág/Re Pág o flechas, con activación y estado visibles.

Se corrigió la pérdida de pulsaciones de avance durante el fundido de audio: la navegación pendiente conserva una cola de pasos ligada a la presentación, procesada al terminar el fundido; un cambio de contenido cancela esa cola. El contador consulta la diapositiva nativa aproximadamente cada 700 ms y reintenta cuando Office está ocupado, cubriendo avances externos o automáticos.

--powerpoint-panel pasó con PowerPoint nativo instalado: pestaña/posición/visibilidad, importación/preparación y migración; animaciones antes de diapositivas, imágenes del monitor y video incrustado; botones reales de la tarjeta, reinicio, avances rápidos, lectura del contador tras cambio nativo, mensajes WM_HOTKEY de PageDown y flechas, registro y liberación de teclas, conflicto parcial y bloqueo durante negro. Se preservan archivos fuente y presentaciones abiertas previamente. No se probó un dispositivo USB físico: se comprobó el mismo canal de mensajes usado por el servicio. La comprobación de foco espera la restauración diferida y solo se exige si no entra nueva interacción durante ese intervalo; cuando hay nueva entrada, se registra y se respeta el foco elegido por el usuario. El reinicio de video comprueba su estado nativo y que su posición no avance antes del clic de reproducción, en lugar de deducir reproducción de una posición distinta de cero. Diagnóstico final: diapositiva 2, clic 0, estado detenido y posición estable. Se conservan los intentos anteriores con fallos en .tools/powerpoint-panel-final.log; verificación final sin fallos en .tools/powerpoint-panel-verified.log y powerpoint-restart-diagnostic.log. Pruebas iniciales en powerpoint-panel-red.log, powerpoint-counter-red.log y powerpoint-panel-build.log; capturas powerpoint-card.png y powerpoint-card-live.png en .tools.

Publicación final 0.40.0 en .tools/powerpoint-final-publish.log. Compilación de la solución sin advertencias ni errores, 261 pruebas del núcleo y 66 del mando aprobadas en powerpoint-release-build.log; regresión de los controles de imagen/audio aprobada en powerpoint-split-regression.log.

### Icono de la aplicación - 0.39.1

Diseño vectorial original en Assets/CultoStudio.Drawing.xaml; scripts/new-app-icon.ps1 genera el ICO con imágenes de 16, 20, 24, 32, 40, 48, 64, 128 y 256 píxeles, además de un PNG de vista previa. ApplicationIcon lo incorpora al ejecutable y el estilo compartido de Window lo asigna a las ventanas WPF. Se comprobó la decodificación de los nueve tamaños, el icono de la consola en --native-startup y la extracción del icono de 32 píxeles desde el ejecutable publicado con la API de Windows. Compilación Release sin advertencias ni errores; 261 pruebas de núcleo y 66 del mando aprobadas. Registros .tools/app-icon-build.log, app-icon-startup.log y app-icon-release.log. El iniciador apunta a 0.39.1.

### Acciones de imagen y audio por separado - 0.39.0

Shift aplica una intención a una sola acción: mostrar Logo, negro, Biblia, texto o imagen conserva el archivo que está sonando; enviar un video/audio local con Shift cambia solo el audio sobre una imagen fija ya en salida. La imagen se conserva mientras carga el archivo y los cambios de audio usan fundido. F9 reutiliza el decodificador y la posición actuales. La casilla permanente de audio se retira de la interfaz y no se recupera del espacio de trabajo. Las acciones normales liberan el audio conservado. YouTube sigue con audio independiente en Chrome.

El mando añade preserveOther opcional únicamente en project/scene/cue/library, return-media y campos separados de estado. Los botones del teléfono describen la operación, sin modo permanente. Los controles de reproducción siguen disponibles sobre Logo/negro. Se rechaza solo audio sobre video, audio, captura, PowerPoint o navegador visibles: primero se debe elegir una imagen fija, Logo, texto o negro.

Pruebas con reproductor nativo: --split-media pasa 83 comprobaciones (incluye cambio de intención y pausa durante carga, fallos, EOF, fundido y retorno al mismo decodificador). --persistent-media pasa 50 y --ended-media pasa 13. --split-controls recorre la consola real, Logo repetido normal, audio bajo Logo, Biblia, negro desde teléfono, pausa, retorno y limpieza de la intención. --backdrops conserva sus comprobaciones. Protocolo móvil: 66 pruebas; página publicada comprobada con navegador headless en 320/390/540/1024 píxeles, acciones de escenas, preparado, orden y catálogo. Registros .tools/split-media-final.txt, shift-controls-green.log, shift-backdrops-regression.log y shift-release-build.log.

La regresión --remote-scenes pasó completa en Release, incluida captura de una ventana aislada de Chrome y protección visual al cambiar su título fuera de YouTube. El primer intento concurrente con la compilación no detectó esa ventana dentro del plazo; se conservan ambos registros, shift-remote-scenes-regression.log y shift-remote-scenes-final.log. No se presenta como una comprobación nueva del YouTube personal. --hymn-playlist también pasó y verifica que añadir a listas sigue funcionando con las nuevas acciones del menú.

### Fin de himno y audio independiente de Chrome - 0.38.0

Se reprodujo el fallo con VLC real: al terminar el himno, HasLoadedMedia seguía siendo true. KeepMediaAudio lo conservaba como fondo y SetPaused(false), enviado al confirmar la lectura bíblica, volvía a ejecutar Start desde el principio. ProjectionMixer ahora excluye HasEnded de la retención activa y pausada, oculta inmediatamente el fondo terminado de los controles y retira ese decodificador antes de reutilizarlo en otra petición. Enviar explícitamente el himno otra vez sí lo reproduce. La casilla pasa a llamarse Audio de fondo con explicación de que aplica a archivos todavía reproduciéndose.

--ended-media falla antes y pasa después: 13 comprobaciones nativas de fin natural → negro → logo → volumen 80 → Biblia → confirmar reproducción, reproducción explícita, archivo vivo bajo Biblia y fin de archivo en segundo plano. --persistent-media conserva sus 50 comprobaciones. Registros de desarrollo en TEMP/culto-ended-red.txt, culto-ended-green.txt y culto-persistent-after-ended.txt; verificación final .tools/ended-hymn-final.txt.

YouTubeDiscovery normaliza ControlAudio=false para nuevas ventanas y capturas antiguas de Chrome en las rutas de vista previa, salida y fondos. El editor desactiva el control de audio de aplicación para Chrome e indica que el audio se ajusta en Chrome/Windows. El programa no adquiere concesión de audio de Chrome y no lo silencia al preparar, cambiar de escena o bloquear visualmente otra pestaña. Otras aplicaciones conservan sus controles de captura. El botón Restaurar audio puede devolver niveles heredados cuando no hay otra aplicación bajo control; cerrar la versión anterior restaura sus sesiones. No se modifica la puerta visual YouTubeOnly.

--youtube-sources falla antes con la nueva expectativa de audio y pasa después, incluyendo entradas antiguas y otras pestañas de Chrome. --remote-scenes usa un Chrome propio y verifica que vista previa, salida y cambio de pestaña no adquieren _captureAudio, mientras los fotogramas de otra pestaña quedan negros. --youtube-controls comprueba la continuidad de archivos bajo texto y regreso al video. Pruebas del móvil en mobile-smoke.cjs; registros .tools/youtube-audio-*.log y audio-policy-*.log. Se verifica ausencia de control de sesiones; no se afirma una medición acústica del sonido personal de YouTube.

Se investigó el reproductor integrado con documentación primaria y un prototipo aislado: IFrame oficial, origen HTTP local real, Referer real y video de ejemplo M7lc1UVf-VE. En Chrome sin interfaz el estado llegó a reproducción y el tiempo avanzó de 1.22 a 15.23 s, sin error de API. No verifica CefSharp/WebView2 ni sonido físico. Los errores 101/150 indican restricción del propietario; 153 falta de identidad/Referer. No se integra aún en el producto, no se falsifica una identidad externa y no se promete reproducir cualquier canción. Evidencia .tools/youtube-embed-research. Fuentes: https://developers.google.com/youtube/iframe_api_reference y https://developers.google.com/youtube/terms/required-minimum-functionality .

### Himnario a listas de reproducción - 0.37.2

Himnario/LibraryList comparte el menú contextual de Medios. El objetivo se resuelve desde la fila pulsada, aunque otra esté seleccionada. Se reutilizan el filtrado por CueKind.Video, CheckMedia y AppendToVideoQueue, incluyendo creación automática, copia independiente y persistencia de la lista activa. Conserva HymnNumber y no inicia reproducción. La selección habitual puede preparar la fila pulsada; la acción de añadir no altera esa vista previa. No se trasladan ni duplican archivos del himnario.

--hymn-playlist simula el evento WPF de botón derecho sobre un himno diferente al seleccionado y pulsa el menú real: verifica número 37, identidad independiente, archivo, persistencia y reproducción/vista previa intactas. Falla con el binario 0.37.1 y pasa con el cambio. Registros .tools/hymn-playlist-red.log y hymn-playlist-green.log; regresión completa de listas en hymn-playlist-regression.log.

### Recuperación de YouTube mientras otra aplicación está delante

Deactivated ahora solicita la renovación WGC tras 250 ms, sin esperar a regresar a Culto Studio. El sondeo existente compara la identidad y los límites de la ventana en primer plano para detectar cambios posteriores de tamaño/pantalla completa. Una ventana que permanece igual no genera renovaciones continuas. Se conservan el cliente, el proceso de captura, la ventana seleccionada, el recorte y el audio; no se activa ni se mueve la aplicación que está delante. La renovación incluye las miniaturas visibles del panel YouTube.

El inicio de Chrome para proyección incorpora --disable-background-media-suspend, además de las opciones existentes de oclusión. Solo afecta al Chrome abierto desde ese botón; no cambia los argumentos ni la configuración del Chrome personal ya abierto. Referencia del argumento: https://chromium.googlesource.com/chromium/src/media/+/99ecf121cd7b96a264d0c40ea8511748f6b3f0b6/base/media_switches.cc

La prueba --chrome-occluded exige ahora una ventana opaca que Chromium no excluya por ser popup, herramienta, transparente o de región compleja. Verifica la confirmación de renovación mientras esa ventana sigue maximizada y conserva el foco, el mismo cliente de captura, video en movimiento durante diez segundos y ausencia de reinicios continuos. La comprobación de renovación falló antes del cambio (.tools/youtube-cover-refresh-red.log) y pasó con el cambio (.tools/youtube-cover-recovery.log, 21 cambios de color). La prueba usa video WebM local reproducido por Chrome. El intento con YouTube real no alcanzó reproducción comprobable antes de cubrirlo (.tools/youtube-live-cover-baseline.log); no se afirma haber verificado el caso particular del usuario.

### YouTube cubierto por otra aplicación - 0.37.1

Se añade Abrir YouTube para proyección al panel y al menú de la escena. Inicia Chrome con perfil propio persistente en YouTubeChrome, debajo del directorio de datos de Culto Studio. Aplica --disable-backgrounding-occluded-windows, --disable-features=CalculateNativeWinOcclusion, --disable-background-timer-throttling y --disable-renderer-backgrounding. Se conserva la seguridad web y el sandbox; no se modifica ni se reinicia el Chrome personal. La sesión propia permite que Chrome acepte los argumentos al arrancar. Referencia primaria: https://github.com/GoogleChrome/chrome-launcher/blob/main/docs/chrome-flags-for-tools.md

Al detectar una ventana nueva tras esa acción se selecciona y prepara una vez, sin proyectarla. Proyectar, F5 o el teléfono pueden enviarla después. El sondeo no cambia ventanas de una captura activa. El perfil separado puede pedir inicio de sesión; las extensiones/sesiones del Chrome personal no se copian. Cerrar o minimizar la ventana de origen, cambiar su pestaña fuera de YouTube, bloquear Windows, desconectar la sesión gráfica o contenido protegido siguen fuera de la garantía de continuidad.

--chrome-occluded usa un WebM VP8 generado por nosotros (sin MediaStream activo durante la reproducción). La captura recibe imagen antes y después de colocar una ventana opaca propia, maximizada y Topmost, sobre Chrome. Durante 10 segundos registra 23 cambios de color con la consola inactiva; verifica además que la nueva selección esté preparada para F5/teléfono. No captura ni modifica páginas personales. El mismo ensayo sin los argumentos adicionales también pasó con 20 cambios: no se logró reproducir consistentemente la pérdida del YouTube real del usuario. Los intentos iniciales tuvieron fallos de arranque/captura, por lo que no se presentan como evidencia de una corrección específica del síntoma. Se entrega una vía de inicio con la suspensión desactivada y una prueba de continuidad, sin afirmar haber verificado el YouTube personal.

Registros .tools/occluded-chrome-baseline.log, occluded-chrome-green.log y occluded-chrome-build.log; fixture tests/Culto.Renderer.Smoke/fixtures/chrome-occlusion.webm. Se mantiene la recuperación previa de captura al volver a Culto Studio.

### Escenas Deckboard y YouTube en el teléfono - 0.37.0

RemoteSnapshot publica escenas con identificadores opacos, tipo, disponibilidad y estado activo. Incluye YouTube aunque la ventana no esté en el orden. El sondeo remoto actualiza el descubrimiento aunque el panel Escenas esté oculto. El comando autenticado scene valida pertenencia/disponibilidad y conserva la deduplicación por RequestId; no recibe rutas ni URL del teléfono. La consola usa las acciones existentes y nunca abre un selector de archivos por petición remota. Logo, negro, imagen y video reflejan la configuración de la PC; el navegador HTML aparece si existen fuentes guardadas.

La consola muestra teclas de colores, icono de YouTube y borde activo/foco. El móvil usa una cuadrícula de tres columnas con teclas cuadradas, escenas no disponibles desactivadas e indicador confirmado después de recibir estado. Se mantiene el deck personalizado y la navegación del orden.

Prueba RemoteSceneTests falla antes con HTTP 400 para YouTube y pasa después; verifica rechazo de escenas desconocidas/no disponibles y una sola ejecución al repetir RequestId. Suite Remote: 65 pruebas aprobadas. mobile-smoke.cjs prueba el script entregado, escenas, comandos, disponibilidad, marcadores y conservación del foco; se actualizó el simulador DOM para las APIs SVG existentes. scenes-browser-smoke.cjs ejecuta Chrome real contra una fixture HTTP local y verifica selección YouTube, estado activo, teclas cuadradas y ausencia de desbordamiento a 320/390/540/1024 px. Capturas en .tools/deckboard.

--remote-scenes verifica escenas con salida cerrada, imagen guardada fuera del orden, negro/restauración, archivo eliminado y estilo de teclas. Abre un perfil de Chrome y una página de prueba propios, selecciona esa fuente y ejecuta scene/youtube: comprueba HWND elegido, llegada de imagen y ausencia de controles de pausa falsa. No manipula el YouTube personal del usuario. --remote-order y --youtube-controls pasan como regresiones. Registros .tools/deckboard-*.log. La conexión física desde el teléfono del usuario requiere volver a abrir el mando en la nueva entrega.

### Volver desde otra aplicación - 0.36.2

Activated solicita la misma recuperación nativa que los cambios de tamaño. Además, al volver a una consola normal (no Topmost), coloca las ventanas Chromium capturadas justo detrás de la consola, sin activarlas ni alterar su tamaño, posición o estado minimizado. No modifica aplicaciones intermedias ni convierte Chrome en Topmost. Valida HWND/PID/inicio antes de cambiar el orden de ventanas. La concesión de audio y el cliente de captura siguen siendo los existentes.

El ensayo --chrome-maximized usa ahora un video MediaStream generado desde canvas en un perfil aislado, independiente del decodificador H264. Incluye otra ventana opaca maximizada, pérdida y recuperación reales del foco, confirmación nativa de renovación y fotogramas cambiantes al regresar sin restaurar el tamaño de la consola. Antes faltaba la renovación; añadir solo Activated renovaba WGC pero el video H264 quedaba detenido detrás de la aplicación intermedia. Con la corrección completa pasa el ensayo con MediaStream. Registros .tools/capture-activation-red.log, capture-activation-green.log y capture-activation-compat.log. No se ha verificado el YouTube real del usuario ni que la captura siga avanzando mientras otra aplicación opaca está delante; se comprueba la recuperación al volver.

### Recuperar captura al maximizar y restaurar - 0.36.1

La consola agrupa los cambios de tamaño/estado durante 250 ms y solicita recrear la sesión WGC cuando hay compatibilidad de captura Chromium activa. La solicitud viaja por el canal privado del proceso existente: el motor libera y recrea la captura en el hilo gráfico de OBS, descarta fotogramas anteriores y confirma la recuperación tras recibir un fotograma de la nueva sesión. No se reemplazan el proceso, la identidad seleccionada, el recorte ni la concesión de audio. No se cambia la configuración de Chrome. La ventana principal conserva su opacidad y sus estilos existentes.

--chrome-maximized abre un perfil de Chrome aislado y una página local con el video alternante incluido como fixture. Comprueba fotogramas en movimiento, confirmación nativa de recreación al maximizar, identidad del mismo cliente, restauración y segunda maximización. La comprobación de recreación falla antes del cambio y pasa después. Registros .tools/chrome-refresh-red.log y chrome-refresh-final.log; captura .tools/chrome-maximized.png del worktree.

--youtube-gate añade una recreación explícita y comprueba el mismo proceso y concesión de audio, junto con silencio/negro fuera de YouTube y reanudación. No se ha confirmado la resolución del síntoma con el YouTube modificado del usuario: el acceso de control a Chrome fue bloqueado al no poder verificar la URL. La prueba con video H264 local ya avanzaba en algunos escenarios antes del cambio; esta entrega verifica el mecanismo de recuperación y no afirma haber aislado toda la causa del negro reportado. Se descartó el experimento de cambiar la opacidad nativa.

### YouTube en vivo y negro al terminar medios - 0.36.0

YouTube muestra solo ventanas actuales de Chrome cuyo título contiene YouTube. No muestra ni crea capturas guardadas por video; conserva el recorte compartido y las entradas existentes del orden. La primera ventana disponible queda seleccionada automáticamente y el descubrimiento se actualiza cada segundo con el panel visible. Detectar YouTube sustituye al selector manual.

YouTubeOnly viaja con la identidad de la captura hasta el motor nativo. Si el título deja de indicar YouTube, el motor libera la captura WGC y entrega negro; el receptor comprueba también el título antes de mostrar cada imagen y silencia su audio. Volver a YouTube reabre WGC en la misma ventana y conserva el proceso de captura. No depende de que Culto Studio pierda el foco. La detección usa el título de Chrome, no inspecciona la URL ni el contenido interno de la página.

La cola de captura conserva un solo fotograma pendiente y su entrega a WPF usa prioridad de renderizado. Esto reduce acumulación; no hay medición del retraso real de YouTube modificado en esta entrega.

Al terminar cualquier video local en pantalla se aplica negro con la transición configurada. Si hay un siguiente video de la lista activa o una continuación explícita, se reproduce primero. La repetición sigue evitando un fin natural.

Pruebas --youtube-sources y --video-lists fallan antes y pasan después. --youtube-gate usa una ventana animada propia en otro proceso y el motor OBS/WGC real: imagen inicial, negro y audio silenciado durante 16 segundos fuera de YouTube, reanudación con la misma captura. No controla ventanas del usuario. Registros .tools/live-youtube-final.log, media-end-final.log y youtube-gate-final.log del worktree. Los ensayos anteriores de fuentes guardadas se sustituyen por las nuevas reglas; se conservan las pruebas de migración y recortes.

### Controles de video fuera del logo - 0.35.6

La referencia al video retenido no debe mantener visible el reproductor sobre Logo o Fondo negro. Los dos caminos de refresco usan ahora la misma disponibilidad de contenido visible, y la barra tampoco acepta entrada de ratón cuando el video está oculto. Se conserva la opción Mantener audio.

El ensayo --fixed-monitors reproduce un video real, muestra Logo y Negro con Mantener audio activado y desactivado, comprueba que la barra desaparece y no acepta entrada, y restaura el video con sus controles. Sin Mantener audio, verifica también que el video oculto queda pausado. Falla antes del cambio y pasa después junto con las pruebas existentes de pausa, volumen, avance y posición. Registros .tools/logo-player-red.log y logo-player-final.log del worktree.

### Negro al terminar la lista - 0.35.5

Al terminar el último video de la lista activa, la salida pasa a negro usando la transición global. Se comprueba que el video terminado pertenece a la reproducción activa de esa lista; terminar un video externo no activa negro. La cola queda detenida y las comprobaciones posteriores no restauran la imagen.

El ensayo --video-lists falla antes del cambio y pasa después: avance automático, negro final con la transición configurada, estabilidad ante comprobaciones repetidas y video ajeno sin negro. Registros .tools/playlist-end-black-red.log y playlist-end-black-final.log del worktree.

### Reproductor mínimo y sin borde verde ? 0.35.4

OutputViewport pasa a BorderThickness 0. La barra superpuesta ocupa una fila de 32 DIP con pausa/reproducción de 28 DIP, tiempos, progreso y volumen. Fondo semitransparente y controles neutros; desaparecen el botón verde grande, la segunda fila y los iconos secundarios de la barra. Se conservan las instancias de reinicio/avance/repetición para las acciones existentes y el reproductor ampliado. La barra mantiene su comportamiento de entrada/salida con el ratón y queda fuera del contenido HDMI.

El ensayo --fixed-monitors pasa con borde cero, altura máxima 36 DIP, controles dentro de la imagen y pruebas reales de pausa, posición, avance y volumen. Captura revisada .tools/minimal-player.png y registro .tools/minimal-monitor.log del worktree. Dos intentos aislados de --player no alcanzaron la reproducción inicial dentro del tiempo de espera; el mismo grupo de pruebas completo en --fixed-monitors sí pasó. No se afirma resuelta esa intermitencia de arranque por este cambio visual.

### Cola directa de reproducción ? 0.35.3

Añadir a lista de reproducción pasa a ser una acción directa sin submenú: agrega al final de la cola actual sin preguntar nombres ni crear una lista cada vez. Si no existe una cola, la crea automáticamente y la reutiliza. + Videos y la acción desde Himnario comparten este flujo. El selector y Nueva lista desaparecen del panel; las colecciones anteriores se conservan y pueden recuperarse opcionalmente en Listas guardadas. ActiveVideoListId persiste la cola elegida.

Actualizar los elementos tras agregar no cancela la continuación armada después de un video externo. Se mantienen la validación de archivos, copias independientes, rollback al fallar guardado, eliminación, orden y reglas de avance. La prueba --video-lists exige acción directa sin hijos y verifica que dos adiciones sin listas previas crean una sola cola guardada; también conserva los escenarios de reproducción real y cancelación. Evidencias .tools/direct-queue-red.log y direct-queue-final.log del worktree. Captura .tools/video-list.png.

### Submenús visibles ? 0.35.2

La plantilla global de MenuItem carecía de PART_Popup y ItemsPresenter para sus hijos. Los elementos internos existían y sus acciones funcionaban, pero no se mostraban al abrir Añadir a lista de reproducción. Se incorpora el popup enlazado a IsSubmenuOpen y una flecha para HasItems, manteniendo el tema. La prueba ampliada abre el menú real, exige popup abierto y elección visible con ancho positivo y verifica la persistencia al pulsarla. Falló antes del cambio y pasa después, junto con avance/cancelación de listas. Evidencias .tools/playlist-submenu-red.log y playlist-submenu-final.log del worktree.

### Medios a lista de reproducción ? 0.35.1

El clic derecho sobre una fila o miniatura de Medios ofrece Añadir a lista de reproducción, con las listas guardadas y Nueva lista. Usa la fila pulsada, valida que sea video y guarda una copia independiente sin proyectarla. El fallo de guardado revierte la adición. La prueba --video-lists comprueba el menú, la copia, persistencia, exclusión de imágenes y conservación del contenido preparado/en pantalla. Evidencias: .tools/media-playlist-final.log y media-playlist-publish.log del worktree.

### Lista de videos ? 0.35.0

Las colecciones existentes se muestran en una pestaña adicional de las fuentes, denominada Lista de videos. Conservan sus elementos; se pueden crear listas, agregar archivos de video, eliminar con el botón o Delete y reordenar con las flechas. Las modificaciones se guardan con rollback ante error. La reproducción por doble clic, Enter o botón activa una continuación ligada a la identidad de la lista y del video.

El avance usa el final natural del reproductor real, sin comparar posiciones aproximadas. Al proyectar otro contenido se cancela la continuación. La opción explícita para continuar tras un video externo toma el elemento seleccionado de la lista como punto de entrada y se consume una vez. Otro cambio de proyección la cancela. Iniciar la lista desactiva la repetición individual para permitir el avance. El último elemento deja de avanzar; archivos no disponibles detienen la lista con el error habitual.

Pruebas: 234 Core correctas y ensayo nativo --video-lists con guardado, orden, eliminación, reproducción real A a B, fin de lista, cancelación por video externo y continuación explícita. Se mantiene --fixed-monitors para el reproductor compartido. Evidencias en .tools/video-lists-*.log del worktree; captura .tools/video-list.png. Los ensayos usan datos temporales. No se declara validada la antigua suite que enumera los paneles anteriores sin la pestaña nueva.

### Altura natural de los monitores ? 0.34.2

La tarjeta y sus dos monitores se alinean arriba; las filas de imagen usan altura automática en lugar de llenar el espacio vertical disponible. El contenedor nativo deja de pintar un fondo largo detrás de la tarjeta. Se conserva libre el espacio inferior. Se revisó `.tools/compact-monitors.png` y pasaron las comprobaciones `--fixed-monitors`, incluyendo altura acotada, pie junto a la imagen y controles de reproducción. Evidencias en `.tools/compact-card-final.log` y `.tools/compact-card-publish.log` del worktree.

### Monitores unidos de verdad ? 0.34.1

Vista previa y En pantalla son hijos del mismo ProductionPanel y un solo contenido acoplado, identificado como preview. Se elimina el contenido acoplable output, se oculta la cabecera nativa de Monitores y se deshabilitan flotado, ocultado y colocaci?n del conjunto. Los r?tulos internos no tienen botones de cierre ni asas de arrastre. Proyectar, selector de transici?n y ajustes est?n entre ambos monitores. Las escenas mantienen su panel lateral.

Los dise?os antiguos se convierten retirando output sin recrear los controles del reproductor. La prueba --fixed-monitors fall? antes del cambio y pasa despu?s: contenedor ?nico, orden izquierda-centro-derecha, bloqueo de colocaci?n, migraci?n de salida antigua y controles reales de pausa, avance, posici?n y volumen. Se revis? .tools/fixed-monitors.png. Compilaci?n/publicaci?n correctas, 232 Core y 64 Remote. No se declara la antigua suite general de acoplamiento como validada: sus expectativas de dos monitores separables corresponden al dise?o retirado. Evidencias: .tools/fixed-monitor-red.log, fixed-monitor-final.log y fixed-monitor-publish.log en el worktree.


### Tarjeta de producción, escenas y transporte local — versión 0.34.0

Escenas queda a la izquierda de Vista previa y En pantalla, dentro del mismo contorno y sombra. Los tres paneles conservan su acoplamiento, tamaño y visibilidad independientes. Principal, Compacta y Proyección incluyen el nuevo panel; los diseños anteriores completos de ocho paneles añaden Escenas sin reemplazar sus controles. La migración mantiene el marcador adaptativo de Principal y continúa retirando Secuencia. Los controles de transición permanecen debajo del área desplazable de escenas.

Logo y Fondo negro reutilizan sus acciones anteriores. Imagen y Video pueden proyectar el medio preparado o recuperar su elección guardada; elegir un archivo desde el menú derecho lo valida, guarda y prepara sin proyectarlo todavía. Los errores de apertura o guardado conservan la elección anterior. YouTube comparte las fuentes y el selector de captura existentes, se actualiza mientras Escenas o su pestaña estén visibles y permite elegir otra ventana desde el menú. El selector de transición modifica la misma configuración global y conserva duración y fundidos de audio.

El transporte existente se mueve entre los dos anfitriones locales, dentro de sus recuadros. Vista previa lo recibe solamente cuando está siguiendo la salida. Se mantiene un solo reproductor. `ProjectionSurface`, el contenido entregado a HDMI, no contiene los botones ni la barra. La barra se desvanece al salir con el ratón, se mantiene al arrastrar la posición y reaparece al usar el teclado. Se corrigió que el foco de un clic en Pausa la dejara fija. La captura de YouTube sigue sin pausa o avance locales que congelen solamente su imagen.

Se confirmó mediante inventario nativo que el anfitrión de pruebas abría una segunda consola por `StartupUri`, interfiriendo con el foco y el cierre. El arranque ahora crea una consola únicamente si el anfitrión no ha proporcionado una. Una prueba global verificó el fallo antes del cambio y pasa con una sola ventana. La revisión general final completa 136 comprobaciones sin fallos, incluidas las búsquedas, atajos y protección de cambios al cerrar que habían fallado en ensayos anteriores.

Pasaron nueve comprobaciones de producción, cuatro de tamaño compacto —incluido transporte dentro de un monitor de 220 DIP—, diez de distribuciones, once de colocación y tamaños, siete de visibilidad, seis de YouTube, 16 visuales y nueve de arranque. Se verificaron capturas amplias y compactas. En una consola aislada, con un himno real y volumen cero, se comprobó el gesto de entrada/salida con el ratón, Pausa y el traslado de la barra entre ambos monitores. La revisión de código final no dejó hallazgos pendientes en estos cambios. Las pruebas emplean datos temporales y no cambian el culto del usuario.

Compilación y publicación sin errores ni advertencias; 232 Core y 64 Remote correctas. El ensayo `--native-startup`, que deja crear la ventana al arranque normal de App en vez de proporcionarla, también pasa con una sola consola visible y cierre correcto.

Evidencias en `.tools/worktrees/culto-polymet/.tools/production-desktop-final.log`, `production-final-*.log`, `production-host-red.log`, `production-keyboard-red.log`, `production-demo-final.log`, `production-native-startup.log`, `production-publish.log` y `.tools/visual-theme/production-controls.png` / `production-preview-controls.png`.

### Preparación de la primera reproducción — versión 0.33.3

El usuario precisa que el problema aparece solamente la primera vez. Una ejecución inicial de `--cold-play` no llegó a la reproducción dentro de los ocho segundos; tras añadir diagnóstico y repetir, quince arranques independientes con un himno real y una copia temporal de la configuración sí reprodujeron con una única orden. Eso confirma la intermitencia, pero no identifica por sí solo la causa exacta del fallo observado en la interfaz del usuario.

Antes el motor nativo se inicializaba al solicitar el primer archivo o una captura. Ahora un compositor de reserva prepara el motor al terminar de abrir la app; permanece sin contenido, reproductores de archivo ni ventana de salida. La primera proyección adopta esa misma instancia. Se conserva la petición mientras se espera al motor y se libera la reserva al cerrar. Además, una inicialización anticipada fallida se descarta al recibir la primera orden real. Si falla mientras la orden ya está pendiente, se vuelve a inicializar una sola vez conservando esa orden y su estado de pausa; no se reintentan archivos incompatibles ni se sobreescribe una petición posterior.

La prueba de preparación falló antes del cambio. La recuperación de una preparación fallida también se verificó en rojo retirando temporalmente su protección: la primera orden se perdía. Una prueba adicional reprodujo la pérdida cuando la inicialización fallaba después de pedir el video. Evidencias iniciales en `.tools/worktrees/culto-polymet/.tools/reliable-projection-cold.log`, `reliable-projection-red.log`, `reliable-warmup-failure-red.log`, `reliable-pending-failure-red.log` y `reliable-first-*.log`. Los ensayos usan un directorio temporal y no guardan cambios sobre el culto del usuario.

La versión final pasa ocho comprobaciones de arranque y 41 del compositor/transiciones. El primer himno real alcanzó reproducción en movimiento con una sola orden y sin bloquear la interfaz; la prueba conserva la instancia preparada al abrir la app. Compilación sin errores ni advertencias, 232 Core y 64 Remote correctas. Evidencias finales en `reliable-projection-final-cold.log`, `reliable-projection-smooth.log` y `reliable-projection-publish.log`.

Límite de la revisión general: una ejecución previa al último ajuste del reintento pasó sus 135 comprobaciones. En la versión final, una ejecución se detuvo después de 134 comprobaciones al cerrar por `ResourceReferenceKeyNotFoundException: PanelBorderBrush` y se terminó solamente el proceso de ensayo aislado. La repetición completó el cierre, con 127 comprobaciones correctas y ocho fallos ligados al foco de teclado (búsquedas, atajos y Delete); no es una validación general limpia. No se cambiaron los recursos del tema ni el foco en esta corrección. Evidencias en `reliable-projection-desktop.log`, `reliable-projection-desktop-retry.log` y el registro existente `errors.log`. Estas incidencias quedan pendientes de diagnóstico independiente.

### Botones compactos de la Biblia — versión 0.33.2

Los botones de estilo, limpiar búsqueda y capítulo anterior/siguiente dejan de heredar la altura de 38 DIP con anchuras automáticas estrechas. Usan 32 × 32 DIP, sin relleno interior, y conservan la plantilla circular, foco, accesibilidad y eventos existentes. El selector de capítulo comparte el borde derecho con las flechas; el espacio entre ambas sigue siendo de 4 DIP.

Pasaron 15 comprobaciones visuales y 17 de herramientas bíblicas, sin fallos. Se comprobaron dimensiones, contención y alineación de los cuatro botones y se revisó la captura `bible-card.png`. Compilación sin errores ni advertencias, 232 pruebas Core y 64 Remote correctas y publicación local completada. Evidencias en `.tools/worktrees/culto-polymet/.tools/bible-buttons-visual.log`, `bible-buttons-bible.log` y `bible-buttons-publish.log`. Las pruebas usan datos sintéticos y no modifican la Biblia ni el culto del usuario.

### Retirada de Secuencia — versión 0.33.1

Se eliminan el panel Secuencia, su menú, controles, plantilla y eventos exclusivos. Se conserva el estilo compartido por las tarjetas de Medios con un nombre propio. El orden del culto mantiene el arrastre vertical, la selección, los clics y su contenido; ocupa el espacio liberado en Principal y Compacta. Los ocho paneles restantes siguen disponibles para mostrar, ocultar, agrupar y mover.

Antes de validar una distribución antigua completa, se retira el identificador `sequence`, esté acoplado, oculto o flotante. Se eliminan sus contenedores vacíos salvo los referenciados por otros paneles ocultos. La conversión ocurre después de las migraciones de cinco/seis paneles; los IDs desconocidos o duplicados siguen rechazándose. Las pruebas verifican que los controles conservados mantienen su identidad y que un guardado posterior no vuelve a introducir Secuencia.

Pasaron tres comprobaciones de retirada, 135 generales, nueve de distribuciones, 14 visuales y seis de visibilidad. Se retiraron tres escenarios exclusivos de Secuencia y se mantienen las pruebas de arrastre/reordenación del orden. Compilación sin errores ni advertencias, 232 Core y 64 Remote correctas. Evidencias en `.tools/worktrees/culto-polymet/.tools/remove-sequence-*.log`. Los datos reales del usuario permanecen sin modificaciones durante las pruebas.

### Ocultar y mostrar paneles — versión 0.33.0

Espacio de trabajo permite marcar o desmarcar los nueve paneles. La marca indica que el panel pertenece al espacio mostrado, aunque su pestaña esté inactiva. El menú contextual de la cabecera añade Ocultar panel y el menú principal ofrece Mostrar todos los paneles. Se usa Hide/Show de AvalonDock y se mantienen las mismas instancias de contenido; CanClose y el autoocultado siguen deshabilitados. Se excluyen los paneles ocultos de los destinos de colocación.

La visibilidad se guarda en `paneles-v3.xml`. La restauración deja de forzar Show sobre los paneles ocultos, y cambiar visibilidad convierte la distribución en personalizada para que el ajuste por anchura no los vuelva a abrir. La activación explícita de una fuente oculta desde un atajo la recupera y guarda. Ocultar la tarjeta En pantalla no elimina el reproductor ni cambia el contenido de la sesión.

Las cinco pruebas específicas y la comprobación inicial pasan: ocultar/mostrar todos los identificadores conservando los controles, restaurar XML con paneles ocultos, redimensionar sin restablecerlos, marcas correctas para pestañas inactivas, recuperación tras ocultar todo y conservación de video en marcha al ocultar/mostrar la salida. Pasaron también las 138 comprobaciones generales y los nueve escenarios de distribuciones. Evidencias: `.tools/worktrees/culto-polymet/.tools/panel-visibility-red.log`, `panel-visibility-final.log`, `panel-visibility-desktop.log`, `panel-visibility-presets.log` y `panel-visibility-publish.log`.

### Legibilidad del texto — versión 0.32.4

Se encontraron rótulos de 9–11 DIP en la consola y letras de miniatura dibujadas a 8/9 DIP antes de ampliarlas. Los rótulos pequeños de MainWindow pasan a 12 DIP. Las miniaturas dibujan los glifos a su tamaño final con formato Display, conservando el escalado uniforme de imágenes e iconos. Los monitores usan filtrado de alta calidad al reducir el contenido local. No cambia la tipografía elegida para la proyección.

Se habilita la indicación ClearType en los cuerpos opacos de las tarjetas y sus cabeceras, después de los efectos y recortes exteriores. La fuente Lexend sigue incluida y comprobada. La referencia de Microsoft advierte que los efectos, recortes y VisualBrush pueden deshabilitar ClearType si el destino intermedio admite transparencia: https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.renderoptions.cleartypehint .

El usuario confirmó que el problema se notaba en menús/listas y monitores. Se revisaron capturas a 1900×1000, 1480×900, 1280×680 y 1200×680; pasaron las 14 comprobaciones visuales y 138 generales. Evidencias en `.tools/worktrees/culto-polymet/.tools/text-clarity-visual.log`, `text-clarity-desktop.log` y `text-clarity-publish.log`. La mejora percibida en el monitor físico y en otras escalas DPI queda para comprobación del usuario.

### Salida sin fila Anterior/Siguiente — versión 0.32.3

Se retiró la fila de botones Anterior y Siguiente de la tarjeta de salida y el código que ajustaba su disposición. La comprobación visual exige que el control ya no exista. Se conserva la navegación del resto del sistema. Evidencias en `.tools/worktrees/culto-polymet/.tools/remove-navigation-visual.log` y `remove-navigation-publish.log`.

### Paneles neutros — versión 0.32.2

Por petición del usuario se retiran los tonos rojo y amarillo de YouTube y del Himnario. Sus superficies, cabeceras y contenedores usan el mismo gris `#2A2B2F` que los demás paneles. Se conservan las pestañas superiores y la tarjeta compartida de los monitores. Evidencias en `.tools/worktrees/culto-polymet/.tools/neutral-panels-visual.log` y `neutral-panels-publish.log`.

### Pestañas superiores y tarjeta de monitores — versión 0.32.1

La franja nativa de pestañas pasa a la fila superior y se elimina la curva del borde superior de las fuentes. Se conserva la plantilla de AvalonDock, incluidos los presentadores de contenido, la selección y el arrastre. La tarjeta compartida de Vista previa y En pantalla se dibuja en su grupo contenedor, con un solo contorno y sombra; los paneles internos conservan sus controles y separador, sin márgenes ni contornos individuales. Si se separan, recuperan sus tarjetas individuales.

`CueThumbnail` escala uniformemente en ambos ejes y centra el contenido. YouTube usa una caja 16:9 de hasta 260 DIP de ancho en vez de ocupar todo el ancho con una altura fija. Se revisó `youtube-card.png` con un título largo de prueba y las capturas de consola. Pasaron las 14 comprobaciones visuales, incluidas dos nuevas sobre pestañas superiores/tarjeta compartida y miniatura proporcional; también pasaron las 138 comprobaciones generales. Evidencias en `.tools/worktrees/culto-polymet/.tools/card-refinement-final.log`, `card-refinement-desktop.log`, `card-refinement-presets.log`, `card-refinement-panels.log` y `card-refinement-publish.log`.

### Fuentes en pestañas — versión 0.32.0

Principal agrupa Himnario, Biblia, YouTube, Medios y Texto en un mismo panel. El orden del culto, la vista previa, la salida y Secuencia permanecen separados y visibles. Compacta conserva las cinco fuentes a la izquierda, ajustando sus proporciones para ventanas pequeñas. La adaptación por tamaño conserva la pestaña activa. Proyección continúa como alternativa con más espacio para los monitores. Las pestañas conservan los controles existentes, el arrastre de cabeceras, los colores del Himnario y YouTube y las búsquedas.

El nuevo diseño se guarda en `paneles-v3.xml`, por lo que la primera apertura adopta la distribución aprobada. `paneles-v2.xml` permanece intacto para volver al diseño anterior con Recuperar distribución anterior; si no existe se ofrece `paneles.xml`. No se modifica biblioteca, Biblia ni orden. Las pruebas de restauración y guardado usan el nuevo archivo.

Se verificaron los nueve paneles y sus instancias a través de presets, las cinco pestañas y la visibilidad de orden/monitores al cambiar entre ellas. Las diez pruebas de paneles comprueban también que recorrer las fuentes conserva la búsqueda y el reproductor en marcha. Pasaron las 138 comprobaciones generales y las 12 de tema visual; después del último ajuste de Compacta se repitieron los nueve escenarios de distribuciones y las 12 comprobaciones visuales. Se revisaron las capturas a 1900×1000 y 1200×680. Evidencias en `.tools/worktrees/culto-polymet/.tools/tabbed-*.log` y `.tools/visual-theme/`. La publicación incluye 232 Core y 64 Remote correctas, sin errores ni advertencias.

### Destino inferior y grupos redundantes — versión 0.31.3

El destino del arrastre usa la tarjeta completa, con cabecera, pestañas y margen inferior. Antes se medía solo el cuerpo y las esquinas podían seleccionar el lateral por sus distancias proporcionales. Ahora las bandas superior e inferior tienen prioridad en las esquinas y una altura máxima de 64 DIP; los laterales usan hasta 48 DIP. Soltar recalcula el destino con la posición final del ratón.

Después de colocar un panel se eliminan los grupos de un solo hijo conservando sus proporciones exteriores. Esto evita acumular divisiones dentro de divisiones al mover repetidamente los mismos paneles. Se conserva la distribución personalizada, sin aplicar un preset nuevo. Dos regresiones fallaron antes y pasaron después: detección inferior en esquinas/pestañas y seis reorganizaciones verticales sin grupos redundantes ni desbordamiento. Las diez comprobaciones de paneles pasan. Evidencias: `.tools/worktrees/culto-polymet/.tools/drop-fit-red.log`, `drop-fit-final.log`, `drop-fit-presets.log`, `drop-fit-desktop.log` y `drop-fit-publish.log`.

### Color de fuentes — versión 0.31.2

YouTube usa un fondo rojo tenue `#3B2B30` y el Himnario un amarillo tenue `#393529`, tanto en el cuerpo como en el título y contenedor. El contenedor toma el color del panel seleccionado al agrupar pestañas. Se revisó la captura 1900×1000 y pasaron las 12 comprobaciones de `--visual-theme`, incluidas ventanas compactas y contraste de controles existentes. Evidencias: `.tools/worktrees/culto-polymet/.tools/card-tints-visual.log` y `card-tints-publish.log`. No cambia el contenido proyectado.

### Arrastre directo de cabeceras — versión 0.31.1

La corrección anterior verificaba colocación mediante menú, pero no solucionaba el gesto que pidió el usuario. Las cabeceras ahora capturan el arrastre y muestran una zona verde sobre el panel de destino. Los bordes dividen arriba, abajo o a los lados; el centro agrupa en pestañas. La ventana flotante no se crea durante este gesto. Soltar aplica la colocación existente y guarda la distribución; Esc o perder la captura cancela sin cambios. Los botones de la cabecera conservan su menú.

Prueba con ratón mediante CUA sobre una consola de ensayo y datos temporales: se arrastró Himnario desde su título hasta la parte inferior de Biblia; la captura confirmó Biblia arriba e Himnario debajo. Después se arrastró el separador horizontal hacia arriba y se observó el cambio de altura de ambos paneles. No se modificó la consola real abierta del usuario. El modo `--panel-drag-demo` permite repetir este ensayo durante 55 segundos.

La regresión automatizada falló antes del cambio y pasó después: verifica destino resaltado, colocación superior/inferior sin flotación y cancelación. Pasaron las ocho comprobaciones de `--panel-sizing`, nueve de `--workspace-layouts` y tres de `--compact-output`. Publicación Release sin errores ni advertencias, 232 Core y 64 Remote correctas. Evidencias en `.tools/worktrees/culto-polymet/.tools/panel-drag-*.log`. Se conserva 0.31.0; entrega en `artifacts/CultoStudio-0.31.1`.

### Paneles unidos y contenido remoto — versión 0.31.0

Los separadores convierten los pesos proporcionales a los tamaños reales de todas las celdas antes de intercambiar espacio entre dos vecinos. La regresión inicial reprodujo un grupo inmóvil (626 DIP) y el desplazamiento de un tercer panel; despu?s el grupo recibe los 20 DIP solicitados sin mover al tercero. Cancelar restaura todos los pesos. Las alturas mínimas permiten apilar las fuentes; su contenido conserva un tama?o finito y desplazamiento cuando hace falta. Los monitores mantienen sus ?reas de imagen y controles existentes. El men? contextual de los títulos coloca un panel encima, debajo, a los lados o como pesta?a de otro. Se conservan los controles y la sesión. El guardado personalizado elimina la adaptaci?n automática del preset. Antes de restaurar se separa la ventana nativa incrustada para conservarla al cerrar contenedores flotantes.

Logo y Fondo negro remotos usan las mismas acciones de salida que la PC y pueden iniciarla cerrada. La prueba de Logo falló antes del arreglo. El mando incorpora Contenido de la PC con Biblia, Himnario y Videos. El endpoint autenticado `/api/catalog` limita consulta a 200 caracteres y resultados a 100; no publica rutas ni notas privadas. Los resultados bíblicos incluyen el texto y los dem?s solo res?menes. Los comandos usan identificadores previamente resueltos en la PC, nunca rutas recibidas del teléfono. Se conservan autenticación, origen e idempotencia. Las carpetas de video se enumeran fuera del hilo de interfaz.

Comprobaciones específicas: `--panel-sizing` cubre arrastre restringido, cancelación, apilado, accesibilidad de controles, cinco posiciones, persistencia, pestañas, flotación y conservación del reproductor durante un video. `--remote-order` cubre búsqueda de himnos y Biblia, proyección por ID, rechazo de ID desconocido, Logo con salida cerrada y comandos HTTP. Las pruebas del servidor cubren autenticación del cat?logo, validación, l?mite de consulta y comando de biblioteca idempotente. Se comprobó la sintaxis JavaScript con Node. Evidencias: `.tools/worktrees/culto-polymet/.tools/panels-final.log`, `remote-deck-final.log`, `presets-final.log`, `deck-visual-final.log`, `deck-desktop-full.log` y `deck-publish.log`.

Release sin errores ni advertencias: 232 Core, 64 Remote y 138 comprobaciones de escritorio general correctas; paneles 7, presets 9, mando 12 y tema visual 12 correctas.

Las pruebas usan datos temporales. No se sustituyen los datos del usuario ni se cierra su programa en ejecución. No se ha probado este cambio desde un teléfono físico; el render del navegador móvil, HDMI y PowerPoint físico siguen pendientes. La versión 0.30.0 se conserva en su carpeta e iniciador expl?cito.

### Tarjetas, distribuciones y mando — versión 0.30.0

El usuario amplió el alcance con dos capturas: pidió reproducir formas, tarjetas, sombras, bordes, cabecera y mando remoto, además de fuentes visibles a la vez, paneles movibles, tres distribuciones y reset. La implementación parte de `eb9d6a6`, conserva 0.29.0 y se preparó en `codex/polymet-cards-and-remote`. El plan está en `docs/superpowers/plans/2026-11-12-culto-studio-tarjetas-y-mando.md`.

Hay nueve paneles AvalonDock reutilizando los controles existentes. Principal separa Medios, Himnario, Biblia y YouTube; Texto queda inicialmente junto a Himnario. Compacta agrupa las fuentes a la derecha. Proyección las agrupa a la izquierda y aumenta el área de los monitores. Se verificaron identidad de controles/sesión, agrupación y flotación, guardado/restauración, rechazo de XML corrupto y reset. Principal se adapta a ventanas pequeñas únicamente mientras no esté personalizada. Las posiciones nuevas usan `paneles-v2.xml`; `paneles.xml` queda intacto y se puede recuperar desde el menú. Una distribución completa antigua de seis paneles incorpora las tres fuentes nuevas conservando sus grupos y geometría.

Cada panel tiene un contorno continuo, título con separación, esquinas y sombra discreta; los monitores y portadas se recortan visualmente con su radio, sin alterar el contenido enviado. La cabecera muestra nombre y guardado reales, posición actual en el orden y Control remoto. El área de imagen aumenta al ampliar el panel; el desplazamiento secundario conserva al menos 44 DIP para mostrar los controles completos. La búsqueda bíblica conserva la cita completa en las consultas por texto; las tarjetas estrechas ajustan sus acciones sin recortar las etiquetas.

El diálogo de mando usa QR/enlace reales, lista de navegadores autenticados y preview de teléfono. La página local tiene el mismo lenguaje visual en móvil y PC: tarjetas, navegación y accesos con iconos SVG y color de superficie. Conserva los comandos, orden, autenticación Bearer, comprobación de origen e idempotencia. Los dos pesos web de Lexend se sirven desde el propio ejecutable. El texto bíblico/anuncio proyectado se publica en la preview autenticada; los videos y capturas muestran su título/estado, sin añadir streaming de video al teléfono. No se inventan PIN, batería ni nombres personales.

La conexión distingue sesiones autenticadas mediante `X-Culto-Client`, conserva nombres generales del navegador/dispositivo y considera activo un cliente con solicitud en los últimos 15 segundos. Se verificó que solicitudes anónimas y de otro origen no registran clientes. El estado de salida cerrada tiene prioridad sobre un negro anterior, tanto en el snapshot como en la página. El editor nativo conserva la creación y guardado de accesos.

Resultados finales:

| Verificación | Resultado |
|---|---|
| Release | 0 errores/advertencias; 232 Core y 63 Remote correctas |
| Escritorio general completo | 137 comprobaciones, 0 fallos; proceso terminado normalmente |
| `--workspace-layouts` | 9 correctas, incluyendo fixture inicial y ocho pruebas de distribuciones |
| `--visual-theme` | 12 correctas; capturas 1900×1000, 1480×900, 1280×680 y 1200×680 DIP, diálogo y editor |
| `--compact-output`, `--order`, `--content-drag` | 3, 11 y 12 correctas |
| `--bible-tools`, `--youtube-controls`, `--remote-order` | 17, 5 y 11 correctas |
| `--player`, `--output-player`, `--saved-sets`, `--backdrops` | 4, 6, 3 y 8 correctas |
| Layouts sin ventanas de Medios y captura | 6 y 2 correctas |
| Renderer `--capture-to-file` | 19 comprobaciones nativas correctas |
| `--cold-play` | 4 correctas; imagen en 785 ms y mayor intervalo de UI de 36 ms en esa ejecución |
| Script de la web | Sintaxis JavaScript válida; API y fuentes locales verificadas por HTTP |

Se corrigieron tres problemas de los ensayos anteriores: Imágenes seguía comprobándose en el filtro oculto del Himnario en vez de Medios; el escenario remoto de Logo no cargaba ninguna imagen; y el fixture de fondos reutilizaba un `BitmapEncoder` en dos guardados, lo cual lanzaba una excepción fuera de las comprobaciones. Ahora usa un encoder por archivo, el callback registra excepciones como fallo y el ensayo general ejecuta también los bloques posteriores de fondos y medios. No se presentan estos cambios de pruebas como arreglos del motor de reproducción. La excepción reveló además una búsqueda tardía de recursos al desmontar los títulos de panel: los recursos se conservan y las actualizaciones se detienen al cerrar.

Evidencias en `.tools/worktrees/culto-polymet/.tools/`: `reference-desktop-complete.log`, `reference-release-build.log`, `reference-workspace-layouts.log`, `reference-visual-theme.log`, `reference-*.log` de cada selector y `reference-capture-to-file.txt`. Las capturas están en `reference-final`. Se conservan los resultados iniciales y los stacks `reference-desktop-hang-stack.txt` y `reference-desktop-teardown-stack.txt`. Las pruebas usan datos temporales y fuentes propias; no reemplazan biblioteca, Biblia ni orden reales.

Límites: **la revisión automática bloqueó la inspección de Chrome porque no pudo verificar la URL de su ventana**. No se eludió el bloqueo; el render visual real de la web y el teléfono físico siguen pendientes. Las capturas del teléfono son del componente WPF del diálogo, no de un navegador móvil. No se ensayaron HDMI físico, PowerPoint real, presentador USB ni DPI 125 %/150 %. Los motores de audio, video, captura y Move se conservaron.

### Adaptación visual carbón y verde — versión 0.29.0

Se ejecutó el plan aprobado de adaptación a la referencia de Polymet. La recuperación anterior es `c13da65`; el plan se guardó en `c337534` antes de cambiar código. La implementación se preparó en la rama aislada `codex/culto-studio-adaptacion-visual`. Las pruebas usan datos temporales y fuentes sintéticas; no modifican la biblioteca, Biblia, orden ni distribución reales del usuario.

La consola usa Lexend estática 400/500/600/700 incluida como recurso WPF, fondos carbón y verde esmeralda, paneles de 22 DIP y controles redondeados. La procedencia, licencia OFL y SHA-256 de las fuentes figuran en `THIRD-PARTY-NOTICES.md`. Se comprobó primero el fallo de la prueba al exigir Lexend a la versión Poppins, y después la resolución real de las cuatro caras mediante URI `pack`, sin pesos sintetizados. La tipografía y los colores configurados para los textos proyectados permanecen independientes.

Se conservaron las plantillas de AvalonDock, los seis `ContentId`, controles, manejadores y formatos de datos. Se redondea el contorno de cada panel completo sin sustituir sus plantillas de arrastre. La prueba general verifica flotación y reacoplamiento de los seis paneles, agrupación, persistencia de la distribución y conservación de la sesión. Durante la validación se descartó un intento de sustituir el estilo de pane que anulaba el presentador nativo; esa implementación no forma parte de la entrega.

Las capturas de la base y del resultado se guardan en `.tools/worktrees/culto-polymet/.tools/visual-before` y `visual-final`. Se revisó la consola a 1480 × 900, 1280 × 680 y 1200 × 680 DIP. La base también recortaba el pie del orden y reducía demasiado la salida al bajar la altura. Ahora los mínimos de los monitores son 260 DIP y los ajustes antiguos se normalizan antes de crear los paneles; Medios mantiene su mínimo de 260. La salida reserva una fila de al menos 80 DIP para la imagen y desplaza navegación y controles secundarios. Se comprobó además una salida flotante de 240 × 260 DIP, cuyo panel interior mide 230 × 229: imagen, Logo y Negro quedan dentro. El título se abrevia en una línea, con el nombre completo en su tooltip.

Las comprobaciones visuales verifican el encaje de Agregar/Al orden, la proporción 16:9, Lexend, foco y controles nativos, pestañas sin herencia incorrecta de color y contraste del texto preparado/en vivo. El texto sobre verde usa carbón; los metadatos usan un gris más claro y el foco permanece ámbar. Se corrigió también la opacidad del atajo F5 y la prueba calcula su contraste efectivo. En la salida flotante mínima se comprueba cada botón, slider y casilla dentro del viewport real después de desplazarlo; este conserva al menos 44 DIP para mostrar completo el botón de pausa de 40 DIP.

Resultados de escritorio (los recuentos incluyen la comprobación inicial cuando existe):

| Comando/selector | Resultado |
|---|---|
| `scripts/build.ps1` | Compilación sin errores ni advertencias; 232 Core y 61 Remote correctas |
| `--visual-theme` | 11 comprobaciones correctas y tres capturas comparables |
| Ensayo general de escritorio | 101 correctas y 2 fallos preexistentes descritos abajo |
| `--compact-output` | 3 correctas, incluidos controles estrechos y ventana flotante mínima |
| `--order`, `--content-drag` | 11 y 12 correctas |
| `--media-layout-headless`, `--capture-layout-headless` | 6 y 2 correctas |
| `--bible-tools`, `--youtube-controls` | 17 y 4 correctas |
| `--player`, `--output-player`, `--saved-sets` | 4, 6 y 3 correctas |
| `--remote-order` | 9 correctas y el mismo fallo previo de Logo vacío |
| `--backdrops` | Terminó con código 0, pero el registro solo contiene la comprobación inicial; no se considera validación de sus acciones |
| Renderer `--capture-to-file` | 19 comprobaciones nativas correctas |
| `--cold-play` | 4 correctas; primera imagen en 784 ms y mayor intervalo de interfaz de 36 ms en esta ejecución |

El ensayo general de la base 0.28.3, sin cambios, produjo cinco fallos: fixture de carpeta Imágenes, desbordamiento compacto, arranque del MKV sintético al restaurar negro, monitor demasiado pequeño y comando remoto de Logo sin imágenes. En la ejecución final permanecen **Imágenes no muestra su archivo/recuento de prueba** y **Logo remoto sin imágenes falla**. Ambos se reprodujeron antes del rediseño; no se ocultan ni se atribuyen al tema. El fallo de arranque nativo no reapareció en la ejecución final y no se declara corregido por este trabajo visual.

Evidencias en el worktree: `.tools/design-baseline.log`, `design-release029.log`, `design-visual-final.log`, `design-desktop-final.log`, `design-compact-minimum.log` (fallo de Logo recortado), `design-compact-player-red.log` (controles más altos que su scroll), `design-compact-minimum-final.log`, `design-*.log` de cada selector, `design-capture-to-file.txt` y `design-cold-play.log`. La comparación sin cambios está en `.tools/design-original-desktop-baseline.log` del checkout principal. Los tiempos son observaciones de una ejecución, no una garantía de rendimiento.

Límites: no se controló Chrome ni se verificó el YouTube modificado del usuario. No se ensayaron HDMI físico, teléfono, presentador USB, PowerPoint real con animaciones/videos ni las escalas de Windows 125 % y 150 %. La captura nativa usa una ventana sintética propia. Los motores de reproducción, audio, Move, proyección, Core y Remote no se cambiaron en este rediseño. La versión 0.28.3 se conserva por separado para recuperación; no hay migración de datos.

### Primer cambio de captura a archivo — versión 0.28.3

El usuario confirmó que la espera se producía solo en el primer cambio después de abrir el programa. Se reprodujo con una ventana animada propia y salida local fuera del árbol visual: el primer cambio a MKV tardó 19.566 ms; los siguientes necesitaron una sola orden. Una ejecución posterior con archivos ya cargados tardó 580 ms, de los cuales 154 ms correspondieron a crear el motor; estas cifras de distintas ejecuciones no constituyen una comparación controlada de rendimiento.

Ahora una captura visible inicia la preparación de VLC en segundo plano, compartiendo su tarea con la futura solicitud de archivo. La captura continúa mientras tanto; no se abre un decoder ni se reproduce audio adicional. El cierre libera el motor incluso si la preparación termina después. Repetir una solicitud equivalente de video o audio pendiente conserva su decoder y actualiza la intención de pausa. Un archivo distinto o una configuración diferente siguen sustituyendo la solicitud anterior.

Se comprobaron dos regresiones rojas antes de corregirlas: repetir una solicitud retiraba el decoder que esperaba su primer fotograma y la captura no preparaba el motor antes del primer archivo. El selector `--capture-to-file` pasa 19 comprobaciones con captura real de un proceso sintético separado, primera carga, tres cambios posteriores y repetición de órdenes durante la espera del primer fotograma. Pasaron también las 41 comprobaciones de transiciones y las cuatro del ensayo de arranque, pausa, cierre y última solicitud. El ensayo de arranque agotó inicialmente su espera de ocho segundos en la prueba de pausa; una segunda ejecución completa pasó, con 47 ms de intervalo máximo entre actualizaciones de interfaz y video en 869 ms. Se conservan ambos resultados. Falta ensayar el cambio con el navegador y archivos concretos del usuario; no se controló Chrome ni se reinició su aplicación.

Evidencias: `.tools/capture-to-file-baseline.txt`, `.tools/capture-to-file-red.txt`, `.tools/capture-to-file-warmup-red.txt`, `.tools/capture-to-file-final.txt`, `.tools/capture-switch-smooth-regression.txt`, `.tools/capture-switch-cold-initial.log` y `.tools/capture-switch-cold-regression.log`. La compilación y las pruebas del núcleo y mando quedan registradas en `.tools/release0283.log`.

### Recorte persistente de YouTube — versión 0.28.2

El recorte y la transformación visual se guardan como ajuste de YouTube, sin identidad de ventana ni opciones de audio o cursor. Las ventanas nuevas y los elementos antiguos sin recorte heredan este ajuste; se respetan los recortes propios de cada fuente o elemento del orden. Al cargar datos antiguos se recupera un único ajuste visual existente en las fuentes o el orden; si hay ajustes distintos no se elige uno arbitrariamente. Guardar en el editor y añadir al orden persisten el ajuste, con reversión si falla el guardado. No se modificaron los datos reales del usuario.

La lista recupera una única fuente guardada tras cerrar Chrome y abrir un video de título distinto, únicamente si hay una sola ventana compatible y se confirma que desapareció la identidad original. Una ventana oculta, en otro escritorio o cuyo proceso no puede consultarse no se considera cerrada. Las fuentes ambiguas se eligen manualmente. El editor conserva el recorte al asociarlo a la identidad actual y no lo restablece en la siguiente actualización. La salida, vista previa y restauración desde negro/Logo aplican el mismo ajuste.

Pasaron 12 pruebas sin ventanas de descubrimiento, recortes independientes, reconexión, identidad oculta, migración y persistencia en disco, además de dos pruebas del editor con controles desconectados y sin captura. La regresión de identidad oculta falló antes de aplicar la protección. Compilación sin errores ni advertencias, 232 pruebas del núcleo y 61 del mando correctas. Evidencias: `.tools/youtube-layout-red.log`, `.tools/youtube-hidden-red.log`, `.tools/youtube-layout-final.log`, `.tools/youtube-layout-editor.log` y `.tools/release0282.log`. Esta entrega se preparó sin controlar el escritorio ni reiniciar la aplicación; falta comprobar el recorte real del navegador en la nueva versión. El recorte previamente perdido no puede recuperarse de datos que contienen todos sus valores en cero.

### Compatibilidad de captura al maximizar — versión 0.28.1

Se observó con el navegador real que al maximizar Culto Studio la región de video de Chrome quedaba negra, mientras su interfaz seguía capturándose; al restaurar Culto volvía el video. Se añadió una compatibilidad temporal en la ventana de la consola durante capturas de Chromium para que no se considere completamente opaca en la detección de oclusión. Conserva el marco, los controles nativos y la recepción de clics; se retira al terminar la captura. Incluye notificación de cambio de estado para invalidar el cálculo de oclusión del navegador.

Las cuatro comprobaciones nativas del estilo, entrada, restauración y transición pasaron, junto con un ensayo de captura de una ventana sintética durante tres ciclos de maximizar/restaurar. Evidencias: `.tools/browser-compat-final.log`, `.tools/browser-compat-publish-final.log` y `.tools/local-capture-baseline.txt`. El usuario interrumpió el control con Esc antes de terminar el ensayo final con YouTube: **sigue pendiente confirmar que esta compatibilidad resuelva el negro del navegador real**. La corrección se conserva en 0.28.2.

### Punto de recuperación antes del rediseño

Se conserva la versión 0.28.0 con sus funciones actuales como base para los próximos cambios de diseño y organización. Antes del commit se ejecutó `scripts/build.ps1`: compilación sin errores ni advertencias, 232 pruebas del núcleo y 61 del mando correctas. Evidencia local: `.tools/pre-redesign-checkpoint.log`.

Pendiente conocido: el usuario sigue observando que la captura de YouTube queda negra al maximizar Culto Studio. Se comprobó una captura negra en Chrome, pero no se completó el diagnóstico ni se aplicó una corrección. Las pruebas con ventanas sintéticas de versiones anteriores no validan este caso específico del navegador.

### Arrastre visual y reordenación — versión 0.28.0

Al arrastrar contenido aparece una tarjeta junto al cursor con título, miniatura y acción Añadir/Mover. Reutiliza la caché de miniaturas sin abrir un reproductor. La tarjeta no toma foco ni intercepta el destino y se retira al soltar, cancelar o cerrar. Esc deja el orden y la salida intactos.

Orden de culto y Secuencia admiten arrastre para mover la misma instancia, conservar su identificador y guardar el nuevo orden. Secuencia acepta también contenido de Himnario, Biblia, Medios y YouTube, con marcas de inserción entre tarjetas y en filas envueltas. Añadir desde una fuente crea una copia independiente. El desplazamiento al acercarse a los extremos permite alcanzar otros elementos. Soltar tras mover no reproduce ni abre el menú del elemento; se conservan el clic de previa y el doble clic de proyección.

La prueba nueva de Secuencia falló antes de implementar el cambio: «Sequence press did not arm its card for dragging». Después pasan las 12 comprobaciones de `--content-drag` y las 11 de `--order`, contando la comprobación inicial de cada ejecución. Cubren movimientos en ambas direcciones, persistencia e identidad, sincronización de paneles, geometría de las tarjetas, arrastre de fuentes, tarjeta con título/miniatura, Escape y reproducción posterior. Evidencias: `.tools/drag-red.log`, `.tools/drag-preview.log` y `.tools/drag-order-regression.log`. Los ensayos usan datos temporales.

Compilación y publicación 0.28.0 sin errores ni advertencias; 232 pruebas del núcleo y 61 del mando correctas. Se abrió la distribución publicada y se probó el arrastre real en Orden del culto y Secuencia, en ambos sentidos, sin proyectar contenido. Al terminar se verificaron los 11 identificadores y posiciones originales del culto. El programa quedó abierto en 0.28.0 y los iniciadores habitual, 0.25, 0.26 y 0.28 apuntan a esta entrega. Evidencia adicional: `.tools/release028.log`.

### YouTube, reconexión y audio conservado — versión 0.27.0

La captura y sus acciones pasan a una pestaña YouTube. Al abrir, enumera ventanas de Chrome cuyo título contiene YouTube, sin iniciar captura, preparar contenido, proyectar ni modificar audio. Entrar en la pestaña actualiza la lista; mientras está abierta se actualiza cada 2,5 s. Las fuentes guardadas conservan recorte y transformación al recuperar una identidad exacta o un título único compatible; las ambiguas permanecen independientes. Las capturas antiguas de biblioteca migran a YouTubeSources conservando sus identificadores y sin vincular las copias del orden. Se elimina la pausa de capturas en consola y reproductor flotante; el teléfono publica canPause=false y rechaza esos comandos. Los archivos conservan sus controles.

Se reprodujo el fallo permanente al minimizar/restaurar una fuente propia: el motor trataba la falta temporal de ventana/WGC como fatal y la superficie anulaba el cliente, quedando pausada. Ahora se retiene la última imagen y se recupera el trabajador con espera acotada entre intentos, manteniendo la misma ventana/proceso/arranque/clase/ejecutable. La pérdida definitiva de identidad sigue siendo terminal. Un audio ya establecido mantiene su ganancia durante la recuperación visual. Maximizar una ventana sintética que cubre la fuente ya pasaba antes; se distingue ese caso del fallo de minimización reproducido.

Mantener audio es optativo y persistente. Conserva la misma fuente en ejecución al mostrar texto, Biblia, imagen, Logo o negro. Volver al video y F9 son una acción de regreso, sin alternancia: reusan la fuente y su posición. Otro archivo o captura sustituye la fuente conservada mediante fundido; desactivar la opción retira el fondo sonoro con fundido sin bloquear. Las comparaciones de fuente ignoran únicamente los cambios de título de la ventana, conservando los demás ajustes. Con la opción desactivada, las capturas restauradas de negro/Logo vuelven a imagen y audio automáticamente, ya que no existe una falsa pausa en la interfaz; los archivos de video mantienen su restauración pausada anterior.

Verificación: siete pruebas sintéticas de descubrimiento/migración, tres pruebas WPF de controles YouTube/audio/regreso más la comprobación inicial, 50 comprobaciones nativas de medios conservados, 67 de captura/reconexión/retención, 41 de mezcla de videos y 14 de fundido. La captura nativa incluye 17 s minimizada, cierre del trabajador propio, cambio de título sin reemplazo y cambio de recorte con reemplazo, cancelación, retirada y restauración de negro/Logo. Pasaron también las pruebas de panel estrecho, reproductor flotante y arranque asíncrono. El ensayo de persistencia usa un video sintético extendido temporalmente mediante ffmpeg para que el final del archivo no invalide la medición de volumen; la aplicación no incorpora esa dependencia.

Evidencias: `.tools/youtube-sources.log`, `.tools/youtube-controls.log`, `.tools/youtube-cold-regression.log`, `.tools/youtube-compact-regression.log`, `.tools/youtube-player-regression.log`, `.tools/persistent-result.txt`, `.tools/capture-recovery-result.txt`, `.tools/capture-title-red.txt`, `.tools/capture-backdrop-red.txt` y `.tools/capture-restore-video-regression.txt`. Los ensayos usan fuentes propias y datos temporales. La suite antigua de fondos conserva un fallo previo de color neutro cuando falta la imagen de Logo; no se cambió ese comportamiento en esta entrega.

### Transformación visual de capturas — versión 0.26.0

Los campos de recorte se sustituyen por un lienzo 16:9 con ocho tiradores. Arrastrar mueve o escala conservando proporciones; Alt recorta en píxeles de la fuente, Shift permite escala independiente y Ctrl desactiva el ajuste a bordes y centro. Los botones y el menú contextual permiten ajustar, estirar, centrar y restablecer; los atajos Ctrl+F/S/D/R actúan con el foco en el lienzo. Las flechas permiten mover con teclado y Esc cancela un arrastre. Se siguió la referencia oficial https://obsproject.com/kb/keyboard-shortcuts.

Durante la edición se mantiene una sola captura sin recorte: el lienzo aplica la transformación localmente y no reinicia el trabajador al mover el ratón. La posición y el tamaño se guardan como coordenadas normalizadas, junto al recorte original, y el motor gráfico aplica ambos al producir la salida. Se conservan las capturas antiguas sin transformación, ajustadas automáticamente. El editor de biblioteca abre ahora el mismo editor visual para fuentes de ventana.

Pasaron cinco pruebas geométricas de recorte, recuperación del borde, escala, proporción, Shift, Ctrl, límites y serialización. El selector WPF aprobó sus cinco comprobaciones más la inicial de independencia; incluye controles dentro de 760 × 540, ausencia de campos de píxeles y transformación sin reiniciar la captura. El ensayo nativo aprobó quince comprobaciones: además de oclusión y recorte, verifica posición, escala independiente y negro fuera del rectángulo de salida. Evidencias: `.tools/capture-transform-tests.log`, `.tools/capture-canvas-picker.log`, `.tools/capture-canvas-native-result.txt` y `.tools/capture-canvas-native.log`.

Compilación y publicación completadas con cero advertencias y errores; pasaron las 232 pruebas de Core y 60 de Remote (`.tools/release026.log`). Se abrió 0.26 y se eligió una ventana sintética propia, animada y silenciosa, en Capturar ventana. Se observaron los ocho tiradores, se redujo el tamaño con arrastre físico y se probaron Ctrl+S y Ctrl+R; la captura continuó cambiando de color durante la edición. Los modificadores Alt/Shift/Ctrl se verificaron mediante la geometría automatizada; no se simuló físicamente su combinación con arrastre. Se canceló sin añadir la prueba al orden y se conservaron sus once elementos y los 620 contenidos actuales de biblioteca.

### Primera reproducción sin bloquear la interfaz — versión 0.25.2

Se reprodujo en la distribución 0.25.1: tras abrir y proyectar el primer himno, Windows marcó el proceso como no respondiente y se recuperó después. Las muestras de dotnet-stack 7–14 mantuvieron el hilo de interfaz dentro de LibVLC..ctor → ProjectionSurface.CreatePlaybackEngine → ProjectionMixer.Load. El lector de medios y la mezcla no habían comenzado: la espera estaba en la inicialización nativa de VLC. Evidencias locales: `.tools/cold-live-stack-*.txt`. Las pruebas desde el directorio de compilación no reprodujeron esa espera larga, por lo que se comprobó también el ejecutable publicado.

El mezclador inicializa su motor compartido mediante Task.Run y continúa la petición en el Dispatcher al terminar. Comprueba si la solicitud sigue vigente antes de reproducir; conserva cambios de selección, pausa y cierre durante la espera. Un fallo permite reintentar y conserva la salida anterior. Cerrar durante la inicialización libera el motor cuando termina sin esperar desde la interfaz. La barra de estado indica Preparando reproductor durante esa carga.

La prueba `--cold-play` fuerza una inicialización nativa pendiente mediante una puerta de prueba y verifica respuesta del Dispatcher, descarte de una solicitud reemplazada, pausa durante la carga y cierre sin esperar. El ensayo de primera reproducción también mide los latidos del Dispatcher: antes registró 396–413 ms de pausa desde el directorio de compilación; después registró 34–45 ms. La reproducción real del himno 001 con copia temporal de la configuración se verificó en tres procesos independientes antes del cambio. Evidencias: `.tools/cold-async-red.log`, `.tools/cold-async-tests.log`, `.tools/cold-order-regression.log`.

Pasaron las 41 comprobaciones nativas de `--smooth-transitions`, las once del selector de orden, 227 pruebas de Core y 60 de Remote. El ensayo de mezcla ahora espera la inicialización nativa por separado: su plazo de diez segundos para video comienza después de preparar el motor. La primera ejecución agotó ese plazo porque incluía también la carga nativa que antes bloqueaba de forma síncrona fuera de la medición; la ejecución final completa pasó. Evidencias: `.tools/cold-smooth-result.txt` y `.tools/release0252.log`.

Se abrió la nueva distribución 0.25.2 y se proyectó el primer himno desde el orden. La consulta de interfaz volvió en menos de un segundo mientras la salida todavía esperaba imagen; posteriormente se observó el video avanzar a 00:09 con duración 01:59 y los controles respondieron. Se conservan los diez elementos actuales del orden y la salida HDMI permanece desactivada. Los iniciadores general y 0.25 apuntan al parche 0.25.2. Esta comprobación visual no equivale a una prueba de HDMI físico ni de todos los equipos y archivos.

### Tecla Supr en el orden — versión 0.25.1

Supr/Delete elimina el elemento seleccionado cuando el foco está dentro de la lista del orden. Reutiliza la acción de quitar del orden y su persistencia; conserva biblioteca, archivos y salida actual. La repetición automática de una tecla mantenida no elimina elementos sucesivos. Los campos de búsqueda y edición conservan su comportamiento de teclado.

Se verificó primero el fallo por ausencia del atajo y después pasó el selector WPF `--order`, incluida la nueva comprobación de eliminación persistida y aislamiento del campo de búsqueda, con cero fallos. En la primera ejecución también falló una comprobación previa de reproducción de video; la ejecución final completa aprobó las once comprobaciones del selector. Evidencias: `.tools/order-delete-red.log`, `.tools/order-delete-tests.log` y `.tools/release0251.log`. Los ensayos usaron datos temporales.

### Reproductor de salida flotante — versión 0.25.0

El doble clic en el monitor En pantalla abre una única ventana redimensionable. Usa el mismo compositor mediante OutputMonitor y no crea otro decodificador ni otra sesión de audio. Sus controles actúan sobre la salida de la consola: pausa, reinicio, avance, posición, volumen, silencio y repetición. La captura en directo expone congelar/continuar y deshabilita la búsqueda temporal. F11 o doble clic alterna pantalla completa en el monitor donde está el reproductor; Esc restaura los límites anteriores. Fijar controla si permanece encima. La ventana no depende de la minimización de la consola y se cierra con la aplicación.

Se ejecutó primero una prueba que falló por la ausencia de OpenOutputPlayer. Las cinco pruebas posteriores de `--output-player` pasaron: instancia única y compositor compartido, pausa/búsqueda nativa sin reanudar, volumen y pantalla completa, controles dentro de 480 × 320 y cambio de contenido/cierre sin detener salida. Pasaron también las tres regresiones de `--player`. Ambos selectores incluyen además la comprobación inicial de independencia entre biblioteca y orden. Evidencias: `.tools/output-player-red.log`, `.tools/output-player-tests.log` y `.tools/output-player-regression.log`. Las pruebas usan un video sintético y un directorio de datos temporal, conservando el orden del usuario.

La compilación y publicación terminaron correctamente con 227 pruebas de Core y 60 de Remote aprobadas (`.tools/release025.log`). Se abrió 0.25 y se reprodujo el himno 001 del orden real, sin activar HDMI. El doble clic físico sobre En pantalla abrió el reproductor; se observó el avance del video, sus proporciones y las franjas negras. Otro doble clic amplió a pantalla completa y Esc restauró el tamaño anterior. El reproductor quedó abierto en pausa, con los 12 elementos del orden conservados. No se probaron nuevas funciones de PowerPoint ni salida física HDMI en esta entrega.

### Captura de ventana y audio de aplicación — versión 0.24.0

Se incorpora una fuente de ventana al orden y a la biblioteca. El selector permite elegir explícitamente una ventana abierta, comprobar su imagen y configurar recorte, cursor y audio. No se selecciona ni captura ninguna ventana automáticamente. El motor aislado usa Windows Graphics Capture mediante libobs-winrt del runtime OBS incluido; el compositor recibe fotogramas BGRA y comparte el resultado entre los monitores del programa y la salida.

Pasaron 227 pruebas de Core y 60 de Remote. El ensayo nativo de captura verificó 12 condiciones con una ventana sintética propia: fotogramas cambiantes, captura al cubrir la fuente con otra ventana, recorte, franjas negras, cancelación, cierre de fuente y retirada del proceso auxiliar. El ensayo de integración verificó 26 condiciones con una fuente animada y audible en otro proceso: preparación después de un fallo, coincidencia de los monitores, audio sin duplicación, congelar/continuar, negro/restaurar, cambio a video, retirada silenciosa y conservación de la salida anterior cuando falla una captura entrante. También pasó la regresión nativa `--smooth-transitions` de videos.

El controlador de audio actúa sobre las sesiones Windows del proceso seleccionado y sus descendientes; no reproduce una segunda copia ni cambia el volumen maestro. Sus 13 comprobaciones nativas verificaron ganancia, suma de capturas del mismo proceso, silencio al retirar, restauración y conservación del volumen de otra aplicación. NAudio.Wasapi 2.2.1 se incorpora ahora a producción, con su licencia MIT. El ensayo WPF del selector pasó sus cuatro comprobaciones y la comprobación inicial de independencia de biblioteca y orden.

Evidencias locales: `.tools/window-capture-native.log`, `.tools/capture-integration-result.txt`, `.tools/capture-integration-native.log`, `.tools/captured-application-audio.log`, `.tools/window-capture-picker.log`, `.tools/capture-video-regression.log` y `.tools/release024.log`. Las capturas WASAPI sintéticas se excluyen de Git. La publicación completa terminó correctamente; el ajuste visual de contraste se publica por separado en `.tools/release024-visual.log`.

Se abrió la distribución 0.24 y se comprobó visualmente Biblioteca → Capturar ventana: lista sin selección inicial, vista previa vacía, controles de recorte, audio activado y botón de añadir deshabilitado hasta recibir imagen. Se conservan los 12 elementos del orden, los 619 contenidos y los 603 archivos de Medios. No se añadió ninguna ventana personal al orden para la prueba.

Límites: la fuente debe permanecer abierta y sin minimizar. Congelar captura detiene su imagen y silencia su audio, pero no pausa el reproductor de YouTube. El audio abarca otras pestañas o ventanas del mismo proceso del navegador. Al retirar una captura, ese navegador permanece silenciado hasta volver a usarla, devolver el audio desde Biblioteca o cerrar Culto Studio. Las transiciones que involucran captura y tienen Move seleccionado usan disolución para mantener imagen en movimiento. Se probó el motor con fuentes sintéticas propias; no se realizó una reproducción directa de YouTube ni una prueba en las pantallas HDMI o la consola Yamaha.

### Audio independiente y fundido continuo — versión 0.23.0

Se reprodujo la interferencia mediante captura WASAPI del dispositivo «Altavoces (4- Realtek(R) Audio)», sin micrófono. Dos tonos sintéticos independientes permiten medir cada reproductor. Antes de corregir, precargar el segundo a volumen cero redujo la amplitud del primero al 71,5 % y volver a silenciarlo la redujo al 61,3 %, con fluctuaciones y fuga del entrante. La causa es el control compartido de volumen/silencio del módulo mmdevice de VLC. La fábrica de reproductores ahora selecciona DirectSound, cuyo volumen se aplica al búfer individual, sin guardar ese volumen entre reproductores.

La segunda regresión capturada fue una caída de la suma de amplitudes al 25,9 % durante el fundido, incluso con los reproductores ya aislados. Se compensa la curva cúbica nativa de VLC únicamente en la ganancia del fundido, conservando el volumen maestro. Las capturas finales de 250 y 1200 ms mantuvieron la suma normalizada entre 0,94 y 1,05. El ensayo incluye la carga del entrante, el solapamiento y la retirada del saliente; comprueba también la cobertura temporal para no ocultar silencios por paquetes ausentes. No equivale a certificar todos los archivos ni otros dispositivos de audio.

Pasaron las suites nativas `--audio-isolation`, `--audio-crossfade`, `--audio-fades` y `--smooth-transitions`, además de 216 pruebas de Core y 60 de Remote. El ensayo de video verifica fotogramas y tiempo avanzando durante la mezcla, negro/fondo/restauración, fallo de carga, cambios rápidos, pausa, reinicio y fin natural. La dependencia NAudio.Wasapi se limita al proyecto de pruebas; no se incorpora a la aplicación.

Evidencias locales: `.tools/audio-isolation-before.json`, `.tools/audio-crossfade-before.json`, `.tools/audio-isolation-final.txt`, `.tools/audio-crossfade-final.txt`, `.tools/audio-fades-final.txt`, `.tools/smooth-transitions-final.txt` y `.tools/release023.log`. Las grabaciones y mediciones finales se generan en `tests/Culto.Renderer.Smoke/fixtures/audio-*-loopback.wav` y `audio-*-measurements.json`, excluidas de Git. Los selectores WASAPI se ejecutan explícitamente porque necesitan salida de audio y las demás aplicaciones en silencio.

Referencias de implementación: [VLC mmdevice](https://raw.githubusercontent.com/videolan/vlc/3.0.x/modules/audio_output/mmdevice.c) y [VLC DirectSound](https://raw.githubusercontent.com/videolan/vlc/3.0.x/modules/audio_output/directsound.c). Pendiente ensayo en la salida Yamaha y pantallas físicas de la iglesia.

Se cerró normalmente la instancia 0.21 y se abrió la distribución 0.23. En su interfaz se reprodujo el himno 001, se cambió al 002 mediante doble clic, después a un MP4 desde Medios y finalmente a Negro. Se observó la reproducción progresar y el nuevo contenido en ambos monitores. Se conserva el orden de 12 elementos, la biblioteca de 619 contenidos y los 603 archivos de Medios; la aplicación quedó abierta, en negro y pausada, con HDMI desactivado. Esta comprobación visual de archivos del usuario se distingue de la medición WASAPI con señales sintéticas descrita arriba.

### Logo con imágenes automáticas — versión 0.22.0

Fondo iglesia se renombra Logo. Según la aclaración del usuario, clic izquierdo muestra inmediatamente la presentación con disolución y clic derecho abre su editor. La lista anterior se conserva. El editor trabaja con copias y permite agregar, quitar, ordenar, elegir imagen inicial y configurar permanencia (1–3600 s) y transición (100–3000 ms), inicialmente 10 s y 300 ms. Guardar persiste las opciones; Cancelar no modifica la configuración.

`LogoSlideshow` es independiente de WPF y recibe el reloj monótono del controlador. Espera la finalización de cada transición antes de medir la permanencia, repite en orden, conserva una imagen fija y descarta muestras atrasadas. El controlador detiene el timer al proyectar otro contenido, poner negro o cerrar; conserva los medios pausados para restaurarlos. También contempla el primer envío que espera un fundido de PowerPoint, clics repetidos durante esa espera y archivos ausentes. Las franjas de las imágenes del logo son negras.

Se añadieron **12 pruebas puras** de opciones, ciclo, tiempo de transición, snapshots y parada. Las pruebas WPF de Logo, editor y controles se actualizaron y compilaron, pero **la presentación real, los clics y la apariencia del editor siguen pendientes de ensayo visual**. No se abrió ni reinició la aplicación. Evidencia de compilación, pruebas sin ventanas y publicación: `.tools/release022-headless.log`.

### Explorador de medios inferior — versión 0.21.0

Se trasladaron las carpetas de Windows a un panel Medios junto a Secuencia. Incorpora lista, galería, búsqueda, orden por nombre, carpeta personalizada y preferencias persistentes. Comparte la preparación, proyección y arrastre al orden existentes; PowerPoint no recibió cambios. El layout anterior migra de cinco a seis paneles sin sustituir posiciones ni tamaños guardados. La galería reduce sus tarjetas y oculta la ruta cuando falta altura. La consulta de diseño no proporcionó una referencia específica de explorador WPF; se siguieron los estilos existentes y controles nativos.

Las miniaturas se obtienen en un hilo STA independiente mediante Windows Shell, con cola de 64 y caché de 128 imágenes. La ausencia de un proveedor de miniaturas deja icono y título; los controles reciclados cancelan solicitudes anteriores y los bitmaps se congelan antes de usarlos en WPF. No se crean reproductores extra.

Se añadieron seis pruebas puras de migración y seis de geometría. El arnés **`--media-layout-headless`** mide y organiza controles desconectados, sin crear Application, Window, fuentes HWND ni un bucle de interfaz. Sus **seis comprobaciones** verifican 10.000 elementos, número acotado de tarjetas, reutilización real de contenedores, scroll al final, panel estrecho, altura compacta, ScrollIntoView y cambios de colección. Detectó y permitió corregir un fallo de inicialización del generador en el primer Measure.

Compilación y publicación completadas sin errores ni advertencias. Pasaron **204 pruebas del núcleo, 60 del mando y seis del arnés de galería: 270 comprobaciones sin ventanas**. Las pruebas WPF de carpetas, preferencias, arrastre, distribución y Secuencia se actualizaron y compilaron. **Quedan pendientes los clics físicos, la apariencia completa y la extracción real de miniaturas de los archivos de esta PC**; no se abrió ni reinició el programa. Evidencia de compilación y publicación: `.tools/release021-headless.log`. Evidencia del arnés de controles sin ventanas: `.tools/media-layout-headless.log`.

### Franjas negras en videos — versión 0.20.1

La superficie de video usaba el fondo general RGB(16,23,34), visible en las franjas de los archivos que no llenan la salida. Ahora usa negro puro en la reproducción de video y conserva `Stretch.Uniform`. El monitor y la vista previa reflejan esa misma superficie. Los fondos elegidos para Biblia y Fondo iglesia conservan sus estilos. Compilación y publicación sin interfaz registradas en `.tools/release0201-headless.log`; la comprobación visual sigue pendiente, sin abrir ni reiniciar el programa.

### Mezcla continua y tiempos rápidos — versión 0.20.0

La salida utiliza un compositor estable con dos superficies temporales durante el cambio. La anterior continúa reproduciéndose mientras la entrante carga sin sonido; el primer fotograma inicia el reloj compartido de disolución y fundidos de audio. Corte, Disolución, Desplazamiento y Zoom usan esta ruta. La liberación del reproductor retirado se hace fuera del hilo de interfaz, tras retirarlo de la composición y detener sus temporizadores; el buffer se libera después del reproductor nativo. Vista previa, monitor local y HDMI siguen compartiendo la misma salida.

Los valores iniciales son **300 ms visuales y 250 ms para salida/entrada de audio**, editables en pasos de 50 ms con botón Restablecer. Se migra una sola vez la combinación antigua predeterminada 500/1500/1500; otras combinaciones se conservan. Cada solicitud captura sus ajustes. Las duraciones se ejecutan simultáneamente, y la mezcla termina cuando termina la más larga, sin sumar los tiempos. Negro y fondo conservan el reproductor pausado para restaurarlo; los cambios rápidos conservan la última solicitud. Un error al cargar mantiene el contenido anterior y recupera la identidad de salida en la sesión sin borrar la selección preparada.

La solución compila sin errores ni advertencias. **192 pruebas del núcleo y 60 del mando aprobadas: 252 en total**. Las nuevas pruebas puras cubren temporización simultánea, duración cero, límites, migración de ajustes y recuperación de sesión. La publicación autónoma y las comprobaciones sin interfaz se registran en `.tools/release020-headless.log`.

Se compiló un nuevo ensayo nativo `Culto.Renderer.Smoke --smooth-transitions` para comprobar fotogramas y tiempo del video saliente durante la mezcla, volúmenes simultáneos, restauración tras fondos, carga fallida, reemplazos rápidos y controles pendientes. Se actualizaron las pruebas del diálogo de ajustes y el acceso a la superficie activa. **No se ejecutaron estos ensayos con ventanas, no se reinició el programa y no se verificó aún la fluidez visual ni audible en esta PC**, respetando la restricción del usuario.

**Límites:** Move continúa usando capturas estáticas con su complemento nativo; no recibe fotogramas vivos de ambos videos. PowerPoint conserva su ruta propia de reproducción y audio. Estas rutas no se presentan como verificadas por las pruebas de la nueva mezcla VLC.

### Pasajes agrupados y edición de referencias — versión 0.19.0

Los rangos escritos seleccionan todos sus versículos; los resultados usan `SelectionMode.Extended` para Shift+clic y Shift+flechas. El grupo se convierte en un único `Cue`, con el texto íntegro del catálogo, numeración y referencia compacta. La selección conserva orden canónico e identidad estable mientras no cambie; la navegación reemplaza su tramo en la lectura por el contenido agrupado. Añadir o arrastrar copia un solo elemento al orden. Los gestos con Shift/Ctrl no activan la captura de arrastre; pulsar un miembro de un grupo conserva su selección para arrastrarlo o proyectarlo con doble clic.

El editor reconoce las posiciones de libro, capítulo y versículos de una cita, incluidos alias, nombres numerados y rangos. Clic, foco y Tab seleccionan las secciones sin cambiar la consulta ni proyectar. Las consultas por palabras conservan el comportamiento normal.

Se añadieron **28 pruebas puras**: siete de composición de pasajes y 21 de análisis de referencias; aprobaron tras comprobar fallos previos a la implementación. La suite del núcleo aprobó **166 pruebas**, y el mando **60: 226 en total**. La solución compila sin errores ni advertencias y la publicación autónoma terminó con código 0. Se añadieron cuatro pruebas WPF de integración para selección, proyección, navegación y copia al orden, pero **los gestos físicos de Shift, el editor y la proyección visual quedan pendientes de ejecución** por la restricción de control de escritorio. El registro de compilación, pruebas sin interfaz y publicación está en `.tools/release019-headless.log`.

### Proyección bíblica con Enter y doble clic — versión 0.18.1

Se conectaron Enter en el buscador, Enter en los resultados y doble clic izquierdo sobre un versículo con la misma acción de proyectar que utiliza el resto de la consola. Se comprueba que el resultado pertenezca a la búsqueda vigente, conservando la salida ante consultas inválidas o sin resultados. La escritura, selección simple y navegación entre capítulos siguen preparando sin proyectar. Se conserva la lectura bíblica completa para Siguiente/Anterior y se ignora la repetición automática de Enter.

Se actualizaron y ampliaron las pruebas WPF para comprobar el versículo realmente pulsado aunque otra fuente esté preparada, búsquedas inválidas, doble clic en espacio vacío/derecho y Enter en la lista. Estas pruebas de interfaz quedan pendientes de ejecución para respetar la restricción de control de escritorio. La compilación, pruebas sin interfaz y publicación se registran en `.tools/release0181-headless.log`.

### Vista previa compartida y acciones del orden — versión 0.18.0

La vista previa comparte el compositor de salida cuando no hay otro contenido preparado. Preparar video/audio muestra una portada sin crear un reproductor VLC; se retiraron todos los controles independientes. «Ver salida» recupera el reflejo sin enviar de nuevo ni reiniciar. Preparar contenido editado con el mismo ID conserva la distinción frente a la copia que está en vivo. El clic izquierdo muestra Reproducir/Eliminar debajo del orden, reservando espacio para no desplazar filas durante un doble clic.

Compilación de la solución sin errores ni advertencias. **138 pruebas del núcleo y 60 del mando aprobadas: 198 en total**. Las cinco pruebas nuevas cubren seguimiento, preparación, cambio del orden, negro/fondo, regreso sin reproyectar e independencia de las copias. Se actualizaron las comprobaciones WPF de orden, reproductor, fondos y controles; se compilaron, pero no se ejecutaron ventanas ni controles de escritorio en esta entrega. La publicación autónoma finalizó con código 0 mediante `scripts/build.ps1 -Publish -OutputDirectory artifacts\CultoStudio-0.18.0`; registro en `.tools/release018-headless.log`.

PowerPoint sigue usando una sola presentación. La vista previa local intenta un thumbnail DWM del HWND raíz recortado a la región del monitor de salida, porque DWM no permite un HWND hijo como origen. Se verifican los resultados nativos, los cambios de ventana al desacoplar y el solapamiento para evitar realimentación; ante rechazo se muestra «PowerPoint · ver En pantalla». **El recorte local, la imagen de Office y la interacción real siguen pendientes de validación visual.** El espejo de videos/textos usa directamente el mismo `ProjectionSurface` mediante `VisualBrush`, sin capturar otras aplicaciones.

Esta entrega conserva las limitaciones nativas de Move y audio de PowerPoint enumeradas para 0.17. El programa abierto no se reinició ni se modificaron los datos habituales para verificar 0.18.

### Motor Move y PowerPoint — versión 0.17.0, verificación sin interfaz

Se preparó `artifacts/CultoStudio-0.17.0` por separado, sin reemplazar ni reiniciar la aplicación abierta. `scripts/build.ps1 -Publish -OutputDirectory artifacts\CultoStudio-0.17.0` terminó con código 0, sin advertencias ni errores. Pasaron **133 pruebas del núcleo y 60 del mando: 193 en total** (`.tools/release017-headless.log`). Los proyectos de escritorio y reproductor se compilaron, pero sus pruebas con ventanas no se ejecutaron por indicación del usuario.

La entrega contiene un host privado sin ventana para el complemento **Move Transition 3.2.1** y **libobs 33.0.1**. Se verificaron los hashes de los ZIP oficiales, los 265 archivos extraídos, arquitectura AMD64 y exports de todos los enlaces nativos usados por el host, leyendo bytes sin cargar DLLs (`.tools/obs-move-static-exports.log`). Las pruebas puras cubren framing del pipe, lecturas parciales, límites de tamaños, escrituras concurrentes, estructura ABI y barreras de timestamp que descartan fotogramas anteriores.

El fundido de PowerPoint usa una envolvente sobre `MediaFormat.Volume` de los medios de la copia propia. Las pruebas cubren cancelación, restauración, solicitudes reemplazadas y conservación de pausa/reinicio/negro y de ajustes capturados durante el cambio. La supresión de barras solo acepta una ventana atribuible al HWND propio por su cadena de propietarios; su política se prueba sin llamadas Win32.

**Pendiente de ejecución:** carga/renderizado real de Move con la GPU, efecto audible de `MediaFormat.Volume` durante reproducción y propiedad/desaparición de la barra flotante de PowerPoint. El host no se ejecutó, las DLLs no se cargaron y no se abrió ni controló ninguna aplicación para esta verificación. Move trabaja con dos capturas completas del compositor; no se presenta como un editor de escenas OBS ni como compatibilidad con todos los filtros del paquete. Detalles: [integración nativa y límites](obs-move-native.md).

### Biblia, transiciones, cultos guardados y PowerPoint — versión 0.16.0

El editor bíblico permite elegir imagen o color de fondo, oscurecimiento, fuente, tamaño, color, negrita/cursiva, alineación y sombra/brillo. Su vista previa usa el mismo renderizador y cancelar no modifica la salida. Guardar mantiene el contenido en vivo hasta el siguiente envío. La búsqueda admite abreviaturas, citas separadas por espacios, capítulos y frases, con actualización automática y navegación por teclado.

La configuración global conserva Corte, Disolución, Desplazamiento o Zoom y duraciones independientes para imagen y audio. Los valores iniciales de la aplicación son 500 ms visuales y 1.500 ms de salida/entrada de audio. Los cambios de video a texto, Biblia, imagen o fondo pasan por el mismo fundido del reproductor; F8 también lo utiliza. La Biblia sigue la transición global salvo una elección explícita propia.

Colecciones conserva grupos de videos y Cultos guardados conserva órdenes completos. Añadir y reemplazar crean identificadores independientes; reemplazar archiva el orden anterior y conserva la salida actual. Las pruebas usan carpetas temporales y verifican persistencia, cancelación y recuperación ante fallo de guardado.

PowerPoint usa Microsoft PowerPoint instalado y abre una copia sin título y de solo lectura. La prueba nativa crea un PPTX temporal con dos diapositivas, una animación por clic y un video MP4 incrustado. Además de comprobar los índices y tiempos internos de Office, compara píxeles reales del monitor local para detectar animaciones o videos congelados. También verifica la navegación sin cambiar el foco, la pausa del video y el negro, y conserva tanto el hash del PPTX original como la cantidad de presentaciones preexistentes. Las transiciones y medios incrustados siguen el motor de PowerPoint; no se convierten en imágenes. El fundido de audio de VLC no modifica el audio interno de PowerPoint.

El presentador registra Av Pág/Re Pág o flechas izquierda/derecha como teclas globales opcionales. Las pruebas comprueban despacho, conflictos, cambio de asignación y liberación al desactivar/cerrar. No identifican un dispositivo USB particular: esas teclas del teclado también quedan reservadas. El presentador físico y el HDMI real aún requieren ensayo en el equipo de la iglesia.

La revisión final compiló sin advertencias ni errores y aprobó **84 pruebas del núcleo, 60 del mando y 113 comprobaciones de escritorio** (`.tools/release016-final.log`). La suite adicional de PowerPoint aprobó **10 comprobaciones** (`.tools/powerpoint-final-chrome.log`): avance y retroceso visibles de la animación, video en movimiento, controles sin tomar el foco, negro, pausa y preservación de documentos. El panel oculta únicamente el dock de la presentación propia y ajusta el área de contenido usando sus medidas reales; la prueba verifica que no quede una barra de Office en la imagen.

El reproductor aprobó **127 comprobaciones** en `.tools/renderer-release-final-result.txt`. En la ejecución conjunta anterior hubo un timeout al reiniciar el video después de restaurar desde negro; no se reprodujo en el ensayo focalizado ni al repetir únicamente el reproductor completo. Se añadió diagnóstico del estado nativo de VLC sin cambiar el producto, los tiempos límite ni las aserciones. Las suites aprobadas suman **394 comprobaciones**, incluyendo las 10 de PowerPoint.

Se publicó la distribución autónoma **0.16.0** con `scripts/build.ps1 -Publish`, código 0 (`.tools/publish016-final.log`). Antes de que el usuario detuviera el control de la PC, la revisión manual de esa distribución, usando `.tools/qa-016`, mostró el rectángulo animado y el video incrustado dentro de En pantalla, sin barra inferior, y abrió el editor bíblico con su vista previa. La sesión de ensayo quedó abierta al detenerse la revisión; no se cerró ni se sustituyó por la sesión habitual después de la indicación del usuario. Al volver a abrir normalmente el iniciador se usan los datos habituales, no los del ensayo.

Durante esa revisión apareció una pequeña barra flotante de Office «Presentación / Reanudar presentación» después de pausar. Su pertenencia a la copia propia o a la presentación del usuario que también estaba abierta no se pudo confirmar; queda pendiente de identificar, sin modificar barras globales de PowerPoint. La revisión manual de los otros diálogos quedó incompleta. Los hashes de `workspace.json` y `biblia.json` habituales permanecieron iguales durante las pruebas.

### Arrastre al orden y carpetas de Windows — versión 0.15.0

La biblioteca y los resultados bíblicos permiten arrastrar contenido al orden. Las fuentes se copian con identificadores independientes; arrastrar dentro del orden mueve el elemento existente. La inserción usa la mitad superior/inferior de cada fila y admite orden vacío o espacio final, con línea violeta y desplazamiento en los bordes. El guardado conserva texto bíblico, referencia, versión, número de himno y ruta multimedia. Un clic prepara; doble clic proyecta el elemento añadido.

Videos e Imágenes leen las carpetas conocidas de Windows; Descargas resuelve su ubicación mediante `SHGetKnownFolderPath`. Incluyen subcarpetas y omiten enlaces de directorio que podrían formar ciclos. La lectura ocurre fuera del hilo de la interfaz, admite cancelación y conserva identificadores por ruta. Un observador actualiza los archivos; el botón circular permite actualizar manualmente. Cambiar de categoría cancela lecturas anteriores. La actualización conserva la preparación y la salida, incluso si se había preparado otro elemento del orden o de la Biblia.

Las pruebas de fuentes usan archivos temporales y ubicaciones de carpetas sustituidas. Cubren persistencia, copias independientes, actualizaciones por creación/borrado, cancelación, recuperación de una carpeta ausente y reproducción MKV/versículo desde el orden.

`scripts/build.ps1 -Smoke` terminó con código 0: **60 núcleo + 60 mando + 94 escritorio + 65 reproductor = 279 comprobaciones**, sin errores ni advertencias. Evidencia: `.tools/folders-full-test.log`.

La verificación con ratón real detectó que cargar la vista previa de un video durante mouse-down podía perder un arrastre rápido. La carga se difiere hasta soltar el clic; el arrastre captura el origen y transporta un identificador de texto mediante OLE, manteniendo los objetos dentro de la aplicación. Se verificó después el arrastre rápido de «002 Da gloria al Señor» al orden y su reproducción con doble clic en la salida local. También se arrastró Juan 3:16. Se retiraron el himno 002 y el versículo duplicado usados en esa comprobación, y se dejaron pausadas previa/salida. Descargas mostró sus cinco archivos multimedia reales. La biblioteca conservó 619 elementos y el orden quedó con cinco, incluido el himno 001 incorporado durante la revisión.

Tras esas correcciones se repitió toda la suite de escritorio: **94 comprobaciones correctas, código 0** (`.tools/folders-desktop-final.log`). Se publicó la distribución autónoma 0.15.0 y quedó abierta en Descargas.

### Fondos de salida y lista de imágenes — versión 0.14.0

Debajo del reproductor de salida aparecen Fondo iglesia y Fondo negro, fijos fuera del desplazamiento de controles. Fondo iglesia abre una lista con miniaturas; elegir una imagen la envía con disolución. La lista permite agregar varios archivos, quitar referencias sin borrar archivos, elegir fondo sencillo y volver al contenido anterior. La lista y la última imagen elegida se guardan con el espacio de trabajo. Fondo negro activa negro y, al pulsarlo otra vez, devuelve el contenido anterior pausado.

La salida baja el audio durante 180 ms y disuelve la imagen durante 400 ms. Conserva el mismo medio y su posición, sin reemplazar el elemento en vivo ni la vista previa. Restaurar durante una transición conserva la pausa; las órdenes explícitas de reproducir o reiniciar prevalecen sobre una restauración pendiente. F8 y los comandos inmediatos del mando conservan su corte instantáneo. Una imagen de fondo ausente o dañada deja el fondo sencillo con la reproducción pausada.

`scripts/build.ps1 -Smoke` terminó con código 0: **60 núcleo + 60 mando + 76 escritorio + 65 reproductor = 261 comprobaciones**, sin errores ni advertencias. Los ensayos de fondos comprueban píxeles reales de negro/imagen/fallback, audio nativo, posición pausada, cambios rápidos, restauración y órdenes de transporte durante una transición. Las pruebas de escritorio pulsan los botones reales, eligen una miniatura en el diálogo y verifican el guardado y la retirada de una imagen sin borrar su archivo. Continúan pasando las pruebas de paneles estrechos, HDMI, Biblia y mando. `mobile-smoke.cjs` también pasó. Evidencia: `.tools/backdrops-final.log`.

Se publicó y abrió 0.14.0 conservando los últimos datos del usuario: cuatro elementos en el orden y 619 contenidos. En la consola normal se proyectó Bienvenidos, se activó Fondo negro y se comprobó el monitor totalmente negro con su botón activo; una segunda pulsación restauró el contenido. Se abrió Fondo iglesia y se verificó la lista vacía con Agregar imágenes, Sin imagen y Cerrar. Quedó abierta para que el usuario agregue sus imágenes; no se incorporaron imágenes de prueba a sus datos.

### Reproductores y desvanecimiento de audio — versión 0.13.0

Se rediseñaron los transportes de previa y salida con controles circulares, barra de avance completa, tiempo transcurrido y duración separados, saltos de diez segundos y reinicio. La salida añade silencio con recuperación del último volumen y repetición. La barra conserva el punto elegido durante el arrastre y los clics prolongados, incluso cuando WPF marca el evento como atendido. La altura mínima de la previa pasó a 340 píxeles para conservar al menos 80 píxeles de imagen con el nuevo transporte.

El motor conserva un solo reproductor de salida: baja el volumen durante 180 ms antes de sustituir contenido y lo sube durante 350 ms cuando el reproductor nativo confirma el inicio. La disolución visual sigue durando 400 ms. Cambiar de volumen modifica el destino del desvanecimiento; los cambios rápidos conservan la última petición. Pausa, Negro, Fondo y cierre cancelan las acciones pendientes. La previa mantiene la pista de audio desactivada. El estado de pausa refleja la intención de reproducción durante la carga y permite volver a reproducir después del final.

La regresión inicial falló porque el contenido saliente se reemplazaba inmediatamente. Después del cambio, `scripts/build.ps1 -Smoke` terminó con código 0, sin errores ni advertencias: **60 núcleo + 60 mando + 73 escritorio + 46 reproductor = 239 comprobaciones**. Las pruebas muestrean el volumen del reproductor nativo durante la bajada y subida, comprueban cambios de volumen, sustituciones rápidas, interrupción y reanudación, previa silenciosa y cierre con transición pendiente. También verifican arrastre, clic atendido en la barra, pausa conservada, controles independientes, restauración de volumen y ajuste de paneles. `mobile-smoke.cjs` continúa pasando. Evidencia: `.tools/player-full-final.log`.

Se publicó y abrió la distribución autónoma 0.13.0. Se conservó el orden actualizado del usuario (cinco elementos y 617 contenidos en biblioteca). En la consola abierta se observaron los controles nuevos con un video real del orden: previa reproduciéndose, salida pausada y tiempos independientes, sin recortes ni superposición de controles. No se realizó una evaluación auditiva con las pantallas de la iglesia; las comprobaciones del desvanecimiento se hicieron sobre el volumen real del reproductor nativo.

### Orden del culto desde el teléfono — versión 0.12.0

El mando incorpora el orden real, números, títulos y tipos, con marcas de preparado/en vivo y estado Local/HDMI/Negro/Fondo. Un toque envía el identificador del elemento; la PC lo busca nuevamente en el orden antes de proyectar. El servidor rechaza identificadores eliminados o ajenos al orden y conserva autenticación, control de origen y deduplicación. El mando espera la confirmación de la consola y no reenvía automáticamente una acción perdida. Se mantienen los accesos personalizados a la biblioteca.

Las pruebas verifican HTTP autenticado → dispatcher de WPF → reproducción MKV local, estado, pausa y siguiente. La conexión prioriza direcciones con puerta de enlace y permite actualizar la red; no ofrece QR de bucle local ni dirección automática sin red. Una regresión adicional comprueba que actualizar la red durante activación/desactivación no duplica operaciones y que el QR se genera y se elimina correctamente. Las comprobaciones de un teléfono físico por Wi-Fi y de HDMI físico siguen pendientes; no se modificó el firewall ni el router.

### Panel de salida compacto — versión 0.11.1

Se reprodujo el recorte de la captura: una distribución guardada con cuatro columnas heredaba mínimos de 390/390/360/360 y situaba el video fuera del área visible de la consola. La regresión falló con límites 1186,135,337,190 en una ventana de 1280×900. Ahora se calculan los mínimos de cada contenedor según sus paneles actuales, también al restaurar o reagrupar. En pantalla admite 220 píxeles de ancho; por debajo de 320 reorganiza título, selección de HDMI, navegación y reproducción. El video conserva 16:9 y los controles secundarios tienen desplazamiento vertical si falta altura. Negro, Fondo y el video quedan fuera del área desplazable.

La prueba dirigida pasó después del cambio. La suite de escritorio completa terminó con código 0 y **61 comprobaciones correctas**, incluyendo restauración de cuatro columnas a 1280 píxeles, salida a 240/280/420/240 píxeles, acceso a todos sus botones/barras, proporción del video y conservación de la sesión. También se comprobó la consola a 1280×680 y 1280×720. No se modificó el motor de video ni se repitieron las suites de núcleo/mando/reproductor en este ajuste visual.

Se publicó y abrió 0.11.1 en una ventana normal, conservando las cuatro columnas del usuario. Se envió el himno 014, se pausaron salida y previa y se estrechó En pantalla mediante su separador hasta unos 240 píxeles. La captura mostró todo el video, título, navegación en dos filas, botones HDMI, reproducción, tiempo, posición, volumen y Repetir dentro del panel. La salida siguió pausada a 00:04 y la previa a 00:09. Quedó abierta en esa distribución compacta.

### Reproducción local sin HDMI — versión 0.11.0

El envío al panel En pantalla ya no depende de que Windows detecte un monitor externo. Doble clic o Proyectar crean un único reproductor de salida dentro del programa, con disolución, pausa, posición, negro, fondo y control remoto. El indicador LOCAL distingue esta reproducción de HDMI. La vista previa permanece independiente y silenciosa.

Activar HDMI coloca ese mismo reproductor en la ventana externa; no lo reconstruye ni reinicia el video. Desactivar HDMI, cerrar esa ventana o desconectar el cable lo devuelve al monitor local, conservando la reproducción. Sin ventana externa, el monitor dibuja el visual WPF vivo; con ventana externa mantiene su reflejo DWM. No se abre ninguna ventana de ensayo automáticamente. La conexión física debe activarse expresamente desde el panel o el selector de pantalla.

La prueba dirigida falló antes del cambio con «Missing HDMI blocked sending the hymn to En pantalla» y pasó después. `scripts/build.ps1 -Smoke` terminó con código 0, sin advertencias ni errores: **60 núcleo + 39 mando + 60 escritorio + 32 reproductor = 191 comprobaciones**. Las nuevas pruebas comprueban reproducción sin HWND de salida, píxeles del video dentro del monitor local, fin de disolución, independencia de la previa, pausa/restauración, y la misma instancia/posición/reproducción al abrir y cerrar una ventana externa explícita de ensayo. Esa última prueba verifica la transferencia entre ventanas, no un HDMI físico.

Se publicó y abrió 0.11.0. En la aplicación normal se buscó 12 y se hizo doble clic sobre «012 Todos juntos reunidos». Se observó el video reproduciéndose dentro de En pantalla, con estado LOCAL y duración 01:21, al mismo tiempo que la previa silenciosa. La salida se pausó a 00:09 y la previa siguió hasta pausarla a 00:13; ambos quedaron visibles, con sus botones Continuar independientes. No apareció una ventana de proyección aparte. Se conservaron los cuatro elementos del orden, 616 contenidos y distribución de paneles.

### Disolución de himnos y videos — versión 0.10.0

Al proyectar un video desde el orden, la secuencia o la biblioteca se conserva una imagen del contenido saliente hasta recibir el primer fotograma nuevo; después esa imagen se desvanece durante 400 ms. El video entrante se reproduce durante la mezcla. El botón Proyectar usa la misma transición. Se añadió doble clic a las filas de biblioteca, ignorando su espacio vacío. Negro, Fondo, un nuevo contenido y el cierre cancelan la transición; una animación anterior no puede borrar la nueva. La transición es visual: no mantiene dos videos ni mezcla dos pistas de audio.

La salida entrega los fotogramas decodificados por VLC a un WriteableBitmap de WPF; la previa conserva su VideoView nativo. Esto permite mezclar los píxeles dentro de la misma ventana que refleja DWM. El puente sincroniza el búfer nativo y su liberación, alinea planos/paso de fila a 32 bytes y limita a una entrega pendiente al hilo gráfico, descartando fotogramas atrasados. Conserva la relación de aspecto y limita la composición de salida a 1920×1080. Referencia técnica: [callbacks de video de LibVLCSharp](https://docs.videolan.me/libvlcsharp/api/LibVLCSharp.Shared.MediaPlayer.html).

`scripts/build.ps1 -Smoke` terminó con código 0, sin advertencias ni errores: **60 núcleo + 39 mando + 58 escritorio + 32 reproductor = 189 comprobaciones**. La regresión del doble clic falló antes de implementar la disolución. Las nuevas pruebas verifican mezcla de píxeles rojo/azul en la salida, finalización, espera de imagen del MKV, cambios consecutivos y negro durante animación/carga. Las pruebas previas cubren reproducción, pausa, repetición, posición, DWM, paneles y salida sin HDMI. La nueva prueba de biblioteca necesitó activar su pestaña para generar la fila visible antes de simular el doble clic.

En un arnés aislado, sin tocar el catálogo del usuario y con volumen cero, el archivo local «012 Todos juntos reunidos.mkv» completó la transición y presentó **450 fotogramas en 15 segundos**, imagen 1902×1080, reproducción activa y monitor DWM conectado, sin errores. El proceso consumió 5,05 segundos de CPU en ese intervalo en esta PC de 20 procesadores lógicos. No es una garantía de rendimiento para todos los videos o equipos. La prueba física HDMI sigue pendiente.

Se publicó la distribución autónoma 0.10.0 y se abrió maximizada con la distribución personalizada conservada, cuatro elementos del orden, 616 contenidos y Bienvenidos en previa. La salida quedó cerrada. La comprobación visual de la consola confirma la apertura y conservación del espacio de trabajo; la mezcla se verificó mediante los píxeles del reproductor y las pruebas nativas descritas arriba.

### Control de salida externa — versión 0.9.0

Se eliminó la apertura automática de ensayo en el monitor de la consola. La selección excluye el monitor donde está la ventana de control, respeta una salida externa guardada y admite que la pantalla principal de Windows sea la de la iglesia. En pantalla incorpora Pantalla… y Activar/Desactivar salida. La salida externa es completa, sin bordes ni entrada propia en la barra de tareas, y no solicita el foco al abrirse. Al cerrar, el monitor DWM se desconecta y desaparece el título en vivo. Al activar se recupera el último contenido enviado, sin proyectar el preparado; los videos quedan pausados.

La prueba de regresión falló antes del cambio porque Proyectar abría una ventana en el único monitor. Después, `scripts/build.ps1 -Smoke` terminó con código 0, sin errores ni advertencias: **60 núcleo + 39 mando + 57 escritorio + 24 reproductor = 180 comprobaciones**. Se verificaron selección con monitores sintéticos (incluida consola secundaria), salida guardada desconectada, activación sin HDMI, cierre desde el botón, conservación de la sesión y desconexión del monitor real. Los ensayos nativos que necesitan una salida en esta PC la abren explícitamente mediante el arnés de pruebas; esa opción ya no está en el diálogo del usuario.

Windows detecta solamente DISPLAY1, principal, 1920×1080. La proyección física HDMI en modo extendido sigue pendiente; los escenarios de selección con varias pantallas son pruebas sintéticas.

Se publicó y abrió 0.9.0 conservando la distribución personalizada de paneles. En la interfaz se pulsaron Proyectar y Activar salida: permaneció una sola consola, con «Sin salida» y el aviso de pantalla externa ausente. El selector mostró «Sin pantalla externa disponible» y Abrir salida deshabilitado, sin opción de ensayo. Se cerró el diálogo y quedó la consola maximizada con Bienvenidos preparado, los cuatro elementos del orden y los 616 contenidos.

### Ajuste continuo de paneles — versión 0.8.1

Los separadores actualizan las dimensiones de los paneles durante cada movimiento del ratón, en horizontal y vertical. El contenido WPF y los monitores nativos reciben sus dimensiones reales en el mismo ajuste. Se conservan los tamaños mínimos, el guardado de proporciones y la cancelación del arrastre. La extensión gestiona los eventos del separador antes de los manejadores de AvalonDock que normalmente muestran una guía hasta soltar el ratón; no modifica la dependencia.

Se añadieron dos pruebas: cambio visible antes de soltar, conservación de la sesión y cancelación; y movimientos verticales sucesivos, límite mínimo y persistencia del tamaño confirmado. Pasaron **60 pruebas del núcleo, 39 del mando y 54 de escritorio**, con compilación sin advertencias ni errores. El ensayo del reproductor falló dos veces en la comprobación de bucle basada en una espera fija de 3,4 segundos. Se sustituyó esa comprobación por la observación del fin real del video y un segundo evento Playing, con límite de 10 segundos. Sin cambios en el reproductor, pasó sus **24 comprobaciones**, observando un final y dos inicios: **177 verificaciones correctas entre las ejecuciones finales**.

Se publicó 0.8.1 y se recuperó la distribución personalizada del usuario (biblioteca, orden, previa y salida en columnas, secuencia debajo). Se comprobó con el ratón el aumento de ancho de la previa mediante su separador. La aplicación quedó abierta y maximizada, con los cuatro elementos del orden y 616 contenidos, sin salida activa.

### Dos monitores y paneles acoplables — versión 0.8

Vista previa y En pantalla son monitores independientes, a izquierda y derecha. En pantalla muestra una miniatura DWM de la ventana real de proyección, incluidos sus hijos nativos de video; no crea otro reproductor ni otra pista de audio. Al separar el monitor en una ventana, se vuelve a enlazar al HWND superior correcto, incluso cuando AvalonDock aloja el contenido en un HWND intermedio. Se libera la miniatura al cerrar la salida, ocultar su pestaña o descargar el control.

AvalonDock 5.0.1 permite mover, redimensionar, agrupar y separar los cinco paneles. El menú Espacio de trabajo ofrece activación, guardado y restablecimiento. `paneles.xml` se guarda aparte de `workspace.json`, con sustitución atómica; la restauración conserva las mismas instancias de controles. Se validan los cinco identificadores y se recuperan posiciones flotantes fuera del escritorio virtual. Se incluyen las licencias de las cuatro dependencias nuevas.

`scripts/build.ps1 -Smoke` terminó con código 0, sin advertencias ni errores: **60 núcleo + 39 mando + 52 escritorio + 24 reproductor = 175 comprobaciones**. Las cinco pruebas añadidas verifican ambos monitores, el enlace y cierre de la salida, flotación/acoplamiento de todos los paneles, agrupación y persistencia sin modificar la sesión, rechazo de distribuciones incompletas y recuperación de ventanas flotantes fuera de pantalla. Las pruebas de geometría siguen cubriendo 1280×680 y 1280×720, las tres fuentes y sus controles.

En una instancia aislada con copia de los datos se reprodujo el himno 012 en previa y salida de ensayo. Se observó el video real dentro del monitor En pantalla; al pausarlo a 00:26, la previa siguió avanzando. Se arrastró la cabecera En pantalla hasta separarla en una ventana flotante: siguió mostrando la misma imagen pausada. La copia de prueba se cerró sin sustituir los datos del usuario. La Biblia local mantiene su SHA-256 y sus 31.102 versículos. La prueba de HDMI y teléfono físico continúa pendiente.

Se publicó y abrió 0.8.0 con los datos normales. Se comprobaron visualmente ambos marcos alineados, las fuentes a la derecha y el orden y secuencia debajo. Quedó abierta con Bienvenidos en previa, sin salida ni reproducción activas. Se conservan los cuatro elementos del orden, 616 contenidos y seis botones del mando.

### Composición de la consola — versión 0.7

Se rehízo la estructura con una barra superior integrada, filas compactas en el orden, una vista previa central 16:9 y controles de reproducción y salida agrupados. El marco ajusta las dimensiones reales del reproductor nativo, sin transformaciones visuales sobre su ventana. El botón de proyectar queda junto al título del contenido.

La tira inferior muestra el orden real y sincroniza su selección: un clic prepara y doble clic proyecta. Texto y Biblia muestran el contenido reducido; las imágenes se decodifican de forma asíncrona, liberando el archivo y descartando cargas de elementos reciclados. Video y audio usan portadas con título, sin reproductores adicionales.

`scripts/build.ps1 -Smoke` terminó con código 0: 60 núcleo, 39 mando, 46 escritorio y 24 reproductor. Después de añadir la comprobación de imágenes, el ensayo final de escritorio pasó sus 47 pruebas: **170 comprobaciones en total**. Una ejecución intermedia falló en el foco de Ctrl+1/2/3; la repetición sin cambios pasó. No se determinó la causa de ese fallo transitorio. Las pruebas nuevas cubren formato 16:9 a 1480×900 y 1280×680, clics y reordenación en la tira, carga de imágenes y archivos inválidos. Compilación y publicación Windows x64 sin errores ni advertencias.

En el ejecutable publicado se comprobó la nueva composición, la selección de Juan 3:16 desde su miniatura y la reproducción del MKV 012 dentro del marco. Se dejó pausado a 00:23, con la búsqueda vacía, los 616 contenidos visibles y la salida cerrada. Permanecen los cuatro elementos del orden y el SHA-256 de la Biblia local. Esta revisión no resuelve la demora intermitente observada al iniciar algunos MKV ni sustituye la prueba pendiente con las pantallas físicas.

### Consola audiovisual — versión 0.6

La segunda referencia visual del usuario reemplaza la dirección carbón/lima: gris oscuro con matiz violeta, acciones moradas y estados en verde menta. El orden queda a la izquierda, la vista previa y los controles de salida en el centro y las fuentes a la derecha. Se conservan las cápsulas redondeadas, la tipografía incluida, las animaciones breves y los menús superiores. El indicador superior se enlaza al estado real de la salida y distingue SIN SALIDA, ENSAYO, ACTIVA, NEGRO y FONDO.

Se adaptó el ensayo de distribución para comprobar la nueva posición central de la vista previa y el ajuste de los paneles laterales. Antes del cambio falló; después pasó, incluidos el encogimiento a 1280×680/720, los controles multimedia, los clics y la accesibilidad de los contenidos de las tres pestañas. `scripts/build.ps1 -Smoke` terminó con código 0: **60 núcleo + 39 mando + 44 escritorio + 24 reproductor = 167 comprobaciones**. Compilación sin errores ni advertencias y publicación Windows x64 completada.

Se observó el ejecutable publicado con la nueva distribución, los botones y las selecciones en violeta y el estado SIN SALIDA. La búsqueda de Juan 3:16 funciona en el panel derecho con el título y el texto legibles. El programa queda abierto, con salida cerrada. No se añadieron elementos al orden ni a la biblioteca durante esta revisión.

### Diseño de referencia — versión 0.5

Se estudió el video local facilitado por el usuario, correspondiente al pin `141300507053011816`, a lo largo de sus 46 segundos. La consola adopta superficies carbón con matiz verdoso, acento lima, pequeños iconos pastel y radios de 10–18 px. La navegación permanece arriba, sin barra lateral de navegación. El orden conserva su panel de trabajo y el botón Agregar al pie.

Poppins se incluye en cuatro pesos con licencia OFL para funcionar sin instalación ni internet. Es una aproximación visual: la fuente exacta del video no está identificada. El cambio de sección usa entrada de 180 ms y el hover de los botones 130 ms. Se respeta `SystemParameters.ClientAreaAnimation`; los valores finales no dependen de terminar una animación. El reproductor nativo y la salida no reciben transformaciones ni animaciones.

Se ejecutó `scripts/build.ps1 -Smoke` y, tras corregir la herencia del color de las pestañas, se repitió el ensayo de escritorio. Resultado: **60 núcleo + 39 mando + 44 escritorio + 24 reproductor = 167 comprobaciones correctas**. Las cuatro nuevas verificaciones cubren resolución de los pesos de fuente desde el paquete, cambios rápidos de sección sin alterar la salida, contraste del contenido de Biblia y comandos/enlace del deslizador. Continúan pasando las comprobaciones de tamaño a 1280×680 y 1280×720.

Se publicó Windows x64 y se verificó visualmente el ejecutable: consulta de Juan 3:16 con contraste legible, pestañas redondeadas, biblioteca completa y reproducción del MKV 012 en el minirreproductor. Se dejó abierto con el video pausado a 00:06, búsqueda vacía y salida cerrada. Se conservan los 4 elementos del orden y los 616 contenidos; el SHA-256 de la Biblia local permanece igual.

### Orden del culto y minirreproductor — versión 0.4

El orden incluye **+ Agregar** al pie: biblioteca/himnario, Biblia y texto abren la sección correspondiente; archivos permite seleccionar multimedia y añadirla directamente. Un clic prepara, incluido volver a una fila ya seleccionada después de consultar otra fuente; doble clic proyecta la fila pulsada e inicia video/audio. El espacio vacío no proyecta. El arrastre comienza sólo desde una fila y se distingue del clic.

La vista previa conserva reproducción silenciosa con pausa, reinicio, tiempo/duración y barra de avance independiente de la salida. Los controles aparecen sólo para video/audio. Se mantuvo la selección de salida configurada y la ventana de ensayo cuando sólo está disponible el monitor principal.

Se ejecutó `scripts/build.ps1 -Smoke` con código 0: **60 núcleo + 39 mando + 40 escritorio + 24 reproductor = 163 comprobaciones**. Cuatro pruebas nuevas cubren los clics, el menú y la independencia de reproducción. Las comprobaciones de tamaño incluyen Agregar y los controles del minirreproductor a 1280×680 y 1280×720. Compilación sin advertencias ni errores.

La prueba manual usó una copia de datos en `.tools/order-qa-v04`: abrir +, buscar el himno 12, reproducir su MKV en la vista previa, añadirlo al orden y proyectarlo con doble clic. Un clic en «Momento de oración» cambió la vista previa mientras el himno siguió en salida. En esta prueba el MKV inició sin el bloqueo prolongado observado anteriormente; no se modificó el motor de reproducción ni se considera resuelto aquel problema intermitente. La copia de prueba se cerró sin sustituir los datos del usuario.

### Comprobaciones anteriores

Se ejecutó `scripts/build.ps1 -Smoke -Publish`: salida 0, compilación Release sin errores ni advertencias, publicación con runtime .NET y LibVLC incluidos.

| Componente | Resultado |
|---|---|
| Núcleo: sesión, Biblia, multimedia y recuperación de archivos | 60 pruebas correctas |
| Servidor del mando: HTTP, autenticación, validación y deduplicación | 39 pruebas correctas |
| Integración nativa WPF: orden, Biblia, salida, mando, recuperación y diseño | 36 comprobaciones correctas |
| Reproductor nativo: texto, imagen, MKV, audio, negro y pausa | 24 comprobaciones correctas |
| Cliente móvil: `node tests/Culto.Remote.Tests/mobile-smoke.cjs` | PASS |

Los dos procesos de ensayo nativo terminaron con código 0. Total en la versión 0.3: 159 pruebas/comprobaciones, más el ensayo JavaScript de la primera entrega (su código no cambió). El ensayo JavaScript usa un DOM mínimo: no sustituye una comprobación visual en navegador o teléfono.

En la versión anterior se ajustó el desplazamiento vertical del panel de conexión del mando y se comprobó visualmente que las instrucciones completas son accesibles.

## Comodidad de uso — versión 0.3

### Apariencia de escritorio — versión 0.3.1

La consola utiliza negro y gris neutro, bordes discretos y controles menos redondeados. Archivo, Biblioteca y Configuración reúnen las acciones en una barra superior; Configuración abre pantallas y mando móvil, mientras Biblioteca contiene las importaciones, captura y edición. La barra de título principal adopta el fondo oscuro en Windows 11 mediante los atributos nativos de DWM. La vista previa conserva el fondo propio del contenido.

Se repitió `scripts/build.ps1 -Smoke -Publish` con salida 0, sin errores ni advertencias: 60 pruebas del núcleo, 39 del mando, 36 de escritorio y 24 del reproductor. La comprobación de geometría incluye los tres botones superiores a 1280×720 y 1280×680. Se corrigió el ensayo para reconocer los fragmentos de texto de las etiquetas con teclas de acceso al comprobar los clics.

En el ejecutable publicado se verificaron visualmente los tres menús, sus accesos Alt+A/B/C, la apertura y cancelación del diálogo de pantallas y la sección Biblia. Se conservaron los 4 elementos del orden, 616 contenidos de biblioteca y 6 botones del mando. El SHA-256 de la Biblia local no cambió. La aplicación quedó abierta; el reinicio cerró la ventana de ensayo y desactivó el mando de la sesión anterior.

### Organización y navegación incorporadas en 0.3

Refinamiento visual posterior: se retiraron el icono y nombre de la cabecera por petición del usuario. Después se suavizaron los paneles (radio 14), controles y campos (radio 8), con bordes de panel menos marcados y categorías sin recuadro salvo selección o foco. Se ejecutaron nuevamente las 159 comprobaciones con salida 0 y, tras ajustar el espacio interior del campo de texto, se repitieron las 36 de escritorio con salida 0. La publicación final se comprobó visualmente buscando Juan 3:16; conservó sus selectores, resultado y vista previa, sin abrir salida.

La cabecera reúne las acciones del culto en un menú. La importación y edición se agrupan en «Administrar»; las notas se abren bajo demanda. Los controles de salida se sitúan junto a la vista previa y muestran reproducción sólo para video/audio. El orden marca el elemento «EN VIVO», mientras que el panel de salida indica qué sigue y mantiene visibles los estados Negro/Fondo.

La búsqueda numérica de himnos es exacta en Todo/Himnos. Enter prepara el resultado visible, Ctrl+F enfoca la búsqueda y Ctrl+1/2/3 cambia de sección. Las otras categorías conservan búsqueda por título y reconocimiento de números de himno.

La Biblia permite elegir libro, capítulo y versículo o escribir un capítulo completo, incluido un alias con ordinal como «2. Tes 2». Las acciones «Versículo» y «Pasaje (N)» distinguen añadir sólo el seleccionado de añadir todos los versos del rango/capítulo. Buscar y navegar conserva la salida que ya está en vivo.

Se añadieron 16 pruebas del núcleo y 13 comprobaciones de escritorio: coincidencia exacta sin perder las búsquedas por categoría; Enter y foco; atajos e inicialización; controles contextuales y Negro/Fondo; marca y siguiente después de preparar/reordenar; selectores sobre capítulos dispersos y largos; conservación de consultas; separación de un verso y 176 versos; y consultas inválidas. La geometría existente ahora comprueba también los selectores y los controles multimedia a 1280×720 y 1280×680.

La revisión detectó y permitió corregir un indicador Fondo que quedaba oculto con video, la clasificación de referencias con ordinal y una regresión de búsqueda numérica en la categoría Videos. El último ensayo completo pasó con código 0, sin advertencias ni errores.

En una instancia aislada con copia de los datos reales se comprobaron visualmente «Juan 3» (36 versículos), el selector hasta Juan 3:36 y la búsqueda `12` con un único himno preparado. Se revisó el menú Administrar y se corrigió el fondo claro heredado del menú nativo.

La primera preparación del MKV 012 en ese ensayo mostró temporalmente «No responde» y luego se recuperó y reprodujo el video en la vista previa silenciosa. No se estableció la causa de esa demora inicial; las comprobaciones automatizadas con MKV local corto sí terminaron correctamente. La mejora de organización no debe interpretarse como solución verificada de esa demora.

Se ejecutó después `scripts/build.ps1 -Smoke -Publish` con las 159 comprobaciones correctas y código 0. Se abrió el ejecutable publicado 0.3, se comprobó el menú oscuro con foco de teclado y se dejó Juan 3:16 preparado en Biblia, sin salida ni mando activos. Se conservaron los cuatro elementos que el usuario tenía en el orden, 616 contenidos de biblioteca y seis botones del mando. Los 31.102 versículos permanecen sin cambios (SHA-256 idéntico). Antes de actualizar se guardó un respaldo de los dos archivos de datos en `%LOCALAPPDATA%\CultoStudio\Respaldos\antes-v03-20261111-124832`.

## Mejora de diseño y organización — versión 0.2

Se reorganizaron la biblioteca por categorías, el orden numerado, la vista previa y la barra de reproducción. Los paneles se pueden ajustar; los menús y diálogos comparten colores, foco y tipografía. El editor del mando separa la lista de botones de sus propiedades y permite buscar un contenido por el comienzo de su título.

Se añadieron seis comprobaciones de escritorio: búsqueda/categorías/contador y limpieza con foco; numeración después de reordenar; orientación con lista vacía; desplazamiento profundo en un orden de 80 elementos y posterior reordenación/eliminación; restablecimiento del botón de pausa previa; y geometría de la consola a 1280×720 y 1280×680 después de ampliar los paneles laterales, incluyendo una lectura de varias líneas y todas las pestañas.

Las pruebas detectaron dos fallos del diseño inicial: numeración incorrecta al reciclar filas lejanas y una referencia bíblica demasiado ancha. Se corrigieron manteniendo índices absolutos en las filas realizadas y limitando/ajustando el texto al panel. La misma prueba pasó tras los cambios. La vista previa también se hizo flexible para conservar espacio para el resumen en vivo.

Se ejecutó de nuevo `scripts/build.ps1 -Smoke -Publish` completo: código 0, sin errores ni advertencias. Se abrió el ejecutable publicado 0.2 y se verificaron visualmente la categoría Himnos (613 de 616 contenidos) y el arrastre de la barra de desplazamiento hasta los himnos 538–543 y de vuelta al principio. En el ensayo aislado se comprobaron los menús oscuros con teclado y la búsqueda `613` en el selector de contenido del mando.

La actualización conserva 613 videos del himnario, tres textos de biblioteca, tres elementos del orden y seis botones del mando. Se cerró la versión anterior para actualizarla y se dejó abierta la nueva, sin proyección ni mando activos. Una conexión anterior del teléfono necesita volver a vincularse al nuevo QR.

## Aplicación publicada

Se abrió el ejecutable publicado y se comprobaron la consola, la preparación independiente y la proyección de texto en ventana de ensayo. Mediante HTTP autenticado se enviaron comandos al servidor real de esa instancia: Proyectar mostró «Bienvenidos» y Siguiente cambió a «Momento de oración». Se cerró la instancia de ensayo y se dejó abierta la aplicación con los datos normales del usuario, sin proyección ni mando activados.

La revisión independiente detectó y permitió corregir la restauración de video después de recrear una salida en negro, el despacho de botones personalizados de contenido y la salida explícita ante fallo de guardado local. Se añadieron las comprobaciones correspondientes y la revisión posterior no encontró nuevos problemas en ese alcance.

## Himnario de esta PC

Se encontró la instalación portable `Documentos\Himnario Adventista 2022 VIDEOS`, cuyos ejecutables declaran Himnario Adventista 2023, versión 23.01.01.0.

Se importó mediante la interfaz la carpeta `Data\Himnario Videos`: **613 MKV**, 6.490.180.227 bytes. El archivo local `workspace.json` conserva 613 rutas únicas, todas existentes y con número de himno reconocido, además de los tres textos iniciales. No se movieron ni duplicaron los videos originales.

Se comprobó la búsqueda por número (`613`) y por título (`Cantad`), la vista previa de los himnos 001 y 613 y el avance visible del video 613. La vista previa se dejó pausada. No se reprodujeron de principio a fin los 613 archivos.

Durante la primera importación la ventana mostró temporalmente «No responde» y se recuperó sin intervención; los datos quedaron guardados. La enumeración posterior de la carpeta fue rápida. No se determinó la causa exacta de esa demora inicial.

## Biblia local de esta PC

Se importó mediante la interfaz una **Reina-Valera 1960 completa**, convertida desde el archivo local `Documentos\Easy Worshipp\Programa EasyWorship\Biblias\RV1960.ewb`. El original se conserva. El catálogo guardado contiene **66 libros, 1.189 capítulos y 31.102 versículos** y está disponible sin internet.

Se verificaron los conteos y la fidelidad de la conversión respecto a la fuente local, junto con un muestreo de lecturas para identificar la versión. Estas comprobaciones no equivalen a un cotejo editorial completo de la edición. El [informe de importación y procedencia](importacion-biblia-local.md) detalla la fuente, las correcciones y la persistencia.

Con el catálogo real, `BibleCatalog` validó nueve citas, incluidas lecturas del principio y final de la Biblia y de los tres capítulos de 2 Tesalonicenses. También se comprobaron búsqueda sin tildes y creación de elementos preparados con texto, referencia y versión.

Se volvió a cargar `%LOCALAPPDATA%\CultoStudio\biblia.json` y se repitieron las nueve consultas y la búsqueda por frase. Los 31.102 textos y sus coordenadas coinciden con el archivo convertido; los alias de libros quedaron normalizados a nombres canónicos.

En la aplicación se observaron los 31.102 versículos disponibles, los 17 resultados de `2 Tesalonicenses 2:1-17` y la consulta `Apocalipsis 22:21`. Se preparó `Juan 3:16` con el texto y la versión correctos. La salida quedó cerrada y se conservaron los tres elementos del orden, los 616 contenidos de biblioteca y los seis botones del mando.

El corpus permanece en los datos locales, fuera de Git y de la distribución ejecutable. Esta carga modificó datos del usuario y no requirió reconstruir el código del programa.

## Verificaciones pendientes y alcance

- Probar las tres pantallas conectadas al HDMI y el dispositivo de audio real de la iglesia.
- Probar el mando en el teléfono físico y su red Wi-Fi. No se cambiaron firewall ni router.
- Ensayar el orden y cada archivo que se utilizará antes del culto.

Esta versión ofrece capturas estáticas; no incorpora captura continua de otras aplicaciones, transmisión, grabación ni mezcla de cámaras. PowerPoint nativo está disponible desde 0.16 y requiere Microsoft PowerPoint instalado. Desde 0.11, En pantalla reproduce también sin ventana externa. Cuando se activa HDMI, el reflejo DWM requiere que esa ventana permanezca sin minimizar.

### Enlaces del orden en Chrome habitual - corrección del 16 de noviembre de 2026

La navegación reutiliza la ventana seleccionada en el panel YouTube (identidad de ventana, proceso y fecha de inicio). Activa su barra de direcciones mediante accesibilidad de Windows, escribe la dirección completa con ValuePattern y confirma con Enter. No abre un perfil aislado ni necesita control remoto. Conserva extensiones, scripts y portapapeles. Si no hay YouTube abierto, lo abre en Chrome habitual. Una selección ambigua solicita elegir una ventana en el panel. Verifica dirección, tiempo inicial y título de contenido antes de resolver la captura; esto confirma la navegación, no garantiza reproducción ni ausencia de anuncios.

La actualización del título del video reemplaza la fila por una copia del mismo elemento para que WPF vuelva a mostrar el nombre recibido. Antes de corregirlo, el título quedaba guardado pero la fila conservaba el identificador del video. El ensayo detectó ese fallo y la imposibilidad anterior de navegar una ventana sin control remoto.

Verificación: 346 pruebas del núcleo, 66 del mando, ensayo de selección de ventanas sin fallos y ensayo real --youtube-order-links --native-youtube-links sin fallos. Este último usa una ventana de Chrome de prueba ya abierta sin depuración remota; comprueba el mismo HWND/proceso entre dos videos, título cargado, restauración tras minimizar, conservación del portapapeles, ausencia de ventanas adicionales en el navegador de prueba, título visible y persistente del orden, miniatura y captura en Programa. No modifica extensiones del Chrome personal ni verifica los bloqueadores o scripts particulares del usuario. Registros .tools/youtube-fix-core-final.log, youtube-fix-remote-final.log, youtube-fix-sources-final.log y youtube-fix-native-final.log.

### Inicio automático de videos enlazados

Después de confirmar la navegación, Culto Studio espera al reproductor de YouTube. Consulta sus controles mediante accesibilidad de Windows y pulsa Reproducir únicamente si no está reproduciendo. La selección se limita a los botones propios del reproductor y reconoce etiquetas en español e inglés, incluidas las variantes que cambian al activarse la accesibilidad. Espera dos observaciones consecutivas del control Pausa antes de proyectar. La ventana, el perfil, las extensiones y el portapapeles se conservan.

La regresión --youtube-order-links --native-youtube-links --native-youtube-autoplay instala una pausa de prueba hasta recibir una pulsación de usuario en el reproductor y comprueba dos videos, avance real de currentTime y ausencia de pulsaciones adicionales al volver a comprobar un video ya en reproducción. El control remoto solo se usa para instrumentar ese ensayo. La variante --native-youtube-links sin instrumentación también pasó. Registros .tools/youtube-autoplay-final2.log y .tools/youtube-autoplay-normal-chrome.log, ambos con cero fallos. La prueba instrumentada se inicia con el primer reproductor ya cargado para representar la ventana que el usuario tiene abierta. No se probó el script particular del usuario; la etiqueta Pausa por sí sola tampoco garantiza ausencia de espera por red.

### Proyección del enlace sin esperar la reproducción

Se separa la entrada a Programa de la confirmación de reproducción. NavigateAsync comprueba el enlace y la identidad de la ventana, sin volver a consultar oEmbed ni imponer una espera fija de 1,5 segundos. La captura se envía automáticamente a Programa y la activación del reproductor continúa en segundo plano. Un error de reproducción no impide mostrar la ventana. La solicitud explícita tampoco se descarta solo porque haya cambiado la vista previa mientras cargaba; se respetan cancelación, cierre y nuevas solicitudes de proyección.

Para no confundir el reproductor anterior con el nuevo, se guarda la identidad del documento accesible antes de navegar y la reproducción se comprueba cuando ese documento cambia. La búsqueda habitual del botón principal es directa; se conserva la búsqueda general como alternativa.

Regresión: el ensayo anterior falló al exigir Programa en menos de cuatro segundos con controles de reproducción retrasados ocho segundos (.tools/youtube-projection-delay-red.log). La prueba final usa un doble clic WPF real en la fila del orden, entra a Programa en 285 ms y comprueba después reproducción real sin otra pulsación, además de dos videos en la misma ventana y recuperación tras minimizar. Resultado: cero fallos en .tools/youtube-projection-document-final.log. La variante sin control remoto también pasó con cero fallos (.tools/youtube-projection-normal-final.log). El tiempo medido corresponde a la entrada a Programa, no al tiempo de descarga del video en YouTube.

### Continuidad de captura al cambiar videos en la misma ventana

La medición previa de 0,3 segundos correspondía al cambio de estado a Programa, no a la primera imagen del video. Se añadieron mediciones independientes de captura visible y confirmación del reproductor. En una medición de referencia se observaron 1277 ms hasta la captura visible y 2708 ms hasta confirmar reproducción; no se reprodujo la demora de diez segundos indicada por el usuario.

Se reprodujo un reinicio innecesario del motor de captura al cambiar el identificador del elemento del orden aunque la ventana, proceso y opciones fueran los mismos. ProjectionMixer ahora reutiliza la captura activa si coincide la fuente completa excepto el título de la ventana. Los archivos, escenas y demás fuentes mantienen su criterio anterior. La regresión comprueba que cambia el elemento mostrado sin reemplazar el cliente de captura y que cambiar el recorte sí reemplaza la captura. El fallo previo consta en .tools/youtube-capture-reuse-red.log; el caso de reutilización y recorte pasó en .tools/youtube-reuse-verified.log (16 ms para cambiar el elemento ya capturado). Ese ensayo completo conservó un fallo independiente al iniciar el primer video de YouTube desde su página de inicio, por lo que no se presenta como una pasada completa.

Se añade youtube-timing.log en el directorio de datos de la aplicación para identificar la demora durante el uso real. Registra solicitud, navegación, envío a Programa, captura visible y confirmación del reproductor; no registra enlaces ni títulos. Es un registro local limitado a aproximadamente 256 KB. No se afirma haber eliminado los diez segundos particulares del usuario sin medir su reproducción.

La pasada final .tools/youtube-reuse-stable-final.log terminó con cero fallos: título persistente, navegación entre videos en la misma ventana, doble clic a Programa, captura visible, reproducción y reutilización de captura con recorte independiente. Para evitar la carrera de carga de la portada de YouTube, el navegador de prueba sin instrumentación inicia en una página local estable antes de recibir el primer enlace. Se midieron 1706 ms hasta imagen de captura, 3019 ms hasta confirmación del reproductor y 18 ms para cambiar el elemento con la captura ya activa. Estas mediciones de ensayo no sustituyen el registro del caso particular del usuario.

### Recuperación del mando móvil al volver al navegador

El mando conserva la vinculación y la identidad del cliente en localStorage, con alternativa en sessionStorage si el navegador bloquea las escrituras persistentes. Una vinculación rechazada elimina las credenciales; reiniciar o desactivar el servidor sigue requiriendo nuevo QR. Se mantiene la eliminación del token de la dirección visible y no se amplía su validez en el servidor.

Al ocultarse la página o perder la red, se cancelan las peticiones pendientes y se descarta el volumen todavía no enviado. Al volver, restaurar una página desde el historial o recuperar la red, se obtiene estado actual, sin repetir comandos POST. La reanudación comparte una única solicitud de recuperación y conserva un único temporizador de sondeo. Las respuestas interrumpidas no pueden actualizar la interfaz. Una acción cuya respuesta se perdió conserva el aviso de confirmación pendiente.

Pruebas: mobile-smoke.cjs reproduce cierre de pestaña, peticiones suspendidas, recuperación, ausencia de repetición de comandos/volumen, revocación y almacenamiento bloqueado o parcialmente disponible. La regresión falló antes del cambio porque no persistía la vinculación; otra regresión detectó y corrigió un token antiguo legible cuando fallan nuevas escrituras persistentes. browser/reconnect.cjs usa Chromium con perfil móvil Android y WebKit con perfil iPhone contra un servidor HTTP propio: diez comprobaciones aprobadas de reapertura, suspensión, recuperación de red, Atrás y revocación. Son pruebas de motores de navegador con eventos de ciclo de vida simulados, no teléfonos físicos ni garantía de conexión continua con la pantalla bloqueada. Se conservan las 66 pruebas del servidor y pasaron las cuatro pruebas reales del volumen. Registros .tools/mobile-reconnect-browser.log y .tools/mobile-reconnect-volume.log.

El ensayo de escenas detectó botones no cuadrados a 320 px (89,328125 × 118). Se ejecutó de nuevo usando exactamente el HTML de HEAD, sin estas modificaciones, y falló de la misma forma; es una limitación previa del diseño, ajena a la recuperación de conexión. Registros .tools/mobile-reconnect-scenes.log y .tools/mobile-scenes-baseline.log. No se modificó la apariencia en esta corrección.

### Stream Deck físico mediante teclas globales

Se añade Configuración → Stream Deck con activación explícita persistente, desactivada inicialmente, y ayuda con el mapa F13–F24. Las teclas se reciben mediante RegisterHotKey/MOD_NOREPEAT; funcionan sin activar el mando móvil y sin depender de la ventana de primer plano. Proyectar, anterior, siguiente, logo, negro, pausa, reinicio, volumen ±5, volver al contenido y escenas YouTube/imagen reutilizan las acciones existentes. Si una tecla está ocupada, se informa de la tecla y se liberan las registradas parcialmente; desactivar/cerrar libera todo el conjunto. El dispositivo se configura con las acciones Hotkey de Elgato, sin plugin dedicado ni actualización de sus iconos según Programa.

La prueba --stream-deck falló antes por ausencia del puente. Comprueba las doce asignaciones, rechazo de mensajes de tecla/modificador incorrectos, ausencia de acciones después de desactivar, conflictos y reversión de registros, persistencia del ajuste y proyección real. Verifica volumen con una pulsación F20 inyectada al sistema operativo, además del encaminamiento de WM_HOTKEY. Una regresión adicional reprodujo que la escena imagen robaba el foco: ahora el contexto síncrono de Stream Deck transmite la opción de no activar la consola a las rutas de proyección existentes y lo restaura en finally. La prueba exige que se proyecte la imagen mientras otra ventana propia conserva el foco.

Resultados: cero fallos en .tools/stream-deck-final.log y .tools/stream-deck-presenter.log; compilación sin advertencias ni errores; 346 pruebas Core y 66 Remote aprobadas, y mobile-smoke.cjs aprobado. No se probó con una unidad física de Elgato conectada; se verificó el receptor real de teclas de Windows y las acciones de Culto Studio. Configuración del dispositivo documentada en docs/stream-deck.md usando la acción Hotkey oficial de Elgato.

### Plugin nativo Culto Studio para Elgato Stream Deck

La integración principal pasa a ser un plugin del SDK oficial @elgato/streamdeck 3.0.4, para Windows y Elgato Stream Deck 7.1 o posterior con Node24 integrado. La alternativa F13–F24 queda separada. El menú permite activar Integración nativa con Elgato e instalar el archivo incluido StreamDeck/com.cultostudio.control.streamDeckPlugin. No se importan ni reemplazan perfiles del usuario.

El puente de la aplicación escucha únicamente en loopback con puerto asignado, autenticación bearer y credenciales nuevas por activación; publica de forma atómica streamdeck-connection.json en el directorio de datos. Un archivo abierto en exclusiva impide que otra instancia reemplace sus credenciales. Desactivar/cerrar elimina el descriptor y detiene el servidor. Inicio, cambios de configuración y cierre se serializan. El plugin solo admite descriptor con esquema1, dirección numérica http://127.0.0.1:puerto, token64hex y PID válido. Los tokens no se incluyen en los ajustes ni registros del plugin.

El plugin ofrece doce acciones propias, iconos distintos, títulos/colores desde estado confirmado, escenas y elementos del orden por identificador estable, estado sin conexión y recuperación automática. El inspector lista el contenido actual, preserva el desplegable si no cambia y renderiza texto sin HTML. Pulsaciones simultáneas del mismo botón se descartan; una respuesta perdida nunca se reenvía. Los controles de reproducción no disponibles se indican como tales, incluido Desde YouTube. Para volumen se añadió volume-step: el servidor aplica el incremento al volumen actual bajo la serialización existente, conserva deduplicación por requestId y rechaza valores ausentes/no finitos/fuera de -100..100. La acción volume absoluta conserva su comportamiento.

Verificación final: compilación Release sin advertencias ni errores; 346 pruebas Core y 76 Remote; seis pruebas Node del plugin; validación y empaquetado oficial de Elgato aprobados. El instalador contiene23archivos y licencias de sus dependencias. tests/StreamDeck.Native/plugin-integration.cjs ejecuta el bundle real a través de un servidor WebSocket que reproduce el protocolo Elgato: registro, estado/iconos, comandos únicos, selección estable, volumen opuesto rápido, respuesta perdida y rotación/reconexión. plugin-desktop.cjs conecta el plugin real con el puente real de una consola WPF aislada y comprueba Proyectar, Siguiente, Negro, Volumen y eliminación de credenciales al cerrar. inspector-browser.cjs comprueba el inspector en Chromium, selección persistida, texto seguro y conservación de opciones. Las suites --stream-deck-native y --stream-deck verifican autenticación, aislamiento, exclusión de propietarios, carreras de activación/cierre, controles reales y foco de otra ventana. Se reprodujeron fallos antes de implementar el puente y antes de corregir el volumen concurrente.

No se comprobó una unidad física conectada ni la aplicación Elgato instalada en esta máquina (solo se encontraron sus datos antiguos). No se publica el plugin en Marketplace. El operador debe instalar el paquete en Elgato y asignar sus botones. Evidencias .tools/stream-deck-package-final.log, stream-deck-native-complete.log, stream-deck-volume-native-final.log, stream-deck-plugin-integration.log, stream-deck-real-desktop.log e inspector-browser.log. Documentación de uso en docs/stream-deck.md. Los cambios pendientes del mando móvil se conservan.

### Instalación local del plugin en Elgato

Se instaló Stream Deck 7.6.1.23033 desde el MSI oficial de Elgato, con firma Authenticode válida de Corsair, y el plugin com.cultostudio.control 1.0.0.0 en la carpeta de plugins del usuario. La CLI oficial lo enumera y el registro de Stream Deck confirma «[com.cultostudio.control] Plugin connected». Elgato descargó su runtime Node.js 24. No se asignaron botones ni se comprobó el dispositivo físico. La aplicación migró los archivos de perfiles antiguos al iniciarse; no se editaron manualmente.

### Instalador EXE de Windows

Se generó CultoStudio-0.42.0.0-Windows-x64-Setup.exe (436660830 bytes) con Inno Setup 6.7.4 y una publicación self-contained limpia. SHA-256: 1101eb328fc3802bb1217c07562c95e7c3dace8394cb7b536f562815bb9d8300. Incluye .NET, CEF, VLC, Move y el paquete de Stream Deck; excluye el perfil del usuario y el contenido multimedia del ZIP completo. El asistente es en español, por usuario, con acceso en Inicio, Escritorio opcional, actualización y desinstalación registrada en Windows. Conserva el directorio de datos separado. El ejecutable no tiene firma digital de editor.

La compilación y publicación terminaron correctamente; pasaron 346 pruebas Core y 76 Remote. La prueba real tests/installer-smoke.ps1 instaló el EXE en una carpeta temporal, comprobó archivos y acceso directo, reinstaló sobre la misma carpeta y desinstaló. Las tres comprobaciones pasaron, conservando un archivo ajeno al paquete y sin cambiar el hash del workspace real del usuario. La primera pasada detectó que ocultar la página de grupo hacía que Inno Setup ignorase /GROUP; se habilitó esa página y se repitió la prueba con el EXE final. Evidencias: .tools/installer-publish.log, .tools/installer-package-final.log y .tools/installer-smoke-final.log. No se ha probado el instalador en otro equipo sin dependencias previas.

### Actualizaciones por GitHub Releases (0.43.0)

Cliente incorporado con canal público thebuuba/Cultos y configuración compartida entre ensamblado y empaquetador. Consulta al abrir no modal, acción manual, preferencia persistente, comparación numérica de versiones, descarga con progreso/cancelación, límite de tamaño y verificación SHA-256 antes de ofrecer la instalación. El cierre conserva el guardado normal y no abre el instalador si falla el guardado. Detener una proyección para instalar exige confirmación explícita. No se añaden dependencias de terceros.

Compilación sin errores ni advertencias, 362 pruebas Core y 76 Remote aprobadas. Las nuevas pruebas cubren versiones iguales/anteriores, URLs ajenas al canal, datos malformados, 404, alteración del contenido con el mismo tamaño, cancelación y reutilización verificada. El ensayo WPF --updates --stream-deck-native terminó con cero fallos: aviso sin diálogo ni cambio de proyección, preferencia persistente, errores automáticos silenciosos, bloqueo si falla el guardado y regresiones del puente nativo. El EXE 0.43.0.0 pasó instalación, actualización y desinstalación en carpeta temporal conservando archivos ajenos y el workspace real.

Publicada https://github.com/thebuuba/Cultos/releases/tag/v0.43.0.0, estable y no borrador, con EXE (436676904 bytes), checksum y update.json. El digest SHA-256 calculado por GitHub coincide con el local: 1f84fa18445c577590da41d7f1df23b1a2337c05faf20ba09aff6f3a01d9d5f2. Una sonda anónima con el cliente real detectó la 0.43.0.0 desde 0.42.0.0, no ofreció reinstalar la misma versión y confirmó el tamaño HTTP del instalador público. No se ejecutó un instalador descargado desde internet durante esa sonda; su instalación se validó con el mismo EXE local, cuyo hash coincide con el publicado. Evidencias: .tools/updates-publish.log, updates-ui-final.log, updates-installer-smoke.log, updates-github-publish.log y updates-live-channel.log. Los recursos de versión de Inno incluyen relleno; el publicador recorta ese relleno antes de validar ProductVersion. El canal JSON se genera como UTF-8 sin BOM.

Las versiones anteriores a 0.43.0 necesitan una instalación manual inicial. Los nuevos avisos requieren abrir el programa o buscar manualmente y publicar cada versión nueva como release estable; un commit solo no distribuye actualizaciones. El instalador sigue sin firma digital de editor. La ejecución en un equipo limpio distinto y la sustitución real de un proceso instalado desde el diálogo de actualización no se probaron en este ensayo.

### Quitar por completo el video conservado detrás de otra escena (0.43.1 local)

Se añade Quitar video por completo debajo de Salidas, visible cuando existe reproducción de fondo, con el título de la fuente. Detiene y libera el reproductor conservado, sus fundidos de audio y colas, sin reemplazar la escena visual. Cancela la continuidad de la lista de videos y los indicadores de conservación de audio. Volver al video ya no recupera la fuente retirada; seleccionar de nuevo el archivo crea un reproductor nuevo desde el comienzo. Durante una transición, se completa el relevo visual y se retira el video de fondo sin que reaparezca al terminar el fundido. La acción equivalente para un archivo solo de audio indica Detener audio por completo.

La regresión inicial falló por ausencia del control. El ensayo final --split-controls pasó con cero fallos, incluyendo ubicación real debajo de Salidas, parada sin cambiar la escena, reproducción nueva desde cero, parada durante fundido y controles anteriores de conservación/retorno. El clip corto del ensayo se mantiene en bucle para evitar que termine antes de comprobar la conservación; un ensayo sin ese ajuste detectó EOF legítimo antes de la pulsación, no un fallo de parada. Build sin errores ni advertencias; 362 pruebas Core y 76 Remote aprobadas al publicar la copia local. Evidencias .tools/stop-background-red.log, stop-background-verified.log y stop-background-publish.log.

Se actualizó artifacts/CultoStudio desde una publicación limpia 0.43.1.0 cuando el programa ya estaba cerrado, con respaldo de sus binarios previos en .tools/stop-background-installed-backup-6b4cb6bea270433ca6c14198981b87e0. Se comprobaron hashes de exe, Desktop, Core y Remote y se abrió la copia actualizada, con ventana principal verificada. Esta revisión es local; la release pública de GitHub sigue siendo 0.43.0.0.

### Agarre y arrastre de la barra del reproductor (0.43.2 local)

Los reproductores principal y flotante mantienen la captura al perder el foco del teclado mientras el mouse continúa capturado. Los clics sobre la pista, que capturan el Slider en lugar del Thumb, ahora siguen el movimiento horizontal incluso fuera de sus límites verticales, con límites al inicio y al final. El cálculo usa ValueFromDistance desde un extremo, evitando depender de la posición anterior del Thumb antes del siguiente layout. El Thumb tiene una zona transparente de agarre de 24×24 conservando la bolita visual de 12×12. Se evita un segundo seek al recibir DragCompleted después de un MouseUp ya aplicado.

La regresión inicial falló en ambos reproductores al perder el estado de arrastre por un cambio de foco. El ensayo final --player terminó con cero fallos: captura fuera de la pista, límites, liberación, conservación ante actualizaciones del reproductor, hit test ampliado, búsqueda con pausa, controles, volumen y composición compacta. Una pasada intermedia detectó el cálculo dependiente del layout en el flotante; se corrigió antes de aplicar el cambio. Se usaron eventos WPF y coordenadas de prueba sobre controles reales, no un movimiento físico del cursor en otro programa. Evidencias .tools/seek-grip-red.log, seek-grip-final.log y seek-grip-publish.log.

Se publicaron y aplicaron los binarios locales 0.43.2.0 con Culto Studio cerrado; hashes de todos los binarios copiados comprobados. Respaldo .tools/seek-grip-installed-backup-cf766e73c62340d48f3ff945eb3867dc. Se abrió el programa actualizado y se verificó su ventana principal. No se publicó esta revisión en GitHub Releases.

### Primer video al abrir el programa (0.43.3 local)

La vista previa inicializaba VLC en el hilo de entrada al seleccionar el primer video. Se reprodujo un bloqueo de casi 14 segundos durante PrepareCue, antes de recibir la orden de proyección. Ahora esa inicialización se ejecuta en segundo plano y conserva solamente la presentación vigente. Pasar a salida cancela también una vista previa pendiente. La pausa durante la preparación se conserva y cerrar la vista libera el motor cuando termina de inicializarse.

La prueba de regresión con un motor retrasado falló antes de la corrección y pasó después. El ensayo WPF --cold-play selecciona una fila real de Medios y envía un único evento de doble clic. Verifica video en movimiento, interfaz disponible y descarte de solicitudes reemplazadas. También pasó --player y las 438 pruebas Core y Remote. Se utilizaron eventos WPF sobre controles reales. Las pruebas adicionales sobre el cambio inmediato de volumen durante un fundido y la restauración de video después del logo presentaron resultados intermitentes. Ambas pasaron en una comparación con el código anterior y en ejecuciones instrumentadas del código corregido. Evidencias en .tools/first-video-red.log, first-video-final.log, first-video-player-diagnostic.log, first-video-player-baseline.log, first-video-audio-baseline.log y first-video-audio-diagnostic.log.

Se actualizó artifacts/CultoStudio a 0.43.3 con el programa cerrado y se verificaron los nueve archivos copiados mediante SHA-256. Respaldo en .tools/first-video-installed-backup-cb2d98b8b0994f0a9413c80131847579. La revisión se distribuye en esta copia local.

Verificación final de 0.44.4: se repitió --capture-local usando el MoveHost de la distribución publicada. Aprobó las 37 comprobaciones, con captura de 1920 × 1080 y 30,0 actualizaciones por segundo. Registro: .tools/capture-1080-release-local.txt.

### Controles HDMI y distribución compacta (0.44.27-lima local)

El monitor de Programa usa el mismo visual WPF de ProjectionSurface cuando está alojado en la ventana HDMI. Así los controles conservan su posición original sobre el video y la miniatura DWM no los tapa. Se mantienen el despliegue de volumen, el comportamiento de ratón/teclado y las rutas nativas de PowerPoint. El selector HDMI queda fuera del desplazamiento de los detalles. Las pestañas miden sus nombres antes de compactarlos; las escenas conservan imágenes/colores personalizados y usan trazos compactos como alternativa predeterminada.

Pasaron `--compact-output`, `--output-controls`, `--tab-text`, `--player`, `--logo-startup`, `--scene-config` y `--workspace-layouts`. La prueba de salida externa conserva el reproductor y la posición, verifica controles dentro del video, pausa/reanudación y volumen, y confirma que cerrar la salida mantiene la reproducción local. Captura: `.tools/hdmi-player-controls.png`. Compilación sin advertencias y 448 pruebas Core + 78 Remote aprobadas.

Se ejecutaron también `--split-controls` y `--production-card`. El primero conserva un fallo anterior que espera que Video prefiera el clip activo sobre uno preparado; los cuatro fallos del segundo comprueban estructura antigua de tarjetas, número antiguo de paneles y gestos/menús anteriores de escenas. Se reprodujeron en una copia aislada de HEAD en `.tools/hdmi-baseline`, sin cambiar el código ni los datos de trabajo. La estabilidad de tamaño de monitores al mostrar audio de fondo sí quedó corregida y aprobada en `--split-controls`.

Se publicó localmente `artifacts/CultoStudio-0.44.27` y ambos lanzadores apuntan primero a esa versión. La revisión visual conserva el espacio de trabajo guardado. Windows sólo detectó una pantalla; se verificó la ventana de salida de ensayo, no un cable/pantalla HDMI físicos.

### Restauración visual solicitada (0.44.28-lima local)

Las escenas recuperan exactamente su contenido visual anterior: imágenes a color, botones de 84 × 84 y etiquetas de hasta dos líneas. Se retiró el ocultamiento adaptativo de los nombres de las pestañas; cada sección conserva el icono de 16 px junto a su nombre y el desplazamiento horizontal anterior. Se mantienen la corrección HDMI y el selector de salida visible. Pasaron `--tab-text` (incluida la presencia de cada nombre) y `--scene-config` (incluidas las imágenes personalizadas).
