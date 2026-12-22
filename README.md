# PocketDesk

Ventana de escritorio portátil para Windows que ejecuta Claude Code. No necesita permisos de administrador.

> Proyecto independiente y no oficial. No está creado, respaldado ni patrocinado por Anthropic.
> Claude y Claude Code son marcas de Anthropic.

## Qué hace

- Muestra las conversaciones de Claude Code en una ventana propia, con historial, archivos adjuntos y plugins.
- Incluye varias skills en español: actas, resúmenes, correos, traducciones, revisión de código y otras.
- Interfaz en inglés, español, francés, alemán, italiano y portugués.

## Requisitos

- Windows 10 u 11 de 64 bits.
- Microsoft Edge WebView2 Runtime (incluido en Windows 11).
- Una cuenta propia de Anthropic Console (pago por uso de la API).

## Compilar

Ejecuta `build.bat`. Usa el compilador de .NET Framework que ya trae Windows y crea `PocketDesk.exe`
en la carpeta superior. Para elegir otro destino:

```bat
build.bat C:\ruta\PocketDesk.exe
```

## Claude Code

Este repositorio **no incluye** Claude Code. Cuando lo pides en el primer uso, PocketDesk descarga el paquete
oficial de Anthropic desde npm, comprueba su SHA-512 y lo ejecuta sin modificarlo. Su uso está sujeto a los
[términos de Anthropic](https://code.claude.com/docs/en/legal-and-compliance).

El inicio de sesión lo hace el propio Claude Code (`claude auth login --console`). PocketDesk no pide ni lee tu contraseña
ni tus tokens.

## Tus datos

Todo se guarda en `PocketDesk-Data`, junto al programa: ajustes, historial y la sesión que guarda Claude Code.
**No compartas ni publiques esa carpeta.**

## Licencia

El código de PocketDesk se publica con licencia [MIT](LICENSE). Los archivos de `lib` son de Microsoft y
tienen su [propia licencia](lib/WebView2-LICENSE.txt).
