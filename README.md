# Monitor Auto Rotate

Rota automáticamente las pantallas de Windows cuando giras el monitor físicamente. Usa el sensor de orientación que ya trae el monitor y lo lee por DDC/CI (código VCP 0xAA). Funciona a través de docks DisplayLink.

Probado con 2 × Samsung S24H850QFN y un dock Targus USB-C DV4K en Windows 11.

## Uso
| Acción | Comando |
|---|---|
| Compilar y probar | `powershell -ExecutionPolicy Bypass -File build.ps1` |
| Instalar (arranca solo al iniciar sesión) | `powershell -ExecutionPolicy Bypass -File instalar.ps1` |
| Reintentar si Smart App Control bloqueó el exe |  `powershell -ExecutionPolicy Bypass -File reintentar.ps1` |
| Desinstalar | `powershell -ExecutionPolicy Bypass -File desinstalar.ps1` |
| Solo leer los sensores (diagnóstico) | `bin\MonitorAutoRotate.exe --read` |
| Sincronizar una vez y salir | `bin\MonitorAutoRotate.exe --once` |

Clic derecho en el icono de la bandeja: estado de cada monitor, Pausar, Abrir registro, Salir.
Registro: `bin\MonitorAutoRotate.log`.

## Documentación
1. [Requisitos](docs/01-requisitos.md)
2. [Arquitectura](docs/02-arquitectura.md)
3. [Pruebas](docs/03-pruebas.md)
4. [Revisión de seguridad y calidad](docs/04-revision.md)

Historial: [CHANGELOG.md](CHANGELOG.md)
