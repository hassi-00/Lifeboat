using System.Text;
using System.Text.Json;
using static Lifeboat.Nucleo.Idioma;

namespace Lifeboat.Nucleo;

public enum Grupo { Archivos, Aplicaciones, Sistema, Extra }

/// <summary>
/// Algo que se puede salvar y devolver: una carpeta (Documentos, el perfil de Chrome…) o un dato del
/// sistema (redes WiFi, drivers, lista de programas…).
/// </summary>
public abstract class Elemento
{
    public required string Id { get; init; }
    public required string Nombre { get; init; }
    public required string Descripcion { get; init; }
    public Grupo Grupo { get; init; }
    public bool PorDefecto { get; init; } = true;

    /// <summary>Necesita permisos de administrador para copiarse completo.</summary>
    public bool NecesitaAdmin { get; init; }

    /// <summary>Carpeta de la copia donde se guarda, relativa a la raíz de la copia.</summary>
    public required string Destino { get; init; }

    /// <summary>Si existe algo que copiar en este PC.</summary>
    public abstract bool Disponible { get; }

    /// <summary>Tamaño aproximado en bytes (puede tardar).</summary>
    public abstract long Medir(CancellationToken ct);

    public abstract Task<bool> CopiarAsync(string raizCopia, Action<string> log, CancellationToken ct);

    public abstract Task<bool> RestaurarAsync(string raizCopia, Action<string> log, CancellationToken ct);

    /// <summary>Aviso que hay que mostrar antes de restaurar (p. ej. cerrar el navegador).</summary>
    public virtual string? AvisoRestaurar => null;

    /// <summary>Archivos en el origen y en la copia, para comprobar que no falta nada. null si no se puede contar.</summary>
    public virtual (int Origen, int Copia)? Verificar(string raizCopia, CancellationToken ct) => null;

    public override string ToString() => Nombre;
}

/// <summary>Una carpeta que se copia tal cual (sin borrar nada en el destino).</summary>
public sealed class ElementoCarpeta : Elemento
{
    public required Func<string?> Ruta { get; init; }
    public string[] Excluir { get; init; } = [];
    public string? Proceso { get; init; }
    /// <summary>Aviso que se añade al resumen tras restaurar.</summary>
    public string? NotaRestaurar { get; init; }

    public override bool Disponible => Ruta() is { } r && Directory.Exists(r);

    public override long Medir(CancellationToken ct) =>
        Ruta() is { } r && Directory.Exists(r) ? Sistema.Tamano(r, Excluir.ToHashSet(StringComparer.OrdinalIgnoreCase), ct) : 0;

    public override Task<bool> CopiarAsync(string raiz, Action<string> log, CancellationToken ct)
    {
        string origen = Ruta()!;
        return Sistema.RobocopyAsync(origen, Path.Combine(raiz, Destino), Excluir, false, log, ct);
    }

    public override async Task<bool> RestaurarAsync(string raiz, Action<string> log, CancellationToken ct)
    {
        string? destino = Ruta();
        string origen = Path.Combine(raiz, Destino);
        if (destino is null || !Directory.Exists(origen)) return false;
        if (Proceso is not null && System.Diagnostics.Process.GetProcessesByName(Proceso).Length > 0)
        {
            log(T($"{Nombre}: está abierto; ciérralo y vuelve a restaurar este elemento.", $"{Nombre} is open; close it and restore this item again."));
            return false;
        }
        Directory.CreateDirectory(destino);
        // /XO: si en el PC ya hay una versión más nueva de un archivo, no se pisa.
        bool ok = await Sistema.RobocopyAsync(origen, destino, null, true, log, ct);
        if (ok && NotaRestaurar is not null) log(Restauracion.Resumen + NotaRestaurar);
        return ok;
    }

    public override (int Origen, int Copia)? Verificar(string raiz, CancellationToken ct) =>
        Ruta() is { } r ? (Sistema.Contar(r, Excluir, ct).Archivos, Sistema.Contar(Path.Combine(raiz, Destino), null, ct).Archivos) : null;

    public override string? AvisoRestaurar =>
        Proceso is null ? null : T($"Cierra {Nombre} antes de restaurar.", $"Close {Nombre} before restoring.");
}

/// <summary>Carpeta elegida por el usuario. Se restaura en la misma ruta (adaptada al usuario actual).</summary>
public sealed class ElementoExtra : Elemento
{
    public required string Origen { get; init; }
    private static readonly string[] Excluir = ["node_modules", ".venv", "__pycache__"];

    public override bool Disponible => Directory.Exists(Origen);
    public override long Medir(CancellationToken ct) => Directory.Exists(Origen) ? Sistema.Tamano(Origen, null, ct) : 0;

