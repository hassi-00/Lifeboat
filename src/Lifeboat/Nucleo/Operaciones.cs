using System.Text;
using static Lifeboat.Nucleo.Idioma;

namespace Lifeboat.Nucleo;

/// <summary>Resultado de una copia. Archivos y Faltan salen de la verificación de las carpetas.</summary>
public sealed record ResultadoCopia(int Ok, int Fallos, string Carpeta, int Archivos, int Faltan, bool Protegida)
{
    public void Deconstruct(out int ok, out int fallos, out string carpeta) => (ok, fallos, carpeta) = (Ok, Fallos, Carpeta);
}

/// <summary>Progreso de una operación larga: elemento actual (i de n) y mensajes para el registro.</summary>
public sealed record Avance(int Paso, int Total, string Texto, bool EsLog = false);

public static class Copia
{
    /// <summary>Crea la carpeta de una copia nueva: X:\...\Lifeboat\EQUIPO 2026-12-03 1830</summary>
    public static string NuevaCarpeta(string destino) =>
        Path.Combine(destino, "Lifeboat", $"{Environment.MachineName} {DateTime.Now:yyyy-MM-dd HHmm}");

    /// <param name="contrasena">Si se indica, las contraseñas WiFi y la clave de Windows se guardan cifradas.</param>
    public static async Task<ResultadoCopia> HacerAsync(string destino, IReadOnlyList<Elemento> elementos,
                                                        IProgress<Avance> progreso, CancellationToken ct, string? contrasena = null)
    {
        string raiz = NuevaCarpeta(destino);
        Directory.CreateDirectory(raiz);
        var m = new Manifiesto
        {
            Fecha = DateTime.Now,
            Equipo = Environment.MachineName,
            Usuario = Environment.UserName,
            Windows = Environment.OSVersion.VersionString,
        };
        var registro = new StringBuilder();
        void Log(string s) { registro.AppendLine(s); progreso.Report(new Avance(0, 0, s, true)); }

        // Los datos sensibles se exportan a una carpeta temporal del PC y solo se escriben cifrados en la copia.
        string? temporal = contrasena is not null && elementos.Any(e => Proteccion.EsSensible(e.Id)) ? Proteccion.CarpetaTemporal() : null;
        int ok = 0, mal = 0, archivos = 0, faltan = 0;
        try
        {
        for (int i = 0; i < elementos.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var e = elementos[i];
            progreso.Report(new Avance(i, elementos.Count, T($"Copiando {e.Nombre}…", $"Copying {e.Nombre}…")));
            Log($"== {e.Nombre}");
            bool bien;
            try { bien = await e.CopiarAsync(temporal is not null && Proteccion.EsSensible(e.Id) ? temporal : raiz, Log, ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Log(ex.Message); bien = false; }
            if (bien) ok++; else mal++;

            // Verificación: se cuentan los archivos del origen y de la copia.
            if (bien && e.Verificar(raiz, ct) is var (origen, copiados))
            {
                archivos += copiados;
                int menos = Math.Max(0, origen - copiados);
                faltan += menos;
                Log(menos == 0
                    ? T($"Verificado: {copiados} archivos.", $"Verified: {copiados} files.")
                    : T($"Faltan {menos} de {origen} archivos (seguramente estaban en uso).", $"{menos} of {origen} files missing (probably in use)."));
            }
            m.Elementos.Add(new Manifiesto.Entrada
            {
                Id = e.Id, Nombre = e.Nombre, Destino = e.Destino, Completo = bien,
                Origen = (e as ElementoExtra)?.Origen,
            });
            m.Guardar(raiz); // se guarda tras cada paso: una copia a medias también se puede restaurar
        }
        if (temporal is not null)
        {
            progreso.Report(new Avance(elementos.Count, elementos.Count, T("Cifrando los datos protegidos…", "Encrypting protected data…")));
            Proteccion.Cifrar(temporal, raiz, contrasena!);
            m.Protegida = true;
            m.Guardar(raiz);
            Log(T("Contraseñas WiFi y clave de Windows guardadas cifradas.", "WiFi passwords and Windows key saved encrypted."));
        }
        }
        finally { Proteccion.Borrar(temporal); }
        progreso.Report(new Avance(elementos.Count, elementos.Count, T("Copia terminada.", "Backup finished.")));
        await File.WriteAllTextAsync(Path.Combine(raiz, "registro.txt"), registro.ToString(), Encoding.UTF8, CancellationToken.None);
        Registro.Escribir($"Copia en {raiz}: {ok} bien, {mal} con problemas, {archivos} archivos verificados, {faltan} sin copiar");
        return new ResultadoCopia(ok, mal, raiz, archivos, faltan, m.Protegida);
    }
}

/// <summary>Resultado de una restauración, con un resumen legible de cada elemento.</summary>
public sealed record ResultadoRestauracion(int Ok, int Fallos, List<string> Resumen)
{
    public void Deconstruct(out int ok, out int fallos) => (ok, fallos) = (Ok, Fallos);
}

public static class Restauracion
{
    /// <summary>Prefijo de las líneas del registro que van también al resumen final.</summary>
    public const string Resumen = "» ";

