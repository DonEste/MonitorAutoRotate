# 1. Requisitos

## Problema
Los dos monitores Samsung S24H850QFN, conectados por un dock Targus USB-C DV4K (DisplayLink), detectan su orientación con un sensor interno (el menú en pantalla gira), pero Windows no rota la imagen. Hay que cambiar la orientación a mano en Configuración de pantalla.

## Hallazgo que hace posible la solución
El monitor expone la lectura del sensor por **DDC/CI**, código VCP **0xAA** (MCCS, "Screen Orientation"): 1 = 0°, 2 = 90°, 3 = 180°, 4 = 270°. El driver DisplayLink deja pasar DDC/CI. Se verificó en este equipo: monitor horizontal → 1, monitor vertical → 2, con una tasa de éxito cercana al 97 % por lectura.

## Requisitos funcionales
| ID | Requisito |
|---|---|
| RF-1 | Detectar la orientación física de cada monitor leyendo VCP 0xAA. |
| RF-2 | Cuando el monitor se gira, rotar la pantalla correspondiente en Windows en menos de 5 s. |
| RF-3 | No rotar mientras el monitor está a medio girar (lecturas inestables). |
| RF-4 | Respetar un cambio manual de orientación hecho en Windows hasta que el monitor se vuelva a girar. |
| RF-5 | Ignorar monitores sin sensor o lecturas fallidas, sin tocar su orientación. |
| RF-6 | Sincronizar al arrancar y al reconectar el dock. |
| RF-7 | Arrancar solo al iniciar sesión. |
| RF-8 | Permitir pausar, ver el estado y salir desde la bandeja del sistema. |
| RF-9 | Registrar cada rotación y cada error en un archivo de registro. |
| RF-10 | Funcionar con cualquier monitor que informe VCP 0xAA, también con la convención de giro invertida (configurable). |

## Requisitos no funcionales
| ID | Requisito |
|---|---|
| RNF-1 | Correr como usuario normal, sin permisos de administrador. |
| RNF-2 | Sin dependencias externas: solo el .NET Framework 4.x que trae Windows. |
| RNF-3 | No entrar en bucles: si Windows rechaza un cambio, no reintentarlo sin pausa. |
| RNF-4 | Bajo consumo: una consulta DDC/CI por monitor cada 1,5 s, ninguna con la sesión bloqueada. |
| RNF-5 | Nunca escribir en el monitor (solo leer). |
| RNF-6 | Lógica de decisión cubierta por pruebas unitarias. |

## Fuera de alcance
- Monitores sin sensor de giro, o cuyo firmware no informa VCP 0xAA.
- Reacomodar la posición relativa de las pantallas después de rotar (lo hace Windows).