    public override Task<bool> CopiarAsync(string raiz, Action<string> log, CancellationToken ct) =>
        Sistema.RobocopyAsync(Origen, Path.Combine(raiz, Destino), Excluir, false, log, ct);

    public override (int Origen, int Copia)? Verificar(string raiz, CancellationToken ct) =>
        (Sistema.Contar(Origen, Excluir, ct).Archivos, Sistema.Contar(Path.Combine(raiz, Destino), null, ct).Archivos);

    public override Task<bool> RestaurarAsync(string raiz, Action<string> log, CancellationToken ct) =>
        Sistema.RobocopyAsync(Path.Combine(raiz, Destino), AdaptarRuta(Origen), null, true, log, ct);

    /// <summary>C:\Users\Antiguo\X → C:\Users\Actual\X, por si el usuario nuevo se llama distinto.</summary>
    public static string AdaptarRuta(string ruta)
    {
        string perfiles = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))!;
        if (ruta.StartsWith(perfiles + "\\", StringComparison.OrdinalIgnoreCase))
        {
            string resto = ruta[(perfiles.Length + 1)..];
            int barra = resto.IndexOf('\\');
            string tras = barra < 0 ? "" : resto[barra..];
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + tras;
        }
        return ruta;
    }
}

/// <summary>Datos del sistema que se guardan con herramientas de Windows.</summary>
public sealed class ElementoSistema : Elemento
{
    public required Func<string, Action<string>, CancellationToken, Task<bool>> Copiar { get; init; }
    public required Func<string, Action<string>, CancellationToken, Task<bool>> Restaurar { get; init; }
    public long Estimado { get; init; }
    public Func<bool>? HayAlgo { get; init; }
    public string? Aviso { get; init; }

    public override bool Disponible => HayAlgo?.Invoke() ?? true;
    public override long Medir(CancellationToken ct) => Estimado;
    public override Task<bool> CopiarAsync(string raiz, Action<string> log, CancellationToken ct) => Copiar(Path.Combine(raiz, Destino), log, ct);
    public override Task<bool> RestaurarAsync(string raiz, Action<string> log, CancellationToken ct) => Restaurar(Path.Combine(raiz, Destino), log, ct);
    public override string? AvisoRestaurar => Aviso;
}

