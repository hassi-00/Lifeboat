using System.Text;
using Microsoft.Win32;
using static Lifeboat.Nucleo.Idioma;

namespace Lifeboat.Nucleo;

/// <summary>Copia y restauración de datos del sistema con las herramientas que trae Windows.</summary>
public static class Herramientas
{
    // ---------------------------------------------------------------- programas (winget)

    public static async Task<bool> ExportarProgramasAsync(string dest, Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(dest);
        bool ok = true;
        try
        {
            int c = await Sistema.EjecutarAsync("winget", $"export -o \"{Path.Combine(dest, "programas-winget.json")}\" --accept-source-agreements --disable-interactivity",
                                                _ => { }, ct);
            if (c != 0 && !File.Exists(Path.Combine(dest, "programas-winget.json")))
            {
                log(T("winget no pudo exportar la lista (se guarda igualmente la lista completa).", "winget could not export the list (the full list is still saved)."));
                ok = false;
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            log(T("winget no está instalado: se guarda solo la lista de programas para consultarla.", "winget is not installed: only the list of programs is saved for reference."));
        }

        // Lista completa (también los que no están en winget) para saber qué instalar a mano.
        var sb = new StringBuilder("Programa;Versión;Fabricante\n");
        var vistos = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (raiz, ruta) in new[]
        {
            (Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
        })
        {
            using var k = raiz.OpenSubKey(ruta);
            if (k is null) continue;
            foreach (var n in k.GetSubKeyNames())
            {
                using var s = k.OpenSubKey(n);
                if (s?.GetValue("DisplayName") is not string nombre || s.GetValue("SystemComponent") is 1) continue;
                vistos[nombre] = $"{nombre};{s.GetValue("DisplayVersion")};{s.GetValue("Publisher")}";
            }
        }
        foreach (var v in vistos.Values) sb.AppendLine(v);
        await File.WriteAllTextAsync(Path.Combine(dest, "todos-los-programas.csv"), sb.ToString(), Encoding.UTF8, ct);
        log(T($"Lista de programas: {vistos.Count} programas anotados.", $"List of programs: {vistos.Count} programs noted."));
        return ok;
    }

    public static async Task<bool> ImportarProgramasAsync(string origen, Action<string> log, CancellationToken ct)
    {
        string json = Path.Combine(origen, "programas-winget.json");
        if (!File.Exists(json))
        {
            log(T("No hay lista de winget en esta copia.", "There is no winget list in this backup."));
            return false;
        }
        log(T("Instalando programas con winget (puede tardar bastante)…", "Installing programs with winget (this can take a while)…"));
        try
        {
            int c = await Sistema.EjecutarAsync("winget",
                $"import -i \"{json}\" --ignore-unavailable --ignore-versions --accept-package-agreements --accept-source-agreements --disable-interactivity",
                l => { if (l.Contains("Instal", StringComparison.OrdinalIgnoreCase) || l.Contains("Found", StringComparison.OrdinalIgnoreCase) || l.Contains("Encontr", StringComparison.OrdinalIgnoreCase)) log("  " + l); }, ct);

            // Resumen: qué paquetes de la lista están ya instalados y cuáles hay que instalar a mano.
            var ids = IdsWinget(json);
            var instalados = new StringBuilder();
            await Sistema.EjecutarAsync("winget", "list --accept-source-agreements --disable-interactivity", l => instalados.AppendLine(l), ct);
            string lista = instalados.ToString();
            var faltan = ids.Where(id => !lista.Contains(id, StringComparison.OrdinalIgnoreCase)).ToList();
            log(Restauracion.Resumen + T($"{ids.Count - faltan.Count} de {ids.Count} programas instalados.", $"{ids.Count - faltan.Count} of {ids.Count} programs installed."));
            if (faltan.Count > 0)
            {
                string archivo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), T("Programas por instalar (Lifeboat).txt", "Programs to install (Lifeboat).txt"));
                await File.WriteAllLinesAsync(archivo, faltan, CancellationToken.None);
                log(Restauracion.Resumen + T($"Faltan {faltan.Count}: la lista está en el Escritorio ({Path.GetFileName(archivo)}).",
                                             $"{faltan.Count} missing: the list is on the Desktop ({Path.GetFileName(archivo)})."));
            }
            log(Restauracion.Resumen + T("Los programas que no están en winget aparecen en «todos-los-programas.csv» de la copia.",
                                         "Programs not available in winget are listed in «todos-los-programas.csv» in the backup."));
            return c == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            log(T("winget no está disponible. Instala «Instalador de aplicación» desde Microsoft Store y vuelve a intentarlo.",
                  "winget is not available. Install «App Installer» from the Microsoft Store and try again."));
            return false;
        }
    }

    /// <summary>Identificadores de paquete del archivo de «winget export».</summary>
    public static List<string> IdsWinget(string json)
    {
        var ids = new List<string>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(json));
            foreach (var fuente in doc.RootElement.GetProperty("Sources").EnumerateArray())
                foreach (var p in fuente.GetProperty("Packages").EnumerateArray())
                    if (p.TryGetProperty("PackageIdentifier", out var id) && id.GetString() is { Length: > 0 } s) ids.Add(s);
        }
        catch { }
        return ids;
    }

    // ---------------------------------------------------------------- WiFi

    public static async Task<bool> ExportarWifiAsync(string dest, Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(dest);
        // Las contraseñas solo se pueden exportar con permisos de administrador.
        string clave = Sistema.EsAdministrador() ? " key=clear" : "";
        int c = await Sistema.EjecutarAsync("netsh", $"wlan export profile{clave} folder=\"{dest}\"", null, ct, Sistema.Consola);
        int n = Directory.GetFiles(dest, "*.xml").Length;
        if (n == 0) log(T("Redes WiFi: este PC no tiene redes guardadas (o no tiene WiFi).", "WiFi: this PC has no saved networks (or no WiFi)."));
        else log(T($"Redes WiFi: {n} guardadas", $"WiFi: {n} saved") + (clave.Length == 0 ? T(" (sin contraseñas: abre Lifeboat como administrador para incluirlas).", " (without passwords: open Lifeboat as administrator to include them).") : "."));
        return c == 0 || n > 0;
    }

    public static async Task<bool> ImportarWifiAsync(string origen, Action<string> log, CancellationToken ct)
    {
        var archivos = Directory.Exists(origen) ? Directory.GetFiles(origen, "*.xml") : [];
        int ok = 0;
        foreach (var f in archivos)
            if (await Sistema.EjecutarAsync("netsh", $"wlan add profile filename=\"{f}\" user=all", null, ct, Sistema.Consola) == 0) ok++;
        log(Restauracion.Resumen + T($"{ok} de {archivos.Length} redes añadidas.", $"{ok} of {archivos.Length} networks added."));
        return ok == archivos.Length;
    }

    // ---------------------------------------------------------------- drivers

    public static async Task<bool> ExportarDriversAsync(string dest, Action<string> log, CancellationToken ct)
    {
        if (!Sistema.EsAdministrador())
        {
            log(T("Drivers: no copiados (necesita abrir Lifeboat como administrador).", "Drivers: not copied (Lifeboat must be opened as administrator)."));
            return false;
        }
        Directory.CreateDirectory(dest);
        log(T("Exportando drivers (unos minutos)…", "Exporting drivers (a few minutes)…"));
        int c = await Sistema.EjecutarAsync("dism.exe", $"/online /export-driver /destination:\"{dest}\"", null, ct, Sistema.Consola);
        int n = Directory.Exists(dest) ? Directory.GetDirectories(dest).Length : 0;
        log(T($"Drivers: {n} exportados.", $"Drivers: {n} exported."));
        return c == 0;
    }

    public static async Task<bool> InstalarDriversAsync(string origen, Action<string> log, CancellationToken ct)
    {
        if (!Sistema.EsAdministrador())
        {
            log(T("Drivers: abre Lifeboat como administrador para instalarlos.", "Drivers: open Lifeboat as administrator to install them."));
            return false;
        }
        log(T("Instalando drivers…", "Installing drivers…"));
        int c = await Sistema.EjecutarAsync("pnputil.exe", $"/add-driver \"{Path.Combine(origen, "*.inf")}\" /subdirs /install", null, ct, Sistema.Consola);
        // 3010 = hace falta reiniciar
        if (c == 3010) log(Restauracion.Resumen + T("Instalados. Reinicia el PC al terminar.", "Installed. Restart the PC when finished."));
        return c is 0 or 3010 or 259;
    }

    // ---------------------------------------------------------------- información de Windows

    /// <summary>Al restaurar, deja «windows.txt» en el Escritorio para tener la clave a mano.</summary>
    public static Task<bool> DejarInfoWindows(string origen, Action<string> log, CancellationToken ct)
    {
        string archivo = Path.Combine(origen, "windows.txt");
        if (!File.Exists(archivo)) return Task.FromResult(false);
        string destino = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), T("Datos de Windows (Lifeboat).txt", "Windows details (Lifeboat).txt"));
        File.Copy(archivo, destino, true);
        log(Restauracion.Resumen + T($"En el Escritorio: {Path.GetFileName(destino)}", $"On the Desktop: {Path.GetFileName(destino)}"));
        return Task.FromResult(true);
    }

    public static async Task<bool> GuardarInfoWindowsAsync(string dest, Action<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(dest);
        var sb = new StringBuilder();
        sb.AppendLine($"{T("Equipo", "Computer")}: {Environment.MachineName}");
        sb.AppendLine($"{T("Usuario", "User")}: {Environment.UserName}");
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            sb.AppendLine($"Windows: {k?.GetValue("ProductName")} {k?.GetValue("DisplayVersion")} (build {k?.GetValue("CurrentBuild")})");

        var clave = new StringBuilder();
        try
        {
            await Sistema.EjecutarAsync("powershell.exe", "-NoProfile -Command \"(Get-CimInstance SoftwareLicensingService).OA3xOriginalProductKey\"",
                l => clave.Append(l), ct);
        }
        catch { }
        sb.AppendLine();
        sb.AppendLine(clave.Length > 0
            ? T($"Clave de producto guardada en la placa: {clave}", $"Product key stored in the motherboard: {clave}")
            : T("No hay clave en la placa: tu licencia es digital y Windows se activa solo al conectarte a Internet con el mismo PC o cuenta de Microsoft.",
                "No key in the motherboard: your licence is digital and Windows activates itself when you go online with the same PC or Microsoft account."));
        sb.AppendLine();
        sb.AppendLine(T("Configuración de red:", "Network settings:"));
        await Sistema.EjecutarAsync("ipconfig", "/all", l => sb.AppendLine(l), ct, Sistema.Consola);
        await File.WriteAllTextAsync(Path.Combine(dest, "windows.txt"), sb.ToString(), Encoding.UTF8, ct);
        log(T("Datos de Windows guardados.", "Windows details saved."));
        return true;
    }
}
