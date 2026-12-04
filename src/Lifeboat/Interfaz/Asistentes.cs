using System.Diagnostics;
using Lifeboat.Nucleo;
using static Lifeboat.Nucleo.Idioma;

namespace Lifeboat.Interfaz;

/// <summary>Selector de unidad o carpeta de destino.</summary>
internal sealed class SelectorDestino : FlowLayoutPanel
{
    private readonly ComboBox _unidades = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, Margin = new Padding(0, 0, 8, 0) };
    private string? _carpetaElegida;

    public event Action? Cambio;

    public SelectorDestino()
    {
        AutoSize = true;
        WrapContents = false;
        BackColor = Estilo.Fondo;
        Margin = new Padding(0, 0, 0, 6);
        var otra = Estilo.Boton(T("Otra carpeta…", "Other folder…"), false);
        otra.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = T("Elige dónde guardar", "Choose where to save"), UseDescriptionForTitle = true };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            _carpetaElegida = d.SelectedPath;
            Recargar();
            _unidades.SelectedIndex = 0;
        };
        Controls.Add(_unidades);
        Controls.Add(otra);
        _unidades.SelectedIndexChanged += (_, _) => Cambio?.Invoke();
        Recargar();
    }

    private void Recargar()
    {
        _unidades.Items.Clear();
        if (_carpetaElegida is not null) _unidades.Items.Add(new Opcion(_carpetaElegida, _carpetaElegida));
        foreach (var d in Sistema.UnidadesDestino()) _unidades.Items.Add(new Opcion(d.RootDirectory.FullName, Sistema.Describir(d)));
        if (_unidades.Items.Count == 0) _unidades.Items.Add(new Opcion(null, T("Conecta un disco externo o elige una carpeta", "Connect an external drive or choose a folder")));
        // Por defecto, la unidad extraíble con más espacio.
        var mejor = Sistema.UnidadesDestino().OrderByDescending(d => d.DriveType == DriveType.Removable).ThenByDescending(d => d.AvailableFreeSpace).FirstOrDefault();
        int idx = mejor is null ? 0 : _unidades.Items.Cast<Opcion>().ToList().FindIndex(o => o.Ruta == mejor.RootDirectory.FullName);
        _unidades.SelectedIndex = _carpetaElegida is not null ? 0 : Math.Max(0, idx);
    }

    public string? Ruta => (_unidades.SelectedItem as Opcion)?.Ruta;

    public long Libre
    {
        get
        {
            try { return Ruta is null ? 0 : new DriveInfo(Path.GetPathRoot(Ruta)!).AvailableFreeSpace; }
            catch { return 0; }
        }
    }

    public void Activar(bool valor) { foreach (Control c in Controls) c.Enabled = valor; }

    private sealed record Opcion(string? Ruta, string Texto)
    {
        public override string ToString() => Texto;
    }
}

// ============================================================================ 1. Copia

internal sealed class DialogoCopia : DialogoBase
{
    private readonly SelectorDestino _destino = new();
    private readonly ListaElementos _lista = new(Ancho, 215);
    private readonly CheckBox _proteger = new()
    {
        Text = T("Proteger las contraseñas WiFi y la clave de Windows con una contraseña", "Protect WiFi passwords and the Windows key with a password"),
        AutoSize = true, Checked = true, Margin = new Padding(0, 2, 0, 4),
    };
    private readonly TextBox _clave = new() { UseSystemPasswordChar = true, Width = 200, Margin = new Padding(0, 0, 8, 0), PlaceholderText = T("Contraseña", "Password") };
    private readonly TextBox _clave2 = new() { UseSystemPasswordChar = true, Width = 200, PlaceholderText = T("Repetir contraseña", "Repeat password") };
    private readonly Label _resumen = new() { AutoSize = true, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(Ancho, 0) };
    private readonly Button _empezar = Estilo.Boton(T("Empezar copia", "Start backup"), true);
    private readonly Button _carpeta = Estilo.Boton(T("Añadir otra carpeta…", "Add another folder…"), false);
    private readonly PanelProgreso _progreso = new(Ancho);
    private readonly Button _abrir = Estilo.Boton(T("Abrir la copia", "Open the backup"), false);
    private string? _hecha;