/// <summary>Lista de todo lo que Lifeboat sabe salvar.</summary>
public static class Catalogo
{
    private static readonly string Perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    private static readonly string[] Cachés =
        ["Cache", "Code Cache", "GPUCache", "CacheStorage", "ScriptCache", "Service Worker", "GrShaderCache", "ShaderCache",
         "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "Crashpad", "component_crx_cache", "optimization_guide_model_store", "Safe Browsing"];

    private static readonly string[] Basura = ["node_modules", ".venv", "__pycache__", ".git\\objects\\pack"];

    public static List<Elemento> Todos()
    {
        var lista = new List<Elemento>
        {
            Carpeta("documentos", T("Documentos", "Documents"), T("Tus documentos de Word, PDF, trabajos…", "Your Word files, PDFs, work…"),
                () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"Archivos\Documentos"),
            Carpeta("escritorio", T("Escritorio", "Desktop"), T("Lo que tienes en el escritorio", "Everything on your desktop"),
                () => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), @"Archivos\Escritorio"),
            Carpeta("imagenes", T("Imágenes", "Pictures"), T("Fotos y capturas", "Photos and screenshots"),
                () => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), @"Archivos\Imagenes"),
            Carpeta("videos", T("Vídeos", "Videos"), T("Vídeos y grabaciones", "Videos and recordings"),
                () => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), @"Archivos\Videos"),
            Carpeta("musica", T("Música", "Music"), T("Tu música", "Your music"),
                () => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), @"Archivos\Musica"),
            Carpeta("descargas", T("Descargas", "Downloads"), T("La carpeta de descargas", "Your downloads folder"),
                () => Sistema.CarpetaConocida(Sistema.Descargas), @"Archivos\Descargas", porDefecto: true),
            Carpeta("partidas", T("Partidas guardadas", "Saved games"), T("Partidas de los juegos que las guardan en tu perfil", "Saves from games that keep them in your profile"),
                () => Sistema.CarpetaConocida(Sistema.PartidasGuardadas), @"Archivos\Partidas guardadas"),
            Carpeta("ssh", T("Claves SSH", "SSH keys"), T("Carpeta .ssh (para programadores)", ".ssh folder (for developers)"),
                () => Path.Combine(Perfil, ".ssh"), @"Archivos\.ssh"),

            Navegador("chrome", "Google Chrome", Path.Combine(Local, @"Google\Chrome\User Data"), @"Aplicaciones\Chrome", "chrome", true),
            Navegador("edge", "Microsoft Edge", Path.Combine(Local, @"Microsoft\Edge\User Data"), @"Aplicaciones\Edge", "msedge", true),
            Navegador("firefox", "Mozilla Firefox", Path.Combine(Roaming, @"Mozilla\Firefox"), @"Aplicaciones\Firefox", "firefox", false),
            Navegador("brave", "Brave", Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"), @"Aplicaciones\Brave", "brave", true),

            new ElementoSistema
            {
                Id = "programas", Grupo = Grupo.Sistema, Destino = @"Sistema\Programas", Estimado = 200_000,
                Nombre = T("Lista de programas", "List of programs"),
                Descripcion = T("Para reinstalarlos solos después (con winget)", "To reinstall them automatically afterwards (with winget)"),
                Copiar = Herramientas.ExportarProgramasAsync, Restaurar = Herramientas.ImportarProgramasAsync,
                Aviso = T("Se descargarán e instalarán los programas; puede tardar bastante.", "Programs will be downloaded and installed; it can take a while."),
            },
            new ElementoSistema
            {
                Id = "wifi", Grupo = Grupo.Sistema, Destino = @"Sistema\WiFi", Estimado = 50_000, NecesitaAdmin = true,
                Nombre = T("Redes WiFi y contraseñas", "WiFi networks and passwords"),
                Descripcion = T("Para conectarte sin volver a escribirlas", "So you don't have to type them again"),
                Copiar = Herramientas.ExportarWifiAsync, Restaurar = Herramientas.ImportarWifiAsync,
            },
            new ElementoSistema
            {
                Id = "drivers", Grupo = Grupo.Sistema, Destino = @"Sistema\Drivers", Estimado = 1_500_000_000, NecesitaAdmin = true,
                Nombre = T("Drivers", "Drivers"),
                Descripcion = T("Controladores de tu hardware (tarjeta de red, sonido…)", "Your hardware drivers (network, sound…)"),
                Copiar = Herramientas.ExportarDriversAsync, Restaurar = Herramientas.InstalarDriversAsync,
            },
            new ElementoSistema
            {
                Id = "windows", Grupo = Grupo.Sistema, Destino = @"Sistema\Windows", Estimado = 10_000,
                Nombre = T("Datos de Windows", "Windows details"),
                Descripcion = T("Clave de producto, versión y configuración de red", "Product key, version and network settings"),
                Copiar = Herramientas.GuardarInfoWindowsAsync, Restaurar = Herramientas.DejarInfoWindows,
            },
        };
        return lista;
    }

    public static ElementoExtra Extra(string ruta)
    {
        string nombre = Path.GetFileName(ruta.TrimEnd('\\'));
        if (string.IsNullOrEmpty(nombre)) nombre = ruta.Replace(":", "").Replace("\\", "");
        string id = "extra:" + ruta;
        return new ElementoExtra
        {
            Id = id, Grupo = Grupo.Extra, Origen = ruta, PorDefecto = true,
            Nombre = nombre, Descripcion = ruta,
            Destino = Path.Combine("Extra", Limpio(nombre) + "-" + Math.Abs(StringComparer.OrdinalIgnoreCase.GetHashCode(ruta) % 10000)),
        };
    }

    private static string Limpio(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) sb.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
        return sb.ToString();
    }

    private static ElementoCarpeta Carpeta(string id, string nombre, string desc, Func<string?> ruta, string destino, bool porDefecto = true) => new()
    {
        Id = id, Nombre = nombre, Descripcion = desc, Grupo = Grupo.Archivos, Ruta = ruta, Destino = destino,
        Excluir = Basura, PorDefecto = porDefecto,
    };

    /// <summary>
    /// Chrome, Edge y Brave cifran las contraseñas con una clave de Windows (DPAPI) ligada al usuario y a esa
    /// instalación: tras reinstalar no se pueden leer. Firefox las guarda con su propia clave y sí se recuperan.
    /// </summary>
    private static ElementoCarpeta Navegador(string id, string nombre, string ruta, string destino, string proceso, bool contrasenasLigadas) => new()
    {
        Id = id, Nombre = nombre, Grupo = Grupo.Aplicaciones, Ruta = () => ruta, Destino = destino, Proceso = proceso,
        Descripcion = contrasenasLigadas
            ? T("Marcadores, historial y extensiones. Las contraseñas no: inicia sesión en el navegador para sincronizarlas",
                "Bookmarks, history and extensions. Not passwords: sign in to the browser to sync them")
            : T("Marcadores, contraseñas guardadas, historial y extensiones", "Bookmarks, saved passwords, history and extensions"),
        NotaRestaurar = contrasenasLigadas
            ? T($"{nombre}: las contraseñas guardadas no se pueden recuperar al reinstalar Windows. Inicia sesión en el navegador para sincronizarlas.",
                $"{nombre}: saved passwords cannot be recovered after reinstalling Windows. Sign in to the browser to sync them.")
            : null,
        Excluir = Cachés,
    };
}

