# Cambios

## 1.2.0 — 2026-12-18
Más agnóstico respecto del monitor.
- Configuración opcional `bin\MonitorAutoRotate.ini` (ejemplo: `MonitorAutoRotate.ini.example`):
  - `InvertRotation`, para monitores que informan el giro en sentido contrario (2 = 270°);
  - `PollIntervalMs` (500 a 60000). Resuelve QA-13.
- `--read` registra el valor crudo de VCP 0xAA, para comprobar si un monitor es compatible.
- README: sección de compatibilidad (requisitos, monitores conocidos y cómo probar uno).
- 7 pruebas nuevas (50 en total).

## 1.1.1 — 2026-12-18
Correcciones de la re-revisión (ver `docs/04-revision.md`).
- `Commit` devuelve su resultado. Si falla, o si Windows acepta el cambio pero la pantalla no cambia, la rotación se marca como fallida y se reintenta tras el backoff (N-1, N-2, NEW-1).
- El registro nunca tumba el programa (NEW-2).
- La pausa por sesión bloqueada se ve en el menú y no depende de un único evento de desbloqueo (N-3).
- Se olvidan los errores DDC de pantallas que ya no existen (N-4).
- 6 pruebas nuevas (43 en total): fallo del commit, cambio no aplicado, fallo DDC transitorio con cambio manual, ida y vuelta rápida, entradas degeneradas y arranque ya correcto.
- Scripts guardados en UTF-8 con BOM (PowerShell 5 mostraba mal los acentos).
- **Pendiente:** pruebas de integración de 1.1.1 en el hardware. Smart App Control bloquea el nuevo ejecutable sin firma (ver revisión, R-1).

## 1.1.0 — 2026-12-18
Versión tras la revisión de seguridad y de calidad (ver `docs/04-revision.md`).

**Comportamiento**
- Se respeta un cambio manual de orientación hasta que el monitor se vuelve a girar (QA-1).
- Si Windows rechaza un cambio, ese objetivo no se reintenta en 60 s, y entre rotaciones de una pantalla pasan al menos 3 s (QA-2, SEC-4).
- Al reconectar el dock se olvidan las pantallas que desaparecen y se resincronizan al volver (QA-3).
- Un error en una pantalla no detiene las demás (QA-7). El estado muestra "sin lectura" cuando un monitor no responde (QA-8).
- Si giran las dos pantallas, se aplica todo de una vez: un solo parpadeo (QA-5).
- Pausa automática con la sesión bloqueada (QA-14).
- `--read` solo lee y `--once` sincroniza (QA-15).

**Seguridad**
- DLL nativas solo desde System32 (SEC-1). Notepad con ruta absoluta (SEC-2).
- Manifiesto `asInvoker` y DPI PerMonitorV2 (SEC-10, QA-4).
- Validación del rango de orientación de Windows; `--read`/`--once` registran los errores (SEC-5).
- Se registran los códigos de error DDC/CI sin inundar el registro (SEC-8). Aviso si ya hay otra instancia (SEC-6).
- Saneamiento de caracteres de control y rotación del registro a `.1` (SEC-7, QA-11).
- El instalador verifica el SHA-256 del build. Los scripts solo afectan procesos de esta instalación (SEC-3, SEC-9, QA-16, QA-17).

**Ingeniería**
- Código separado en lógica pura, adaptadores de Windows e interfaz. 37 pruebas unitarias.
- `build.ps1`: compila, corre las pruebas, bloquea el build si fallan y calcula el hash.
- `dmDriverExtra = 0` antes de cambiar el modo (QA-6). Cierre ordenado del timer (QA-10). Captura de excepciones de la interfaz (QA-19). Compilación con `/codepage:65001` (QA-18).

## 1.0.0 — 2026-12-18
- Primera versión funcional: lee VCP 0xAA cada 1,5 s y rota la pantalla. Probada con el hardware real.
