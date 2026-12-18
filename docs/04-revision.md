# 4. Reporte de revisión de seguridad y calidad

**Fecha:** 18-12-2026 · **Versiones revisadas:** v1.0.0 (primera ronda) y v1.1.0 (re-revisión) · **Correcciones finales:** v1.1.1

## Proceso
Dos subagentes revisores independientes, en modo de solo lectura (no ejecutaron ni modificaron nada):

| Revisor | Enfoque |
|---|---|
| **Seguridad** | Modelo de amenazas, confianza en los datos DDC/CI, P/Invoke, carga de DLL, ubicación de la instalación, registro, mutex, scripts, integridad del build |
| **Calidad** | Corrección, hilos, recursos, manejo de errores, testabilidad, mantenibilidad, rendimiento, scripts |

Ciclo seguido: **revisión v1.0 → correcciones + refactor + pruebas (v1.1.0) → re-revisión de v1.1.0 por los mismos revisores → correcciones de la re-revisión (v1.1.1)**.

## Resultado

| | v1.0.0 | v1.1.0 | v1.1.1 |
|---|---|---|---|
| **Seguridad** (10 = más seguro) | 8/10, riesgo bajo | **9/10, riesgo muy bajo** | Resueltos los 2 informativos de robustez (NEW-1, NEW-2); sin re-calificar |
| **Calidad** | 6/10 | **8/10** | Resueltos N-1 a N-4, las 2 observaciones de robustez de seguridad y 5 de los 7 vacíos de pruebas; sin re-calificar |
| Pruebas unitarias | 0 | 37 | 43 |
| Hallazgos críticos o altos abiertos | 1 (QA-1) | 0 | 0 |

**Veredicto:** es una herramienta personal segura. No es una frontera de privilegios: corre como usuario normal, no tiene superficie de red y solo lee del monitor (nunca le escribe). Lo que queda pendiente es aceptable para uso personal y en ningún caso permite escalar privilegios ni atacar a distancia.

## Hallazgos de seguridad
| ID | Sev. | Hallazgo | Estado final |
|---|---|---|---|
| SEC-1 | Baja | `dxva2.dll` podía cargarse desde la carpeta del exe, que el usuario puede escribir (DLL plantada) | ✅ Corregido: carga solo desde System32 |
| SEC-2 | Baja | `notepad.exe` se buscaba por ruta relativa | ✅ Corregido: ruta absoluta, sin ShellExecute |
| SEC-3 | Baja | Binario sin firma en una carpeta del usuario | 🟡 Parcial: el instalador verifica el SHA-256, pero el `.sha256` está en la misma carpeta (solo detecta corrupción, no manipulación). Sigue sin firma |
| SEC-4 | Baja | Reintentos infinitos y rotación en bucle con un sensor que oscila | 🟡 Parcial: backoff de 60 s e intervalo de 3 s. Falta la pausa automática tras N rotaciones por minuto |
| SEC-5 | Baja | Índice fuera de rango; `--once` podía caerse | ✅ Corregido |
| SEC-6 | Info | Otro proceso puede ocupar el mutex y bloquear el arranque | ⚪ Aceptado; ahora se registra |
| SEC-7 | Info | Manejo del registro | 🟡 Parcial: rotación a `.1` y saneamiento. Sigue junto al exe, no en `%LOCALAPPDATA%` |
| SEC-8 | Info | `SetLastError` sin leer | ✅ Corregido: se registra el código sin inundar |
| SEC-9 | Info | Robustez de los scripts | ✅ Corregido |
| SEC-10 | Info | Sin manifiesto | ✅ Corregido (`asInvoker`); la firma queda pendiente |
| SEC-11 | Info | Datos del monitor | ✅ Ya eran seguros; se agregó un tope de 8 monitores físicos |
| NEW-1 | Info | `Commit` ignoraba su resultado | ✅ Corregido en v1.1.1 |
| NEW-2 | Info | Una excepción del registro podía tumbar el proceso | ✅ Corregido en v1.1.1 |
| NEW-3 | Info | El registro guarda trazas completas (rutas locales) | ⚪ Aceptado: el registro es local |
| NEW-4 | Info | Carrera menor entre lectura y escritura del modo | ⚪ Aceptado: lo peor es BADMODE, que activa el backoff |