// ------------------------------------------------------------------------- manifiesto

/// <summary>Archivo lifeboat.json que describe una copia.</summary>
public sealed class Manifiesto
{
    public const string Archivo = "lifeboat.json";

    public string Version { get; set; } = "1";
    public DateTime Fecha { get; set; }
    public string Equipo { get; set; } = "";
    public string Usuario { get; set; } = "";
    public string Windows { get; set; } = "";
    /// <summary>Las contraseñas WiFi y la clave de Windows están cifradas en protegido.lifeboat.</summary>
    public bool Protegida { get; set; }
    public List<Entrada> Elementos { get; set; } = [];

    public sealed class Entrada
    {
        public string Id { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Destino { get; set; } = "";
        public string? Origen { get; set; }
        public bool Completo { get; set; }
    }

    private static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true };

    public void Guardar(string raiz) => File.WriteAllText(Path.Combine(raiz, Archivo), JsonSerializer.Serialize(this, Opciones));

    public static Manifiesto? Leer(string raiz)
    {
        try { return JsonSerializer.Deserialize<Manifiesto>(File.ReadAllText(Path.Combine(raiz, Archivo))); }
        catch { return null; }
    }

    /// <summary>Problemas de una copia que conviene saber antes de restaurar. Lista vacía si está bien.</summary>
    public static List<string> Comprobar(string raiz)
    {
        var m = Leer(raiz);
        if (m is null) return [T("Falta «lifeboat.json» o está dañado: esta carpeta no es una copia válida.", "«lifeboat.json» is missing or damaged: this folder is not a valid backup.")];
        var problemas = new List<string>();
        if (m.Elementos.Count == 0) problemas.Add(T("La copia está vacía.", "The backup is empty."));
        foreach (var e in m.Elementos)
        {
            bool cifrado = m.Protegida && Proteccion.EsSensible(e.Id);
            if (!cifrado && !Directory.Exists(Path.Combine(raiz, e.Destino)))
                problemas.Add(T($"{e.Nombre}: no está en la copia (puede que se moviera o borrara).", $"{e.Nombre}: missing from the backup (it may have been moved or deleted)."));
            else if (!e.Completo)
                problemas.Add(T($"{e.Nombre}: se copió con problemas; puede que falte algo.", $"{e.Nombre}: copied with problems; something may be missing."));
        }
        if (m.Protegida && !Proteccion.PareceValido(raiz))
            problemas.Add(T("Las contraseñas WiFi y la clave de Windows cifradas faltan o están dañadas.", "The encrypted WiFi passwords and Windows key are missing or damaged."));
        return problemas;
    }

    /// <summary>Elementos de esta copia, enlazados con el catálogo para saber cómo restaurarlos.</summary>
    public List<Elemento> ElementosRestaurables()
    {
        var catalogo = Catalogo.Todos().ToDictionary(e => e.Id);
        var lista = new List<Elemento>();
        foreach (var e in Elementos)
        {
            if (e.Id.StartsWith("extra:") && e.Origen is not null)
            {
                var x = Catalogo.Extra(e.Origen);
                lista.Add(new ElementoExtra { Id = x.Id, Grupo = Grupo.Extra, Origen = e.Origen, Nombre = x.Nombre, Descripcion = ElementoExtra.AdaptarRuta(e.Origen), Destino = e.Destino });
            }
            else if (catalogo.TryGetValue(e.Id, out var c)) lista.Add(c);
        }
        return lista;
    }

    /// <summary>Busca copias de Lifeboat en la raíz de todas las unidades (carpeta «Lifeboat»).</summary>
    public static List<(string Ruta, Manifiesto M)> Buscar()
    {
        var res = new List<(string, Manifiesto)>();
        foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            string carpeta = Path.Combine(d.RootDirectory.FullName, "Lifeboat");
            if (!Directory.Exists(carpeta)) continue;
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(carpeta))
                    if (Leer(sub) is { } m) res.Add((sub, m));
            }
            catch { }
        }
        return res.OrderByDescending(r => r.Item2.Fecha).ToList();
    }
}
