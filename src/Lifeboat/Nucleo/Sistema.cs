using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace Lifeboat.Nucleo;

/// <summary>Carpeta de datos de la app (registro, ajustes y copia del .exe para la tarea programada).</summary>
public static class Ajustes
{
    public static string Carpeta { get; } = Crear();

    private static string Crear()
    {
        string c = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lifeboat");
        Directory.CreateDirectory(c);
        return c;
    }
}

/// <summary>Utilidades del sistema: permisos, carpetas especiales y ejecución de herramientas de Windows.</summary>
public static class Sistema
{
    public static bool EsAdministrador()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Vuelve a abrir la aplicación con permisos de administrador. Devuelve false si el usuario cancela.</summary>
    public static bool ReabrirComoAdministrador(string argumentos = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, argumentos) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    // ---------------------------------------------------------------- carpetas conocidas

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr ruta);

    public static readonly Guid Descargas = new("374DE290-123F-4565-9164-39C4925E467B");
    public static readonly Guid PartidasGuardadas = new("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4");

    public static string? CarpetaConocida(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out IntPtr p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    // ---------------------------------------------------------------- procesos

    /// <summary>Ejecuta una herramienta de consola sin ventana y devuelve su código de salida.</summary>
    public static async Task<int> EjecutarAsync(string exe, string argumentos, Action<string>? linea = null, CancellationToken ct = default,
                                                Encoding? codificacion = null)
    {
        var psi = new ProcessStartInfo(exe, argumentos)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = codificacion ?? Encoding.UTF8,
            StandardErrorEncoding = codificacion ?? Encoding.UTF8,
        };
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) linea?.Invoke(e.Data.Trim()); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) linea?.Invoke(e.Data.Trim()); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            await p.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            throw;
        }
        return p.ExitCode;
    }

    /// <summary>Codificación de la consola (OEM): la usan netsh, robocopy, dism y wbadmin.</summary>
    public static Encoding Consola
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            try { return Encoding.GetEncoding((int)GetOEMCP()); } catch { return Encoding.UTF8; }
        }
    }

    [DllImport("kernel32.dll")] private static extern uint GetOEMCP();

    /// <summary>
    /// Copia una carpeta con robocopy (reintentos cortos, varios hilos, sin seguir enlaces).
    /// Nunca borra nada en el destino. Devuelve true si robocopy terminó sin errores graves (código &lt; 8).
    /// </summary>
    public static async Task<bool> RobocopyAsync(string origen, string destino, IEnumerable<string>? excluirCarpetas, bool noSobrescribirNuevos,
                                                 Action<string>? linea, CancellationToken ct)
    {
        var a = new StringBuilder();
        a.Append($"\"{origen.TrimEnd('\\')}\" \"{destino.TrimEnd('\\')}\" /E /COPY:DAT /DCOPY:T /R:1 /W:1 /MT:16 /XJ /NP /NFL /NDL /NJH /NJS");
        if (noSobrescribirNuevos) a.Append(" /XO");
        var excl = excluirCarpetas?.ToList();
        if (excl is { Count: > 0 })
        {
            a.Append(" /XD");
            foreach (var e in excl) a.Append($" \"{e}\"");
        }
        int codigo = await EjecutarAsync("robocopy.exe", a.ToString(), linea, ct, Consola);
        if (codigo >= 8) linea?.Invoke($"robocopy: código {codigo}");
        return codigo < 8;
    }

    /// <summary>Tamaño de una carpeta (rápido, ignora lo que no se puede leer).</summary>
    public static long Tamano(string carpeta, ICollection<string>? excluir, CancellationToken ct) => Contar(carpeta, excluir, ct).Bytes;

    /// <summary>
    /// Archivos y bytes de una carpeta, con las mismas exclusiones que robocopy /XD (por nombre de carpeta,
    /// o por ruta final si la exclusión lleva «\»). No sigue enlaces.
    /// </summary>
    public static (int Archivos, long Bytes) Contar(string carpeta, IEnumerable<string>? excluir, CancellationToken ct)
    {
        if (!Directory.Exists(carpeta)) return (0, 0);
        var nombres = excluir?.Where(e => !e.Contains('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rutas = excluir?.Where(e => e.Contains('\\')).Select(e => "\\" + e).ToList();
        long total = 0;
        int n = 0;
        var pila = new Stack<string>();
        pila.Push(carpeta);
        var opciones = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        while (pila.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pila.Pop();
            try
            {
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", opciones)) { total += f.Length; n++; }
                foreach (var d in Directory.EnumerateDirectories(dir, "*", opciones))
                {
                    if (nombres is not null && nombres.Contains(Path.GetFileName(d))) continue;
                    if (rutas is not null && rutas.Any(r => d.EndsWith(r, StringComparison.OrdinalIgnoreCase))) continue;
                    pila.Push(d);
                }
            }
            catch { }
        }
        return (n, total);
    }

    public static string Bytes(long b) => b switch
    {
        >= 1L << 30 => $"{b / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{b / (double)(1L << 20):0} MB",
        >= 1L << 10 => $"{b / 1024.0:0} KB",
        _ => $"{b} B",
    };

    /// <summary>Unidades donde se puede guardar una copia (todas menos la del sistema).</summary>
    public static List<DriveInfo> UnidadesDestino()
    {
        string sistema = Path.GetPathRoot(Environment.SystemDirectory)!;
        return DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Network
                        && !d.Name.Equals(sistema, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public static string Describir(DriveInfo d)
    {
        string etiqueta = string.IsNullOrWhiteSpace(d.VolumeLabel) ? Idioma.T("Disco", "Drive") : d.VolumeLabel;
        string tipo = d.DriveType == DriveType.Removable ? Idioma.T(" · extraíble", " · removable") : "";
        return $"{d.Name.TrimEnd('\\')}  {etiqueta}{tipo} — {Sistema.Bytes(d.AvailableFreeSpace)} {Idioma.T("libres", "free")}";
    }
}
