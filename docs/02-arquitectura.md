# 2. Arquitectura

## Vista general

```
 Monitor Samsung ──DDC/CI (I²C sobre el cable)──► Dock Targus (DisplayLink) ──USB──► Driver DisplayLink
                                                                                        │
                                                                                        ▼
┌──────────────────────────── MonitorAutoRotate.exe (usuario normal) ────────────────────────────┐
│                                                                                                 │
│  App.cs  (interfaz y arranque)                                                                  │
│   ├─ Program.Main ── modos: bandeja | --read | --once; mutex de instancia única                  │
│   ├─ TrayApp ─────── icono, menú, timer de 1,5 s, pausa con sesión bloqueada                    │
│   └─ FileLogger ──── registro con rotación a .1                                                 │
│            │ llama a                                                                            │
│            ▼                                                                                    │
│  Core.cs  (lógica pura, sin Windows, 100 % testeable)                                           │
│   ├─ RotationEngine ─ decide qué rotar (debounce, respeto manual, backoff, aislamiento)         │
│   ├─ Debouncer ────── N lecturas iguales seguidas                                               │
│   ├─ OrientationMap ─ VCP → orientación, cálculo de ancho/alto                                  │
│   ├─ Retry, LogText, LogRotation                                                                │
│   └─ interfaces ISensorSource / IDisplaySettings  ◄── puertos                                   │
│            ▲ implementadas por                                                                  │
│  Native.cs  (adaptadores de Windows)                                                            │
│   ├─ DdcSensorSource ─────── dxva2.dll: GetPhysicalMonitors… + GetVCPFeature…(0xAA)             │
│   └─ Win32DisplaySettings ── user32.dll: EnumDisplaySettings + ChangeDisplaySettingsEx          │
└─────────────────────────────────────────────────────────────────────────────────────────────────┘
```

Es una arquitectura de **puertos y adaptadores** (hexagonal) en pequeño: la lógica de decisión (`Core.cs`) no sabe nada de Windows. Habla con dos interfaces. En producción las implementan los adaptadores de `Native.cs`. En las pruebas, dobles falsos en memoria (`tests/Fakes.cs`).

## Flujo de una pasada (cada 1,5 s)
1. **Leer.** `DdcSensorSource.ReadAll()` enumera las pantallas (`EnumDisplayMonitors`) y obtiene el nombre de cada una (`\\.\DISPLAY24`) y su monitor físico. Lee VCP 0xAA con hasta 3 intentos separados por 60 ms y libera los handles.
2. **Validar.** Un valor fuera de 1..4 se trata como "sin lectura": esa pantalla no se toca.
3. **Debounce.** Hacen falta 2 lecturas iguales seguidas (unos 1,5 a 3 s) para no rotar a mitad del giro.
4. **Decidir.** Solo se actúa si el valor estable difiere del último aplicado a esa pantalla. Por eso un cambio manual se respeta hasta que el monitor se gira.
5. **Protecciones.** Al menos 3 s entre rotaciones de una misma pantalla. Si Windows rechaza un cambio, ese objetivo no se reintenta en 60 s.
6. **Aplicar.** `ChangeDisplaySettingsEx` con `CDS_UPDATEREGISTRY | CDS_NORESET` por pantalla, e intercambio de ancho y alto si pasa de horizontal a vertical. Al final, un solo commit: un único parpadeo aunque roten las dos.
7. **Limpiar.** Se olvida el estado de las pantallas que ya no aparecen (desconexión o cambio de nombre al reacoplar).
8. **Registrar** cada rotación. El estado queda disponible para el menú, protegido con un lock.

## Hilos
- **Hilo de interfaz (WinForms):** icono, menú, eventos de sesión.
- **Hilo del timer (pool de .NET):** `RotationEngine.Tick`. Una bandera `Interlocked` impide que dos pasadas se solapen. El menú lee una copia del estado tomada bajo lock (`StatusSnapshot`).
- Al salir se espera a que termine la pasada en curso (`Timer.Dispose(WaitHandle)`).

## Decisiones de diseño
| Decisión | Alternativa descartada | Motivo |
|---|---|---|
| C# con el `csc` de .NET Framework 4.x | .NET 8 con el SDK | No hay SDK instalado. Así se compila sin descargar nada. |
| Sondeo cada 1,5 s | Notificación del monitor | DDC/CI no tiene eventos: solo se puede preguntar. |
| Leer DDC/CI | Sensor externo (Arduino + acelerómetro) | El monitor ya tiene el sensor y responde. |
| Acceso directo en la carpeta Inicio | Tarea programada o servicio | No requiere administrador. Un servicio no puede cambiar la pantalla de la sesión del usuario. |
| Mini framework de pruebas propio | xUnit/NUnit | No requiere NuGet ni red. |
| Respetar el cambio manual | Imponer siempre el sensor | Hallazgo QA-1: imponerlo pelea con el usuario. |

## Seguridad (resumen)
- Corre `asInvoker` (manifiesto) y nunca elevado. No usa red ni IPC, salvo un mutex local.
- Las DLL nativas se cargan solo desde System32 (`DefaultDllImportSearchPaths`). Notepad se abre con ruta absoluta.
- El valor del monitor solo puede elegir una de 4 orientaciones. Al monitor nunca se le escribe nada.
- El registro elimina caracteres de control y está acotado (512 KB más un respaldo `.1`).
- `build.ps1` publica el SHA-256 del exe e `instalar.ps1` lo verifica antes de instalar.

## Estructura del repositorio
```
src/Core.cs          lógica pura
src/Native.cs        P/Invoke y adaptadores
src/App.cs           bandeja, registro, Main
src/app.manifest     asInvoker + DPI PerMonitorV2
tests/*.cs           37 pruebas unitarias + mini framework
build.ps1            compila, corre las pruebas (si fallan, no genera el exe) y calcula el hash
instalar.ps1 / desinstalar.ps1
docs/                requisitos, arquitectura, pruebas, revisión
```
