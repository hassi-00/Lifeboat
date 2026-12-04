<p align="center"><img src="src/Lifeboat/Recursos/app.png" width="96" alt="Lifeboat"></p>

<h1 align="center">Lifeboat</h1>

<p align="center">
<b>Formatea Windows sin perder nada.</b><br>
Copia tus archivos, navegadores, redes WiFi, drivers y programas a un disco externo, y lo devuelve todo a su sitio en el Windows nuevo.
</p>

<p align="center">
<a href="https://github.com/hassi-00/Lifeboat/releases/latest"><b>⬇ Descargar Lifeboat para Windows</b></a> · <a href="#english">English</a>
</p>

<p align="center"><img src="docs/captura-principal.png" width="460" alt="Ventana principal de Lifeboat"></p>

## ¿Para qué sirve?

Reinstalar Windows suele significar perder una tarde apuntando qué programas tenías, buscando contraseñas WiFi y copiando carpetas a mano, y aun así siempre se olvida algo. Lifeboat lo hace en dos clics:

1. **Copia antes de formatear**: eliges un disco externo y qué quieres guardar.
2. **Restaurar en un Windows nuevo**: conectas el disco, Lifeboat encuentra la copia sola y lo devuelve todo.

No hay que instalar nada: es un único `.exe`.

## Qué guarda

| | |
|---|---|
| **Tus archivos** | Documentos, Escritorio, Imágenes, Vídeos, Música, Descargas, partidas guardadas, claves SSH y cualquier otra carpeta que añadas |
| **Navegadores** | Perfiles de Chrome, Edge, Firefox y Brave (marcadores, historial y extensiones), sin la caché. Las contraseñas de Firefox se recuperan; las de Chrome, Edge y Brave no, porque Windows las ata a la instalación: inicia sesión en el navegador para sincronizarlas |
| **Programas** | La lista de todo lo instalado; al restaurar se reinstalan solos con `winget` |
| **Redes WiFi** | Todas las redes guardadas con su contraseña |
| **Drivers** | Los drivers de tu equipo, para que el Windows nuevo funcione aunque no tenga Internet |
| **Datos de Windows** | Clave de producto, versión y configuración de red, en un `.txt` por si acaso |

Además:

- **Imagen completa del sistema**: una copia exacta del disco C: con la herramienta de Windows (`wbadmin`) para recuperar el PC entero si el disco se rompe.
- **Copia automática semanal**: tus carpetas personales se copian cada semana al disco que elijas, sin que tengas que acordarte.
- **Datos sensibles cifrados**: las contraseñas WiFi y la clave de Windows se guardan protegidas con una contraseña (AES-256-GCM). Nunca se escriben en claro en el disco externo.
- **Copia verificada**: al terminar cuenta los archivos del origen y de la copia y avisa si falta alguno.
- **Aviso de espacio**: antes de empezar comprueba que la copia cabe en el disco.
- **Restauración con resumen**: antes de empezar avisa si la copia está incompleta o dañada, y al terminar muestra qué se recuperó, cuántos programas se instalaron y deja en el Escritorio la lista de los que hay que instalar a mano.
- **Guía paso a paso** para reinstalar Windows desde un USB.

<p align="center">
<img src="docs/captura-copia.png" width="380" alt="Hacer una copia">
<img src="docs/captura-restaurar.png" width="400" alt="Restaurar una copia">
</p>

## Cómo usarlo

