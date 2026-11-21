# Reloj y temporizador proyectables

Diseño aprobado: hora actual de la computadora, cuenta regresiva con iniciar/pausar/reiniciar, preparar/proyectar/añadir al orden y pantalla completa/superposición. Sin sonido al terminar. No reiniciar la sesión abierta del usuario durante el desarrollo.

## 1. Estado del tiempo y persistencia

Crear `CountdownTimer` con `TimeProvider` y tiempo restante calculado desde una marca monotónica; probar arranque, pausa, continuación, reinicio, expiración y cambios del reloj civil. Crear `ProjectionClockOptions` con modo, duración, formato y posición. Agregar `Cue.Clock` sin añadir un tipo de contenido incompatible: se presenta como texto dinámico. Las copias del mismo cue comparten su reloj en ejecución; las copias con identificador nuevo crean un contador independiente detenido. Guardar opciones, nunca el estado de reproducción.

Contrato: `CountdownTimer(int seconds, TimeProvider? timeProvider = null)`, `Remaining`, `IsRunning`, `Start()`, `Pause()`, `Reset(int seconds)`; `ProjectionClockOptions.Mode/DurationSeconds/ShowSeconds/Use24Hour/Overlay/Position`, `Timer`, `Validate()`, `Format(DateTime now)`, `Copy()`.

## 2. Dibujo y panel de control

Crear `ProjectionClockView`, un control WPF nativo con lienzo proporcional, texto grande, reloj actual o contador y refresco de 250 ms. Mostrarlo como texto dinámico en `ProjectionSurface`, y como capa independiente encima del mezclador para las superposiciones. Conservar la escena y el audio de Programa al añadir o quitar la capa; ocultarla durante negro y recuperarla al volver.

Crear `ClockPanel`, control desconectable con vista previa, selector de modo, minutos/segundos, formato de hora, pantalla completa/superposición y esquina. Ofrecer iniciar/pausar/reiniciar, preparar/proyectar/añadir al orden y ocultar superposición. Abrir una sola ventana de herramientas modeless para poder controlar el tiempo mientras se proyecta. Acceso directo desde la barra superior, menú Paneles y + Agregar del orden.

## 3. Integración y comprobación

Centralizar la proyección de cues con `Clock.Overlay` en `ProjectPreparedCore`; las acciones del orden y F5 deben usar la misma ruta. Seleccionar un reloj del orden actualiza el panel sin iniciar ni proyectar automáticamente. Usar los métodos existentes de guardar y copiar cues. Detener solo los refrescos visuales al cerrar vistas; el contador conserva el tiempo transcurrido.

Pruebas nuevas antes de implementación: lógica pura con tiempo controlado y serialización/copia; controles WPF desconectados sin Application, ventanas, medios ni audio; dibujo de hora/contador y persistencia de superposición al cambiar la escena. Verificar compilación, pruebas Core/Remote y revisión independiente del código. Publicar una distribución nueva y actualizar los accesos directos, conservando la instancia actualmente abierta.