    /// <param name="raizProtegida">Carpeta temporal con los datos protegidos ya descifrados, si la copia los tiene.</param>
    public static async Task<ResultadoRestauracion> HacerAsync(string raiz, IReadOnlyList<Elemento> elementos, IProgress<Avance> progreso, CancellationToken ct,
                                                               string? raizProtegida = null)
    {
        var registro = new StringBuilder();
        var resumen = new List<string>();
        var detalles = new List<string>();
        void Log(string s)
        {
            if (s.StartsWith(Resumen)) { s = s[Resumen.Length..]; detalles.Add(s); }
            registro.AppendLine(s);
            progreso.Report(new Avance(0, 0, s, true));
        }
        int ok = 0, mal = 0;
        // Primero drivers y WiFi (para tener red), luego programas y al final los archivos.
        var orden = elementos.OrderBy(e => e.Id switch { "drivers" => 0, "wifi" => 1, "programas" => 3, _ => 2 }).ToList();
        for (int i = 0; i < orden.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var e = orden[i];
            progreso.Report(new Avance(i, orden.Count, T($"Restaurando {e.Nombre}…", $"Restoring {e.Nombre}…")));
            Log($"== {e.Nombre}");
            bool bien;
            detalles.Clear();
            try { bien = await e.RestaurarAsync(raizProtegida is not null && Proteccion.EsSensible(e.Id) ? raizProtegida : raiz, Log, ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Log(ex.Message); bien = false; }
            if (bien) ok++; else mal++;
            resumen.Add((bien ? "✓ " : "✗ ") + e.Nombre + (bien ? "" : T(" (mira los detalles)", " (see the details)")));
            resumen.AddRange(detalles.Select(d => "    " + d));
        }
        progreso.Report(new Avance(orden.Count, orden.Count, T("Restauración terminada.", "Restore finished.")));
        try
        {
            await File.AppendAllTextAsync(Path.Combine(raiz, $"restauracion {DateTime.Now:yyyy-MM-dd HHmm}.txt"), registro.ToString(), Encoding.UTF8, CancellationToken.None);
        }
        catch { } // la copia puede estar en un disco de solo lectura
        Registro.Escribir($"Restauración desde {raiz}: {ok} bien, {mal} con problemas");
        return new ResultadoRestauracion(ok, mal, resumen);
    }
}

/// <summary>Imagen completa del disco del sistema con wbadmin (la «copia ASR»).</summary>
public static class ImagenSistema
{
    public static long EspacioNecesario()
    {
        var c = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        return c.TotalSize - c.TotalFreeSpace;
    }

    public static bool HayImagen(string unidad) => Directory.Exists(Path.Combine(unidad, "WindowsImageBackup"));

    public static async Task<bool> CrearAsync(string unidad, IProgress<Avance> progreso, CancellationToken ct)
    {
        string destino = unidad.TrimEnd('\\');
        progreso.Report(new Avance(0, 100, T("Preparando la imagen…", "Preparing the image…")));
        int codigo = await Sistema.EjecutarAsync("wbadmin.exe", $"start backup -backupTarget:{destino} -include:C: -allCritical -quiet",
            l =>
            {
                progreso.Report(new Avance(0, 0, l, true));
                // wbadmin informa «(23%)» o «23% copied»: se aprovecha para la barra.
                var m = System.Text.RegularExpressions.Regex.Match(l, @"\(?(\d{1,3})\s?%");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int p) && p <= 100)
                    progreso.Report(new Avance(p, 100, T($"Creando la imagen… {p} %", $"Creating the image… {p} %")));
            }, ct, Sistema.Consola);
        Registro.Escribir($"wbadmin en {destino}: código {codigo}");
        return codigo == 0;
    }
}

