using Lifeboat.Nucleo;
using Xunit;

namespace Lifeboat.Pruebas;

public sealed class PruebasCopia : IDisposable
{
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), "lifeboat-pruebas-" + Guid.NewGuid().ToString("N")[..8]);

    public PruebasCopia() => Directory.CreateDirectory(_tmp);

    public void Dispose()
    {
        try { Directory.Delete(_tmp, true); } catch { }
    }

    private sealed class SinProgreso : IProgress<Avance> { public void Report(Avance value) { } }

    private string CrearCarpeta(string nombre)
    {
        string c = Path.Combine(_tmp, nombre);
        Directory.CreateDirectory(Path.Combine(c, "sub"));
        File.WriteAllText(Path.Combine(c, "nota.txt"), "hola");
        File.WriteAllText(Path.Combine(c, "sub", "datos.csv"), "a;b\n1;2");
        Directory.CreateDirectory(Path.Combine(c, "node_modules"));
        File.WriteAllText(Path.Combine(c, "node_modules", "basura.js"), "x");
        return c;
    }

    [Fact]
    public async Task La_copia_guarda_la_carpeta_y_el_manifiesto()
    {
        string origen = CrearCarpeta("Proyecto");
        string destino = Path.Combine(_tmp, "Disco");
        var extra = Catalogo.Extra(origen);

        var (ok, mal, raiz) = await Copia.HacerAsync(destino, [extra], new SinProgreso(), default);

        Assert.Equal(1, ok);
        Assert.Equal(0, mal);
        Assert.True(File.Exists(Path.Combine(raiz, extra.Destino, "nota.txt")));
        Assert.True(File.Exists(Path.Combine(raiz, extra.Destino, "sub", "datos.csv")));
        Assert.False(Directory.Exists(Path.Combine(raiz, extra.Destino, "node_modules")));
        var m = Manifiesto.Leer(raiz)!;
        Assert.Single(m.Elementos);
        Assert.Equal(origen, m.Elementos[0].Origen);
        Assert.True(m.Elementos[0].Completo);
    }

    [Fact]
    public async Task La_restauracion_devuelve_lo_borrado_sin_pisar_lo_nuevo()
    {
        string origen = CrearCarpeta("Fotos");
        string destino = Path.Combine(_tmp, "Disco");
        var (_, _, raiz) = await Copia.HacerAsync(destino, [Catalogo.Extra(origen)], new SinProgreso(), default);

        // Se pierde un archivo y otro cambia después de la copia.
        File.Delete(Path.Combine(origen, "sub", "datos.csv"));
        File.WriteAllText(Path.Combine(origen, "nota.txt"), "versión nueva");
        File.SetLastWriteTime(Path.Combine(origen, "nota.txt"), DateTime.Now.AddMinutes(5));

        var elementos = Manifiesto.Leer(raiz)!.ElementosRestaurables();
        var (ok, mal) = await Restauracion.HacerAsync(raiz, elementos, new SinProgreso(), default);

        Assert.Equal(1, ok);
        Assert.Equal(0, mal);
        Assert.Equal("a;b\n1;2", File.ReadAllText(Path.Combine(origen, "sub", "datos.csv")));
        Assert.Equal("versión nueva", File.ReadAllText(Path.Combine(origen, "nota.txt")));
    }

    [Fact]
    public async Task Los_datos_del_sistema_se_guardan()
    {
        var elementos = Catalogo.Todos().Where(e => e.Id is "windows" or "programas").ToList();
        var (ok, _, raiz) = await Copia.HacerAsync(Path.Combine(_tmp, "Disco"), elementos, new SinProgreso(), default);

        Assert.True(ok >= 1);
        Assert.Contains("Windows", File.ReadAllText(Path.Combine(raiz, @"Sistema\Windows\windows.txt")));
        Assert.True(File.Exists(Path.Combine(raiz, @"Sistema\Programas\todos-los-programas.csv")));
    }

    [Fact]
    public async Task La_copia_se_verifica_contando_archivos()
    {
        string origen = CrearCarpeta("Trabajos");
        var r = await Copia.HacerAsync(Path.Combine(_tmp, "Disco"), [Catalogo.Extra(origen)], new SinProgreso(), default);

        Assert.Equal(2, r.Archivos); // node_modules se excluye
        Assert.Equal(0, r.Faltan);
        Assert.False(r.Protegida);
    }

    [Fact]
    public async Task Con_contrasena_la_clave_de_Windows_no_queda_en_claro()
    {
        var windows = Catalogo.Todos().Where(e => e.Id == "windows").ToList();
        var r = await Copia.HacerAsync(Path.Combine(_tmp, "Disco"), windows, new SinProgreso(), default, "secreto123");

        Assert.True(r.Protegida);
        Assert.True(Proteccion.HayProtegido(r.Carpeta));
        Assert.False(File.Exists(Path.Combine(r.Carpeta, @"Sistema\Windows\windows.txt")));
        Assert.True(Manifiesto.Leer(r.Carpeta)!.Protegida);

        string descifrada = Proteccion.Descifrar(r.Carpeta, "secreto123");
        try { Assert.Contains("Windows", File.ReadAllText(Path.Combine(descifrada, @"Sistema\Windows\windows.txt"))); }
        finally { Proteccion.Borrar(descifrada); }
    }

    [Fact]
    public void Una_contrasena_incorrecta_no_descifra()
    {
        string datos = Path.Combine(_tmp, "datos");
        Directory.CreateDirectory(datos);
        File.WriteAllText(Path.Combine(datos, "clave.txt"), "ABCDE-12345");
        string copia = Path.Combine(_tmp, "copia");
        Directory.CreateDirectory(copia);
        Proteccion.Cifrar(datos, copia, "correcta");

        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => Proteccion.Descifrar(copia, "otra"));
        Assert.DoesNotContain("ABCDE", File.ReadAllText(Path.Combine(copia, Proteccion.Archivo), System.Text.Encoding.Latin1));
    }

    [Fact]
    public async Task La_comprobacion_detecta_una_copia_incompleta()
    {
        string origen = CrearCarpeta("Apuntes");
        var extra = Catalogo.Extra(origen);
        var r = await Copia.HacerAsync(Path.Combine(_tmp, "Disco"), [extra], new SinProgreso(), default);
        Assert.Empty(Manifiesto.Comprobar(r.Carpeta));

        Directory.Delete(Path.Combine(r.Carpeta, extra.Destino), true);
        Assert.Single(Manifiesto.Comprobar(r.Carpeta));
        Assert.Single(Manifiesto.Comprobar(Path.Combine(_tmp, "no-existe")));
    }

    [Fact]
    public async Task La_restauracion_devuelve_un_resumen()
    {
        string origen = CrearCarpeta("Musica");
        var r = await Copia.HacerAsync(Path.Combine(_tmp, "Disco"), [Catalogo.Extra(origen)], new SinProgreso(), default);
        var res = await Restauracion.HacerAsync(r.Carpeta, Manifiesto.Leer(r.Carpeta)!.ElementosRestaurables(), new SinProgreso(), default);
        Assert.Equal("✓ Musica", res.Resumen[0]);
    }

    [Fact]
    public void Lee_los_programas_de_winget()
    {
        string json = Path.Combine(_tmp, "w.json");
        File.WriteAllText(json, """{"Sources":[{"Packages":[{"PackageIdentifier":"Mozilla.Firefox"},{"PackageIdentifier":"7zip.7zip"}]}]}""");
        Assert.Equal(["Mozilla.Firefox", "7zip.7zip"], Herramientas.IdsWinget(json));
    }

    [Fact]
    public void Las_rutas_del_perfil_se_adaptan_al_usuario_actual()
    {
        string perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string otros = Path.GetDirectoryName(perfil)!;
        Assert.Equal(Path.Combine(perfil, @"Proyectos\web"), ElementoExtra.AdaptarRuta(Path.Combine(otros, @"UsuarioViejo\Proyectos\web")));
        Assert.Equal(@"E:\Juegos", ElementoExtra.AdaptarRuta(@"E:\Juegos"));
    }

    [Fact]
    public void El_catalogo_tiene_identificadores_unicos()
    {
        var ids = Catalogo.Todos().Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}