1. Descarga `Lifeboat-x.y.z-windows.exe` desde [Releases](https://github.com/hassi-00/Lifeboat/releases/latest) y ábrelo.
   Si Windows muestra «Windows protegió su PC», pulsa *Más información → Ejecutar de todas formas* (el programa no está firmado).
2. Pulsa **Abrir como administrador** si quieres copiar también drivers y contraseñas WiFi.
3. **Hacer copia** → elige el disco → **Empezar**. Todo queda en `X:\Lifeboat\<equipo> <fecha>`.
4. Reinstala Windows (la guía del programa explica cómo).
5. En el Windows nuevo, abre Lifeboat desde el disco externo → **Restaurar**.

Al restaurar **no se borra nada**: si en el PC ya hay una versión más nueva de un archivo, se conserva.

## Seguridad y privacidad

- Todo se queda en tu disco: Lifeboat no se conecta a ningún servidor (solo `winget` descarga los programas al restaurar).
- Las contraseñas WiFi y la clave de Windows se exportan a una carpeta temporal del PC, se cifran con la contraseña que eliges (AES-256-GCM, clave derivada con PBKDF2-SHA256 de 600.000 iteraciones) y solo entonces se guardan en el disco, en `protegido.lifeboat`. Al restaurar se descifran en una carpeta temporal que se borra al terminar.
- Si olvidas la contraseña solo se pierden esos datos: tus archivos se restauran igual.
- Los perfiles de los navegadores se copian tal cual: guarda el disco en un sitio seguro.
- Cada copia incluye `registro.txt` con todo lo que se hizo, y el programa guarda su registro en `%LOCALAPPDATA%\Lifeboat`.

## Origen del proyecto

Lifeboat nace de un kit de scripts de PowerShell que hice para la asignatura de Administración de Sistemas (ASIX) para preparar mi propio PC antes de reinstalarlo:

- Separar el sistema (C:) de los datos (D:) moviendo las carpetas de usuario con *junctions*.
- Copia de seguridad antes de reinstalar y restauración después (archivos, `winget export/import`, perfiles WiFi, drivers con `dism`/`pnputil`).
- Imagen completa del sistema con `wbadmin -allCritical` (recuperación tipo ASR).
- Copia semanal automática con el Programador de tareas.

Los scripts funcionaban, pero había que saber ejecutarlos. Lifeboat convierte esas mismas operaciones en una aplicación que puede usar cualquiera.

## Para desarrolladores

C# / .NET 10 / WinForms, sin dependencias externas. Usa las herramientas que ya trae Windows: `robocopy`, `winget`, `netsh wlan`, `dism`, `pnputil`, `wbadmin` y `schtasks`.

```powershell
.\build.ps1        # pruebas + dist\Lifeboat-<versión>-windows.exe
```

GitHub Actions ejecuta las pruebas en cada cambio y, al subir una etiqueta `vX.Y.Z`, genera el `.exe` y publica la versión con su SHA-256.

```
src/Lifeboat/Nucleo     copia, restauración, catálogo de elementos, herramientas de Windows
src/Lifeboat/Interfaz   ventanas y asistentes
tests/Lifeboat.Pruebas  pruebas de copia, restauración, verificación y cifrado (xUnit)
```

Licencia [MIT](LICENSE).

---

<a id="english"></a>

## English

**Reinstall Windows without losing anything.** Lifeboat copies your files, browsers, WiFi networks, drivers and programs to an external drive, then puts everything back on the fresh Windows. One `.exe`, nothing to install. The interface follows your Windows language (Spanish or English).

**[⬇ Download Lifeboat for Windows](https://github.com/hassi-00/Lifeboat/releases/latest)**

### What it saves

- **Your files**: Documents, Desktop, Pictures, Videos, Music, Downloads, saved games, SSH keys and any extra folder you add.
- **Browsers**: Chrome, Edge, Firefox and Brave profiles (bookmarks, history, extensions), without the cache. Firefox passwords come back; Chrome, Edge and Brave passwords don't, because Windows ties them to the installation, so sign in to the browser to sync them.
- **Programs**: the list of everything installed; on restore they reinstall themselves with `winget`.
- **WiFi networks**: every saved network with its password.
- **Drivers**: so the new Windows works even without Internet.
- **Windows info**: product key, version and network settings in a `.txt`.

Sensitive data (WiFi passwords and the Windows key) is **encrypted with a password** (AES-256-GCM) and never written in plain text to the drive. Each backup is **verified** by counting files, and Lifeboat checks there is **enough space** before starting.

Plus a **full system image** of C: (`wbadmin`), an **automatic weekly backup** of your personal folders, and a **step-by-step guide** to reinstalling Windows from a USB stick.

### How to use it

1. Download `Lifeboat-x.y.z-windows.exe` from [Releases](https://github.com/hassi-00/Lifeboat/releases/latest) and open it. If SmartScreen appears, click *More info → Run anyway* (the app isn't signed).
2. Click **Open as administrator** to also copy drivers and WiFi passwords.
3. **Back up** → pick the drive → **Start**. Everything goes to `X:\Lifeboat\<computer> <date>`.
4. Reinstall Windows.
5. On the new Windows, run Lifeboat from the external drive → **Restore**.

Restoring **never deletes anything**: if the PC already has a newer version of a file, it's kept.

### Privacy

Everything stays on your drive; Lifeboat talks to no server (only `winget` downloads programs on restore). WiFi passwords and the Windows key are exported to a temporary folder on the PC, encrypted with your password (AES-256-GCM, PBKDF2-SHA256 key) and only then written to the drive. Browser profiles are copied as they are, so keep the drive somewhere safe.

### Background

Lifeboat started as a set of PowerShell scripts I wrote for my Systems Administration course (ASIX): splitting system and data drives with junctions, pre-reinstall backup and restore, a full `wbadmin` system image (ASR-style recovery) and a scheduled weekly backup. Lifeboat turns those same operations into an app anyone can use.

### Building

C# / .NET 10 / WinForms with no external dependencies; it drives Windows' own tools (`robocopy`, `winget`, `netsh`, `dism`, `pnputil`, `wbadmin`, `schtasks`). Run `.\build.ps1` to test and produce `dist\Lifeboat-<version>-windows.exe`. MIT licensed.