    public DialogoCopia() : base(T("Copia antes de formatear", "Backup before reinstalling"))
    {
        Titulo(T("1. ¿Dónde la guardo?", "1. Where should I save it?"));
        Parrafo(T("Mejor en un disco externo o USB: lo que esté en el disco C: se borrará al formatear.",
                  "Preferably on an external drive or USB stick: everything on drive C: is erased when reinstalling."), true);
        Agregar(_destino);

        Titulo(T("2. ¿Qué quieres salvar?", "2. What do you want to save?"));
        Agregar(_lista);
        _carpeta.Margin = new Padding(0, 6, 0, 0);
        _carpeta.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = T("Elige una carpeta que también quieras salvar", "Choose another folder to save"), UseDescriptionForTitle = true };
            if (d.ShowDialog(this) == DialogResult.OK) _lista.Agregar(Catalogo.Extra(d.SelectedPath));
        };
        Agregar(_carpeta);
        Agregar(_resumen);

        Titulo(T("3. Proteger los datos sensibles", "3. Protect sensitive data"));
        Parrafo(T("Sin contraseña, quien encuentre el disco puede leer tus claves WiFi y la de Windows. Si la olvidas, solo se pierden esos datos: tus archivos se recuperan igual.",
                  "Without a password, anyone who finds the drive can read your WiFi and Windows keys. If you forget it, only that data is lost: your files can still be restored."), true);
        Agregar(_proteger);
        var claves = Agregar(new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Estilo.Fondo });
        claves.Controls.Add(_clave);
        claves.Controls.Add(_clave2);
        _proteger.CheckedChanged += (_, _) => _clave.Enabled = _clave2.Enabled = _proteger.Checked;

        var botones = Agregar(new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0), BackColor = Estilo.Fondo });
        _empezar.Click += async (_, _) => await EmpezarAsync();
        _abrir.Visible = false;
        _abrir.Click += (_, _) => { if (_hecha is not null) Process.Start("explorer.exe", $"\"{_hecha}\""); };
        botones.Controls.Add(_empezar);
        botones.Controls.Add(_abrir);
        Agregar(_progreso);

        bool admin = Sistema.EsAdministrador();
        _lista.Cargar(Catalogo.Todos().Where(e => e.Disponible), true,
            e => e.Id == "drivers" && !admin ? (false, T("Necesita abrir Lifeboat como administrador", "Requires opening Lifeboat as administrator")) : (true, null));
        _lista.Cambio += ActualizarResumen;
        _destino.Cambio += ActualizarResumen;
    }

    private void ActualizarResumen()
    {
        long total = _lista.TamanoMarcado, libre = _destino.Libre;
        string tam = Sistema.Bytes(total) + (_lista.Midiendo ? T(" (calculando…)", " (measuring…)") : "");
        bool cabe = Cabe();
        _resumen.ForeColor = cabe ? Estilo.TextoSuave : Estilo.Rojo;
        _resumen.Text = T($"Tamaño aproximado: {tam}. Libre en el destino: {Sistema.Bytes(libre)}.", $"Approximate size: {tam}. Free at destination: {Sistema.Bytes(libre)}.")
                        + (cabe ? "" : T(" No cabe: elige otro disco o desmarca algo.", " It won't fit: choose another drive or untick something."));
        _empezar.Enabled = EnMarcha is null && _destino.Ruta is not null && _lista.Marcados.Any();
    }

    private bool Cabe() => _destino.Ruta is null || _destino.Libre == 0 || _lista.TamanoMarcado < _destino.Libre;

    private async Task EmpezarAsync()
    {
        var elementos = _lista.Marcados.ToList();
        string destino = _destino.Ruta!;

        // Comprobar el espacio antes de empezar, en vez de fallar a mitad.
        if (!Cabe() && MessageBox.Show(this,
                T($"La copia ocupa unos {Sistema.Bytes(_lista.TamanoMarcado)} y en el destino solo hay {Sistema.Bytes(_destino.Libre)} libres. Elige otro disco o desmarca algo.\n\n¿Empezar de todos modos?",
                  $"The backup takes about {Sistema.Bytes(_lista.TamanoMarcado)} and the destination only has {Sistema.Bytes(_destino.Libre)} free. Choose another drive or untick something.\n\nStart anyway?"),
                "Lifeboat", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        string? contrasena = null;
        if (_proteger.Checked && elementos.Any(e => Proteccion.EsSensible(e.Id)))
        {
            string? error = _clave.Text.Length < Proteccion.LongitudMinima
                ? T($"La contraseña debe tener al menos {Proteccion.LongitudMinima} caracteres.", $"The password must be at least {Proteccion.LongitudMinima} characters long.")
                : _clave.Text != _clave2.Text ? T("Las dos contraseñas no coinciden.", "The two passwords do not match.") : null;
            if (error is not null)
            {
                MessageBox.Show(this, error, "Lifeboat", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _clave.Focus();
                return;
            }
            contrasena = _clave.Text;
        }
        if (Path.GetPathRoot(destino)!.Equals(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)
            && MessageBox.Show(this, T("Vas a guardar la copia en el disco del sistema (C:). Si formateas ese disco, la copia se perderá. ¿Continuar de todos modos?",
                                       "You are saving the backup on the system drive (C:). If you reinstall on that drive, the backup will be lost. Continue anyway?"),
                               "Lifeboat", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        EnMarcha = new CancellationTokenSource();
        _empezar.Enabled = _carpeta.Enabled = _lista.Enabled = _proteger.Enabled = _clave.Enabled = _clave2.Enabled = false;
        _destino.Activar(false);
        _progreso.Empezar(T("Empezando…", "Starting…"));
        try
        {
            var r = await Copia.HacerAsync(destino, elementos, _progreso.Progreso, EnMarcha.Token, contrasena);
            _hecha = r.Carpeta;
            _abrir.Visible = true;
            string verificada = r.Faltan == 0
                ? T($"Copia verificada: {r.Archivos:N0} archivos.", $"Backup verified: {r.Archivos:N0} files.")
                : T($"{r.Archivos:N0} archivos copiados; faltan {r.Faltan:N0} que estaban en uso (mira los detalles).", $"{r.Archivos:N0} files copied; {r.Faltan:N0} were in use and are missing (see the details).");
            bool bien = r.Fallos == 0 && r.Faltan == 0;
            _progreso.Terminar((r.Fallos == 0
                ? T("¡Copia terminada! ", "Backup finished! ")
                : T($"Copia terminada con {r.Fallos} aviso(s). ", $"Backup finished with {r.Fallos} warning(s). ")) + verificada
                + (r.Protegida ? T(" Datos sensibles cifrados.", " Sensitive data encrypted.") : "")
                + T($" Guardada en {r.Carpeta}", $" Saved in {r.Carpeta}"), bien);
        }
        catch (OperationCanceledException) { _progreso.Terminar(T("Copia cancelada.", "Backup cancelled."), false); }
        catch (Exception ex) { _progreso.Terminar(ex.Message, false); }
        finally
        {
            EnMarcha = null;
            _empezar.Text = T("Hacer otra copia", "Make another backup");
            _carpeta.Enabled = _lista.Enabled = _proteger.Enabled = true;
            _clave.Enabled = _clave2.Enabled = _proteger.Checked;
            _destino.Activar(true);
            ActualizarResumen();
        }
    }
}

// ============================================================================ 2. Restaurar

internal sealed class DialogoRestaurar : DialogoBase
{
    private readonly ComboBox _copias = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, Margin = new Padding(0, 0, 8, 0) };
    private readonly ListaElementos _lista = new(Ancho, 280);
    private readonly Label _avisos = new() { AutoSize = true, ForeColor = Estilo.Ambar, MaximumSize = new Size(Ancho, 0), Margin = new Padding(0, 6, 0, 0) };
    private readonly Button _empezar = Estilo.Boton(T("Restaurar", "Restore"), true);
    private readonly PanelProgreso _progreso = new(Ancho);
    private string? _raiz;

    public DialogoRestaurar() : base(T("Restaurar en un Windows nuevo", "Restore on a new Windows"))
    {
        Titulo(T("1. Elige la copia", "1. Choose the backup"));
        Parrafo(T("Conecta el disco donde hiciste la copia. Lifeboat busca las copias automáticamente.",
                  "Connect the drive where you made the backup. Lifeboat finds backups automatically."), true);
        var fila = Agregar(new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Estilo.Fondo });
        var buscar = Estilo.Boton(T("Buscar en otra carpeta…", "Look in another folder…"), false);
        buscar.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = T("Elige la carpeta de la copia (la que contiene lifeboat.json)", "Choose the backup folder (the one containing lifeboat.json)"), UseDescriptionForTitle = true };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            var m = Manifiesto.Leer(d.SelectedPath);
            if (m is null)
            {
                MessageBox.Show(this, T("Esa carpeta no es una copia de Lifeboat.", "That folder is not a Lifeboat backup."), "Lifeboat", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _copias.Items.Insert(0, new OpcionCopia(d.SelectedPath, m));
            _copias.SelectedIndex = 0;
        };
        fila.Controls.Add(_copias);
        fila.Controls.Add(buscar);

        Titulo(T("2. ¿Qué quieres recuperar?", "2. What do you want to get back?"));
        Agregar(_lista);
        Agregar(_avisos);
        Parrafo(T("No se borra nada: si en este PC ya hay una versión más nueva de un archivo, se conserva.",
                  "Nothing is deleted: if this PC already has a newer version of a file, it is kept."), true).Margin = new Padding(0, 6, 0, 0);

        _empezar.Margin = new Padding(0, 10, 0, 0);
        _empezar.Click += async (_, _) => await EmpezarAsync();
        Agregar(_empezar);
        Agregar(_progreso);

        _copias.SelectedIndexChanged += (_, _) => CargarCopia();
        _lista.Cambio += Revisar;
        foreach (var (ruta, m) in Manifiesto.Buscar()) _copias.Items.Add(new OpcionCopia(ruta, m));
        if (_copias.Items.Count > 0) _copias.SelectedIndex = 0;
        else
        {
            _copias.Items.Add(T("No encuentro copias: conecta el disco o búscala", "No backups found: connect the drive or browse"));
            _copias.SelectedIndex = 0;
        }
        Revisar();
    }

    private void CargarCopia()
    {
        if (_copias.SelectedItem is not OpcionCopia o)
        {
            _raiz = null;
            _problemas = [];
            _lista.Cargar([], false);
            return;
        }
        _raiz = o.Ruta;
        bool admin = Sistema.EsAdministrador();
        bool protegida = Proteccion.HayProtegido(o.Ruta);
        var elementos = o.M.ElementosRestaurables()
            .Where(e => Directory.Exists(Path.Combine(o.Ruta, e.Destino)) || (protegida && Proteccion.EsSensible(e.Id))).ToList();
        _lista.Cargar(elementos, false, e =>
            e.Id == "drivers" && !admin ? (false, T("Necesita abrir Lifeboat como administrador", "Requires opening Lifeboat as administrator")) : (true, null));
        _problemas = Manifiesto.Comprobar(o.Ruta);
        Revisar();
    }

    private List<string> _problemas = [];

    private void Revisar()
    {
        var avisos = _problemas.Concat(_lista.Marcados.Select(e => e.AvisoRestaurar).Where(a => a is not null)!).Distinct().ToList();
        _avisos.Text = string.Join("\n", avisos.Select(a => "• " + a));
        _avisos.Visible = avisos.Count > 0;
        _empezar.Enabled = EnMarcha is null && _raiz is not null && _lista.Marcados.Any();
    }

    private async Task EmpezarAsync()
    {
        var elementos = _lista.Marcados.ToList();
        string? descifrada = null;
        if (Proteccion.HayProtegido(_raiz!) && elementos.Any(e => Proteccion.EsSensible(e.Id)))
        {
            descifrada = await PedirContrasenaAsync();
            if (descifrada is null) return;
        }
        EnMarcha = new CancellationTokenSource();
        _empezar.Enabled = _copias.Enabled = _lista.Enabled = false;
        _progreso.Empezar(T("Empezando…", "Starting…"));
        try
        {
            var r = await Restauracion.HacerAsync(_raiz!, elementos, _progreso.Progreso, EnMarcha.Token, descifrada);
            int mal = r.Fallos;
            _progreso.Terminar(mal == 0
                ? T("¡Listo! Reinicia el PC para terminar.", "Done! Restart the PC to finish.")
                : T($"Terminado con {mal} aviso(s). Revisa los detalles; puedes volver a restaurar solo lo que falló.",
                    $"Finished with {mal} warning(s). Check the details; you can restore just what failed again."), mal == 0);
            MessageBox.Show(this, string.Join("\n", r.Resumen) + "\n\n" + (mal == 0 ? T("Reinicia el PC para terminar.", "Restart the PC to finish.") : T("Puedes volver a restaurar solo lo que falló.", "You can restore just what failed again.")),
                T("Resumen de la restauración", "Restore summary"), MessageBoxButtons.OK, mal == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (OperationCanceledException) { _progreso.Terminar(T("Restauración cancelada.", "Restore cancelled."), false); }
        catch (Exception ex) { _progreso.Terminar(ex.Message, false); }
        finally
        {
            Proteccion.Borrar(descifrada);
            EnMarcha = null;
            _copias.Enabled = _lista.Enabled = true;
            Revisar();
        }
    }

    /// <summary>Pide la contraseña de la copia hasta que sea correcta. Devuelve la carpeta descifrada o null si se cancela.</summary>
    private async Task<string?> PedirContrasenaAsync()
    {
        string? error = null;
        while (true)
        {
            using var d = new DialogoContrasena(error);
            if (d.ShowDialog(this) != DialogResult.OK) return null;
            UseWaitCursor = true;
            try { return await Task.Run(() => Proteccion.Descifrar(_raiz!, d.Contrasena)); }
            catch (System.Security.Cryptography.CryptographicException) { error = T("Contraseña incorrecta. Prueba otra vez.", "Wrong password. Try again."); }
            finally { UseWaitCursor = false; }
        }
    }

    private sealed record OpcionCopia(string Ruta, Manifiesto M)
    {
        public override string ToString() => $"{M.Fecha:dd/MM/yyyy HH:mm} · {M.Equipo} · {Path.GetPathRoot(Ruta)?.TrimEnd('\\')}";
    }
}

/// <summary>Ventana pequeña que pide la contraseña de una copia protegida.</summary>
internal sealed class DialogoContrasena : DialogoBase
{
    private readonly TextBox _clave = new() { UseSystemPasswordChar = true, Width = 260 };

    public string Contrasena => _clave.Text;

    public DialogoContrasena(string? error) : base(T("Copia protegida", "Protected backup"))
    {
        Parrafo(T("Esta copia guarda las contraseñas WiFi y la clave de Windows cifradas. Escribe la contraseña que pusiste al hacerla.",
                  "This backup keeps WiFi passwords and the Windows key encrypted. Enter the password you set when you made it."));
        if (error is not null) Agregar(new Label { Text = error, AutoSize = true, ForeColor = Estilo.Rojo, Margin = new Padding(0, 0, 0, 6) });
        Agregar(_clave);
        var botones = Agregar(new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0), BackColor = Estilo.Fondo });
        var aceptar = Estilo.Boton(T("Aceptar", "OK"), true);
        var cancelar = Estilo.Boton(T("Cancelar", "Cancel"), false);
        aceptar.DialogResult = DialogResult.OK;
        cancelar.DialogResult = DialogResult.Cancel;
        botones.Controls.Add(aceptar);
        botones.Controls.Add(cancelar);
        AcceptButton = aceptar;
        CancelButton = cancelar;
    }
}

// ============================================================================ 3. Imagen

internal sealed class DialogoImagen : DialogoBase
{
    private readonly ComboBox _unidad = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly Label _info = new() { AutoSize = true, MaximumSize = new Size(Ancho, 0), Margin = new Padding(0, 6, 0, 0) };
    private readonly Button _empezar = Estilo.Boton(T("Crear imagen", "Create image"), true);
    private readonly PanelProgreso _progreso = new(Ancho);

    public DialogoImagen() : base(T("Imagen completa del sistema", "Full system image"))
    {
        Parrafo(T("Crea una copia exacta del disco C: con todo: Windows, programas, juegos y archivos. Si el disco se rompe o Windows deja de arrancar, puedes dejar el PC exactamente como estaba.",
                  "Creates an exact copy of drive C: with everything: Windows, programs, games and files. If the drive fails or Windows stops booting, you can get the PC back exactly as it was."));
        Parrafo(T("Usa la herramienta oficial de Windows (wbadmin). Tarda entre 20 minutos y un par de horas.",
                  "It uses the official Windows tool (wbadmin). It takes from 20 minutes to a couple of hours."), true);

        Titulo(T("Disco donde guardarla", "Drive to save it on"));
        Agregar(_unidad);
        Agregar(_info);

        if (!Sistema.EsAdministrador())
        {
            var b = Agregar(Estilo.Boton(T("Abrir como administrador para crear la imagen", "Open as administrator to create the image"), true));
            b.Margin = new Padding(0, 12, 0, 0);
            b.Click += (_, _) => { if (Sistema.ReabrirComoAdministrador("--imagen")) Application.Exit(); };
            _empezar.Visible = false;
        }
        _empezar.Margin = new Padding(0, 12, 0, 0);
        _empezar.Click += async (_, _) => await EmpezarAsync();
        Agregar(_empezar);
        Agregar(_progreso);

        Titulo(T("¿Cómo se recupera?", "How do I restore it?"));
        Parrafo(T("1. Conecta el disco con la imagen.\n2. Arranca desde un USB de instalación de Windows › «Reparar el equipo» › Solucionar problemas › Recuperación de imagen del sistema.\n   (Si Windows aún arranca: Configuración › Sistema › Recuperación › Inicio avanzado.)\n3. Elige la imagen más reciente y sigue los pasos.",
                  "1. Connect the drive with the image.\n2. Boot from a Windows installation USB › «Repair your computer» › Troubleshoot › System Image Recovery.\n   (If Windows still boots: Settings › System › Recovery › Advanced startup.)\n3. Pick the most recent image and follow the steps."), true);

        foreach (var d in Sistema.UnidadesDestino().Where(d => d.DriveFormat == "NTFS" && d.DriveType != DriveType.Network))
            _unidad.Items.Add(new Unidad(d));
        if (_unidad.Items.Count == 0) _unidad.Items.Add(T("Conecta un disco externo formateado en NTFS", "Connect an external drive formatted as NTFS"));
        _unidad.SelectedIndexChanged += (_, _) => Revisar();
        _unidad.SelectedIndex = 0;
    }

    private void Revisar()
    {
        if (_unidad.SelectedItem is not Unidad u)
        {
            _info.Text = "";
            _empezar.Enabled = false;
            return;
        }
        long necesario = ImagenSistema.EspacioNecesario();
        bool cabe = u.D.AvailableFreeSpace > necesario * 1.05 || ImagenSistema.HayImagen(u.D.Name);
        _info.ForeColor = cabe ? Estilo.TextoSuave : Estilo.Rojo;
        _info.Text = T($"Ocupado en C: {Sistema.Bytes(necesario)} · Libre en {u.D.Name.TrimEnd('\\')} {Sistema.Bytes(u.D.AvailableFreeSpace)}",
                       $"Used on C: {Sistema.Bytes(necesario)} · Free on {u.D.Name.TrimEnd('\\')} {Sistema.Bytes(u.D.AvailableFreeSpace)}")
                     + (ImagenSistema.HayImagen(u.D.Name) ? T(". Ya hay una imagen: se sustituirá por la nueva.", ". There is already an image: it will be replaced.") : "")
                     + (cabe ? "" : T(". Puede que no haya espacio suficiente.", ". There may not be enough space."));
        _empezar.Enabled = EnMarcha is null;
    }

    private async Task EmpezarAsync()
    {
        var u = (Unidad)_unidad.SelectedItem!;
        EnMarcha = new CancellationTokenSource();
        _empezar.Enabled = _unidad.Enabled = false;
        _progreso.Empezar(T("Creando la imagen… puedes seguir usando el PC.", "Creating the image… you can keep using the PC."));
        try
        {
            bool ok = await ImagenSistema.CrearAsync(u.D.Name, _progreso.Progreso, EnMarcha.Token);
            _progreso.Terminar(ok ? T($"¡Imagen creada en {u.D.Name}WindowsImageBackup!", $"Image created in {u.D.Name}WindowsImageBackup!")
                                  : T("wbadmin no pudo crear la imagen. Mira los detalles.", "wbadmin could not create the image. See the details."), ok);
        }
        catch (OperationCanceledException) { _progreso.Terminar(T("Cancelado.", "Cancelled."), false); }
        finally
        {
            EnMarcha = null;
            _unidad.Enabled = true;
            Revisar();
        }
    }

    private sealed record Unidad(DriveInfo D)
    {
        public override string ToString() => Sistema.Describir(D);
    }
}

// ============================================================================ 4. Semanal

internal sealed class DialogoSemanal : DialogoBase
{
    private readonly CheckBox _activa = new() { Text = T("Hacer una copia automática cada semana", "Make an automatic backup every week"), AutoSize = true, Font = Estilo.Negrita };
    private readonly SelectorDestino _destino = new();
    private readonly ComboBox _dia = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly DateTimePicker _hora = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 80, Value = DateTime.Today.AddHours(20) };
    private readonly Label _estado = new() { AutoSize = true, MaximumSize = new Size(Ancho, 0), Margin = new Padding(0, 8, 0, 0) };
    private readonly Button _guardar = Estilo.Boton(T("Guardar", "Save"), true);
    private readonly Button _ahora = Estilo.Boton(T("Copiar ahora", "Back up now"), false);

    public DialogoSemanal() : base(T("Copia automática semanal", "Automatic weekly backup"))
    {
        Parrafo(T("Cada semana, Lifeboat copia tus documentos, escritorio, imágenes, vídeos, música, descargas y partidas al disco que elijas. Solo copia lo nuevo o cambiado y nunca borra nada del disco de copia: si borras algo por error, seguirá allí.",
                  "Every week, Lifeboat copies your documents, desktop, pictures, videos, music, downloads and saved games to the drive you choose. It only copies new or changed files and never deletes anything from the backup drive: if you delete something by mistake, it will still be there."));
        Parrafo(T("Si ese día el disco no está conectado, no pasa nada: se copiará la próxima vez.",
                  "If the drive is not connected that day, nothing happens: it will be copied next time."), true);
        Agregar(_activa).Margin = new Padding(0, 8, 0, 6);
        Agregar(_destino);
        var fila = Agregar(new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Estilo.Fondo });
        fila.Controls.Add(new Label { Text = T("Día", "Day"), AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        fila.Controls.Add(_dia);
        fila.Controls.Add(new Label { Text = T("Hora", "Time"), AutoSize = true, Margin = new Padding(14, 6, 6, 0) });
        fila.Controls.Add(_hora);
        var cultura = new System.Globalization.CultureInfo(Espanol ? "es-ES" : "en-US");
        string[] nombres = Espanol ? ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"] : cultura.DateTimeFormat.DayNames;
        foreach (var d in nombres) _dia.Items.Add(d);
        _dia.SelectedIndex = 0;
        Agregar(_estado);
        var botones = Agregar(new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0), BackColor = Estilo.Fondo });
        botones.Controls.Add(_guardar);
        botones.Controls.Add(_ahora);
        _guardar.Click += async (_, _) => await GuardarAsync();
        _ahora.Click += async (_, _) => await AhoraAsync();
        _activa.CheckedChanged += (_, _) => { _destino.Activar(_activa.Checked); _dia.Enabled = _hora.Enabled = _activa.Checked; };
        Shown += async (_, _) =>
        {
            _activa.Checked = await CopiaProgramada.ActivaAsync();
            _destino.Activar(_activa.Checked); _dia.Enabled = _hora.Enabled = _activa.Checked;
            MostrarEstado();
        };
    }

    private void MostrarEstado()
    {
        string? d = CopiaProgramada.Destino;
        _estado.ForeColor = Estilo.TextoSuave;
        _estado.Text = _activa.Checked && d is not null
            ? T($"Activada. Las copias se guardan en {Path.Combine(d, "Lifeboat", "Copia semanal")}", $"On. Backups are saved in {Path.Combine(d, "Lifeboat", "Copia semanal")}")
            : T("Desactivada.", "Off.");
    }

    private async Task GuardarAsync()
    {
        _guardar.Enabled = false;
        try
        {
            if (_activa.Checked)
            {
                if (_destino.Ruta is null) return;
                var (ok, msg) = await CopiaProgramada.ActivarAsync(_destino.Ruta, (DayOfWeek)_dia.SelectedIndex, _hora.Value.TimeOfDay);
                if (!ok) MessageBox.Show(this, msg, "Lifeboat", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else await CopiaProgramada.DesactivarAsync();
            MostrarEstado();
            _estado.ForeColor = Estilo.Verde;
            _estado.Text = "✓ " + _estado.Text;
        }
        finally { _guardar.Enabled = true; }
    }

    private async Task AhoraAsync()
    {
        string? destino = _activa.Checked ? _destino.Ruta : CopiaProgramada.Destino ?? _destino.Ruta;
        if (destino is null) return;
        _ahora.Enabled = false;
        _estado.ForeColor = Estilo.TextoSuave;
        _estado.Text = T("Copiando… puede tardar si es la primera vez.", "Copying… it can take a while the first time.");
        UseWaitCursor = true;
        int r = await Task.Run(() => CopiaProgramada.EjecutarAsync(destino));
        UseWaitCursor = false;
        _ahora.Enabled = true;
        _estado.ForeColor = r == 0 ? Estilo.Verde : Estilo.Ambar;
        _estado.Text = r == 0 ? T($"✓ Copia hecha en {Path.Combine(destino, "Lifeboat", "Copia semanal")}", $"✓ Backup done in {Path.Combine(destino, "Lifeboat", "Copia semanal")}")
                              : T("Copia hecha con avisos: mira el registro.", "Backup done with warnings: check the log.");
    }
}

// ============================================================================ Guía

internal sealed class DialogoGuia : DialogoBase
{
    public DialogoGuia() : base(T("Cómo reinstalar Windows paso a paso", "How to reinstall Windows step by step"))
    {
        string[] pasos = Espanol
            ?
            [
                "1. Haz la «Copia antes de formatear» en un disco externo o USB.",
                "2. Opcional: crea también la «Imagen completa del sistema», por si algo sale mal.",
                "3. Crea un USB de instalación con la herramienta oficial de Microsoft (busca «Descargar Windows 11» o «Media Creation Tool»).",
                "4. Arranca el PC desde el USB e instala Windows. Desconecta antes el disco de la copia para no borrarlo por error.",
                "5. Cuando estés en el Windows nuevo, conecta a Internet, conecta el disco de la copia y abre Lifeboat.",
                "6. Pulsa «Restaurar», elige la copia y deja que lo devuelva todo (drivers, WiFi, programas y archivos).",
                "7. Reinicia. Los programas que no se pudieron instalar solos están en «todos-los-programas.csv» de la copia.",
            ]
            :
            [
                "1. Make the «Backup before reinstalling» on an external drive or USB stick.",
                "2. Optional: also create the «Full system image», in case something goes wrong.",
                "3. Create an installation USB with Microsoft's official tool (search «Download Windows 11» or «Media Creation Tool»).",
                "4. Boot the PC from the USB and install Windows. Unplug the backup drive first so you don't erase it by mistake.",
                "5. On the new Windows, go online, connect the backup drive and open Lifeboat.",
                "6. Press «Restore», pick the backup and let it bring everything back (drivers, WiFi, programs and files).",
                "7. Restart. Programs that could not be installed automatically are listed in «todos-los-programas.csv» in the backup.",
            ];
        foreach (var p in pasos) Parrafo(p);
        var cerrar = Estilo.Boton(T("Entendido", "Got it"), true);
        cerrar.Margin = new Padding(0, 10, 0, 0);
        cerrar.Click += (_, _) => Close();
        Agregar(cerrar);
        AcceptButton = CancelButton = cerrar;
    }
}