## Hallazgos de calidad
| ID | Sev. | Hallazgo | Estado final |
|---|---|---|---|
| QA-1 | **Alta** | Peleaba con el usuario: revertía cada 1,5 s los cambios manuales | ✅ Corregido: solo actúa cuando el sensor cambia (con pruebas) |
| QA-2 | Media | Sin backoff tras un fallo | ✅ Corregido |
| QA-3 | Media | Pantallas fantasma tras reacoplar el dock | ✅ Corregido |
| QA-4 | Media | Sin declaración de DPI | ✅ Corregido (PerMonitorV2) |
| QA-5 | Media | Dos parpadeos al rotar dos pantallas; posiciones | 🟡 Parcial: un solo commit; la disposición la sigue decidiendo Windows |
| QA-6 | Media | `dmDriverExtra` sin poner a cero | ✅ Corregido |
| QA-7 | Baja | Un error en una pantalla detenía las demás | ✅ Corregido |
| QA-8 | Baja | El estado mostraba un valor viejo si el monitor no respondía | ✅ Corregido ("sin lectura") |
| QA-9 | Baja | Solo se lee el primer monitor físico (modo clonado) | ⚪ Aceptado y documentado |
| QA-10 | Baja | Cierre sin esperar al timer | ✅ Corregido |
| QA-11 | Baja | El registro se borraba entero | 🟡 Parcial: rota a `.1`; sigue junto al exe |
| QA-12 | Baja | Estado público mutable | ✅ Corregido |
| QA-13 | Baja | Intervalo y mapeo fijos en el código | ❌ No corregido (aceptable para uso personal) |
| QA-14 | Baja | Tráfico DDC constante | 🟡 Parcial: pausa con la sesión bloqueada; no con eventos de energía |
| QA-15 | Baja | `--once` rotaba aunque se presentara como diagnóstico | ✅ Corregido (`--read` separado) |
| QA-16 | Baja | Instalador sin validaciones | ✅ Corregido |
| QA-17 | Baja | Desinstalador mataba por nombre | 🟡 Parcial: filtra por ruta; el cierre sigue siendo forzado (icono fantasma momentáneo) |
| QA-18 | Nit | Codificación del fuente | ✅ Corregido (`/codepage:65001`; scripts con BOM) |
| QA-19 | Nit | Excepciones de la interfaz sin capturar | ✅ Corregido |
| N-1 | Media | Si el commit fallaba, nunca se reintentaba | ✅ Corregido en v1.1.1 (con prueba) |
| N-2 | Baja-Media | No se verificaba que la pantalla realmente cambió | ✅ Corregido en v1.1.1 (con prueba) |
| N-3 | Baja | La pausa por bloqueo dependía de un solo evento y era invisible | ✅ Corregido en v1.1.1 |
| N-4 | Nit | `lastError` no se podaba | ✅ Corregido en v1.1.1 |
| N-5 | Nit | Copia suelta de la v1.0 en la raíz | ✅ Eliminada (idéntica a la etiqueta `v1.0.0` en git) |
| N-6 | Nit | El cierre puede tardar hasta 5 s | ⚪ Aceptado |

Vacíos de pruebas señalados en la re-revisión: se agregaron 6 pruebas que cubren 5 de los 7. Quedan sin prueba `FileLogger` y la deduplicación de errores DDC: necesitarían una prueba de integración con archivos o una costura sobre las llamadas nativas.

## Riesgos abiertos
| ID | Riesgo | Impacto | Opciones |
|---|---|---|---|
| **R-1** | **Smart App Control** (modo obligatorio) bloquea el ejecutable v1.1.1 recién compilado (eventos 3033/3077 de Code Integrity), porque no tiene firma ni reputación. Las versiones anteriores sí pasaron. | El programa **no está corriendo** y el acceso directo de inicio apunta a un exe bloqueado. Las pruebas de integración de v1.1.1 están pendientes. | (a) Firmar el exe con un certificado de firma de código de una CA de confianza: es lo único que satisface a SAC con SAC activo; tiene costo anual. (b) Desactivar Smart App Control en Seguridad de Windows: decisión del usuario, que en Windows 11 solo se puede volver a activar reinstalando o restableciendo Windows. (c) Esperar o reintentar más tarde por si cambia la evaluación en la nube (sin garantía). |
| R-2 | Una actualización del driver DisplayLink podría dejar de pasar DDC/CI | Dejaría de rotar (sin daño) | `--read` sirve de diagnóstico |
| R-3 | Pendientes parciales: firma, `%LOCALAPPDATA%`, pausa por oscilación, eventos de energía, configuración | Bajo | Siguiente versión si se desea |