/// <summary>Copia automática semanal con el Programador de tareas de Windows.</summary>
public static class CopiaProgramada
{
    public const string NombreTarea = "Lifeboat - copia semanal";
    public const string Argumento = "--copia-programada";

    /// <summary>La tarea ejecuta una copia del .exe guardada en %LOCALAPPDATA%\Lifeboat, para que no dependa de dónde lo descargaste.</summary>
    private static string ExeInstalado => Path.Combine(Ajustes.Carpeta, "Lifeboat.exe");

    private static string ArchivoDestino => Path.Combine(Ajustes.Carpeta, "copia-semanal.txt");

    public static string? Destino => File.Exists(ArchivoDestino) ? File.ReadAllText(ArchivoDestino).Trim() : null;

    public static async Task<bool> ActivaAsync() =>
        await Sistema.EjecutarAsync("schtasks.exe", $"/Query /TN \"{NombreTarea}\"", null, default, Sistema.Consola) == 0;

    public static async Task<(bool Ok, string Mensaje)> ActivarAsync(string destino, DayOfWeek dia, TimeSpan hora)
    {
        try
        {
            if (!string.Equals(Environment.ProcessPath, ExeInstalado, StringComparison.OrdinalIgnoreCase))
                File.Copy(Environment.ProcessPath!, ExeInstalado, true);
        }
        catch (IOException) { /* en uso por una copia en marcha: se queda la anterior */ }
        File.WriteAllText(ArchivoDestino, destino);
        string[] dias = ["SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT"];
        var salida = new StringBuilder();
        int c = await Sistema.EjecutarAsync("schtasks.exe",
            $"/Create /F /TN \"{NombreTarea}\" /SC WEEKLY /D {dias[(int)dia]} /ST {hora:hh\\:mm} /TR \"\\\"{ExeInstalado}\\\" {Argumento}\"",
            l => salida.AppendLine(l), default, Sistema.Consola);
        Registro.Escribir($"Tarea programada creada ({c}): {salida}");
        return (c == 0, salida.ToString().Trim());
    }

    public static async Task<bool> DesactivarAsync() =>
        await Sistema.EjecutarAsync("schtasks.exe", $"/Delete /F /TN \"{NombreTarea}\"", null, default, Sistema.Consola) == 0;

    /// <summary>Carpetas personales que se copian cada semana.</summary>
    public static List<Elemento> Elementos() =>
        Catalogo.Todos().Where(e => e.Grupo == Grupo.Archivos && e.Disponible).ToList();

    /// <summary>
    /// La copia semanal: siempre en la misma carpeta («Copia semanal»), solo copia lo nuevo o cambiado y no borra
    /// nada en el destino. Si el disco no está conectado, no hace nada.
    /// </summary>
    public static async Task<int> EjecutarAsync(string? destino = null)
    {
        destino ??= Destino;
        if (destino is null || !Directory.Exists(Path.GetPathRoot(destino)))
        {
            Registro.Escribir("Copia semanal: el destino no está disponible, se omite.");
            return 0;
        }
        string raiz = Path.Combine(destino, "Lifeboat", "Copia semanal");
        Directory.CreateDirectory(raiz);
        int fallos = 0;
        var m = Manifiesto.Leer(raiz) ?? new Manifiesto { Equipo = Environment.MachineName, Usuario = Environment.UserName };
        m.Fecha = DateTime.Now;
        m.Elementos.Clear();
        foreach (var e in Elementos())
        {
            bool ok = await e.CopiarAsync(raiz, _ => { }, default);
            if (!ok) fallos++;
            m.Elementos.Add(new Manifiesto.Entrada { Id = e.Id, Nombre = e.Nombre, Destino = e.Destino, Completo = ok });
        }
        await Herramientas.ExportarProgramasAsync(Path.Combine(raiz, @"Sistema\Programas"), _ => { }, default);
        m.Elementos.Add(new Manifiesto.Entrada { Id = "programas", Nombre = T("Lista de programas", "List of programs"), Destino = @"Sistema\Programas", Completo = true });
        m.Guardar(raiz);
        Registro.Escribir($"Copia semanal en {raiz}: {fallos} con problemas");
        return fallos == 0 ? 0 : 1;
    }
}
