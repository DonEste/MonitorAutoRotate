# 3. Pruebas

## Cómo correrlas
```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```
`build.ps1` compila y corre `bin\Tests.exe`. **Si una prueba falla, no se genera el ejecutable.** Las advertencias del compilador se tratan como errores (`/warnaserror+`).

## Pruebas unitarias (50, todas pasan en v1.2.0)
| Grupo | Pruebas | Qué cubre |
|---|---|---|
| OrientationMapTests | 7 | Mapeo VCP 1..4, valores inválidos (−2, −1, 0, 5, 0xFF, máx.), vertical/horizontal, intercambio de ancho y alto en los 4 casos, textos |
| DebouncerTests | 5 | Estabilidad tras 2 lecturas, reinicio al cambiar, independencia entre pantallas, olvido, argumento inválido |
| RotationEngineTests | 13 | Debounce, sin cambios si ya coincide, **respeto del cambio manual (QA-1)**, backoff tras fallo (60 s), código de error, intervalo mínimo, lectura inválida → "sin lectura", aislamiento de errores entre pantallas, commit único, reacople del dock (QA-3), modo forzado, pantalla desconocida, argumentos nulos |
| LogTextTests | 3 | Eliminación de saltos de línea (anti-falsificación del registro), formato de eventos y del estado |
| RetryTests | 3 | Éxito al primer intento, éxito tras fallos, agotamiento (sin espera después del último intento) |
| LogRotationTests | 1 | Rotación solo sobre el tope |
| RegressionTests | 6 | (v1.1.1) Fallo del commit, cambio aceptado pero no aplicado, fallo DDC transitorio que no borra un cambio manual, ida y vuelta rápida diferida (no perdida), dispositivos nulos/vacíos/duplicados, arranque ya correcto + cambio manual |
| SettingsTests | 7 | (v1.2.0) Configuración: valores por defecto, comentarios, claves sin distinguir mayúsculas, booleanos en español, valores inválidos con aviso por línea, límites del intervalo, mapeo invertido y su uso en el motor |
| NativeLayoutTests | 5 | Tamaño y offsets de `DEVMODEW` (220 B), `MONITORINFOEXW` (104 B), `PHYSICAL_MONITOR`, `dmSize` |

**Verificación de que las pruebas detectan errores (mutación):** se desactivó a propósito la regla de respeto del cambio manual y la prueba `Respects_manual_orientation_until_the_sensor_changes` falló (36/37). Luego se restauró.

## Pruebas de integración (hardware real, 18-12-2026, v1.1.0)
Las pruebas de v1.1.1 y v1.2.0 en GitHub Actions (compilación y pruebas unitarias en un servidor limpio) pasan.

Equipo: 2 × Samsung S24H850QFN por Targus USB-C DV4K (DisplayLink), Windows 11.

| # | Prueba | Resultado |
|---|---|---|
| I-1 | `--read` lee los dos sensores | ✅ DISPLAY24 = 0°, DISPLAY25 = 90° (coincide con lo físico) |
| I-2 | Pantalla en orientación incorrecta antes de arrancar → se corrige sola al iniciar | ✅ corregida en ~2 s |
| I-3 | Cambio manual en Windows con el programa corriendo → se respeta | ✅ no lo revierte |
| I-4 | Girar físicamente un monitor → Windows rota | ✅ confirmado por el usuario (v1.0; la lógica de detección es la misma en v1.1) |
| I-5 | Instalación: arranque automático, ruta `bin\`, verificación del hash | ✅ |

**v1.1.1:** pendientes. Smart App Control (modo obligatorio) bloquea el ejecutable nuevo sin firma, con eventos 3033/3077 de Code Integrity. Ver `docs/04-revision.md`, R-1.

## Qué no cubren las pruebas automáticas
- La llamada real a DDC/CI y a `ChangeDisplaySettingsEx`: depende del hardware y se cubre con las pruebas de integración.
- El icono y el menú de la bandeja (WinForms): se revisaron a mano.
- Varios monitores clonados en una misma pantalla lógica (no se puede probar con este equipo).
