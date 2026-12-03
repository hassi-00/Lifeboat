using Lifeboat.Nucleo;
using static Lifeboat.Nucleo.Idioma;

namespace Lifeboat.Interfaz;

/// <summary>Ventana de asistente: fija, con el estilo de la app y una pila de controles.</summary>
internal abstract class DialogoBase : Form
{
    protected const int Ancho = 500;

    protected readonly FlowLayoutPanel Pila = new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        Dock = DockStyle.Fill,
        BackColor = Estilo.Fondo,
    };

    protected DialogoBase(string titulo)
    {
        Text = titulo;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        BackColor = Estilo.Fondo;
        Font = Estilo.Normal;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(20, 14, 20, 16);
        Controls.Add(Pila);
    }

    protected Label Titulo(string texto) => Agregar(new Label { Text = texto, Font = Estilo.Negrita, ForeColor = Estilo.Texto, AutoSize = true, Margin = new Padding(0, 8, 0, 4) });

    protected Label Parrafo(string texto, bool suave = false) => Agregar(new Label
    {
        Text = texto, AutoSize = true, MaximumSize = new Size(Ancho, 0), ForeColor = suave ? Estilo.TextoSuave : Estilo.Texto, Margin = new Padding(0, 0, 0, 6),
    });

    protected T Agregar<T>(T c) where T : Control
    {
        Pila.Controls.Add(c);
        return c;
    }

    /// <summary>Mientras hay una operación en marcha, cerrar pide confirmación y la cancela.</summary>
    protected CancellationTokenSource? EnMarcha;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (EnMarcha is not null && !EnMarcha.IsCancellationRequested)
        {
            if (MessageBox.Show(this, T("Hay una operación en marcha. ¿Cancelarla y cerrar?", "An operation is running. Cancel it and close?"),
                    "Lifeboat", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            EnMarcha.Cancel();
        }
        base.OnFormClosing(e);
    }
}

/// <summary>Barra de progreso, texto del paso actual y detalles plegables.</summary>
internal sealed class PanelProgreso : FlowLayoutPanel
{
    private readonly Label _texto = new() { AutoSize = true, Font = Estilo.Negrita, ForeColor = Estilo.Texto, Margin = new Padding(0, 0, 0, 6) };
    private readonly ProgressBar _barra = new() { Height = 10, Margin = new Padding(0, 0, 0, 6) };
    private readonly TextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 150, Visible = false,
        BackColor = Color.White, Font = new Font("Consolas", 8.5f), Margin = new Padding(0, 4, 0, 0),
    };
    private readonly LinkLabel _detalles = new() { AutoSize = true, LinkColor = Estilo.Azul, Text = T("Ver detalles", "Show details") };

    public PanelProgreso(int ancho)
    {
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        AutoSize = true;
        BackColor = Estilo.Fondo;
        Margin = new Padding(0, 10, 0, 0);
        _barra.Width = ancho;
        _log.Width = ancho;
        _texto.MaximumSize = new Size(ancho, 0);
        _detalles.LinkClicked += (_, _) =>
        {
            _log.Visible = !_log.Visible;
            _detalles.Text = _log.Visible ? T("Ocultar detalles", "Hide details") : T("Ver detalles", "Show details");
        };
        Controls.Add(_texto);
        Controls.Add(_barra);
        Controls.Add(_detalles);
        Controls.Add(_log);
        Visible = false;
    }

    public IProgress<Avance> Progreso => new Progress<Avance>(a =>
    {
        if (a.EsLog)
        {
            _log.AppendText(a.Texto + Environment.NewLine);
            return;
        }
        _texto.Text = a.Texto;
        if (a.Total > 0)
        {
            _barra.Style = ProgressBarStyle.Continuous;
            _barra.Maximum = a.Total;
            _barra.Value = Math.Min(a.Paso, a.Total);
        }
    });

    public void Empezar(string texto)
    {
        Visible = true;
        _texto.Text = texto;
        _texto.ForeColor = Estilo.Texto;
        _barra.Style = ProgressBarStyle.Marquee;
        _log.Clear();
    }

    public void Terminar(string texto, bool bien)
    {
        _texto.Text = texto;
        _texto.ForeColor = bien ? Estilo.Verde : Estilo.Ambar;
        _barra.Style = ProgressBarStyle.Continuous;
        _barra.Value = _barra.Maximum;
        if (!bien && !_log.Visible) _detalles.Text = T("Ver detalles (hubo avisos)", "Show details (there were warnings)");
    }
}

/// <summary>Lista de casillas de elementos con su descripción y tamaño.</summary>
internal sealed class ListaElementos : Panel
{
    private readonly FlowLayoutPanel _filas = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Estilo.Tarjeta, Padding = new Padding(8, 6, 8, 6) };
    private readonly List<(Elemento E, CheckBox C, Label Info)> _items = [];
    private readonly int _ancho;
    private CancellationTokenSource? _medicion;

    public event Action? Cambio;

    public ListaElementos(int ancho, int alto)
    {
        _ancho = ancho;
        Size = new Size(ancho, alto);
        AutoScroll = true;
        BackColor = Estilo.Tarjeta;
        BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_filas);
    }

    public IEnumerable<Elemento> Marcados => _items.Where(i => i.C.Checked && i.C.Enabled).Select(i => i.E);

    public long TamanoMarcado => _items.Where(i => i.C.Checked && i.C.Enabled && i.Info.Tag is long).Sum(i => (long)i.Info.Tag!);

    public bool Midiendo => _items.Any(i => i.C.Checked && i.C.Enabled && i.Info.Tag is null);

    public void Cargar(IEnumerable<Elemento> elementos, bool medir, Func<Elemento, (bool Activo, string? Motivo)>? permitido = null)
    {
        _medicion?.Cancel();
        _filas.Controls.Clear();
        _items.Clear();
        Grupo? grupo = null;
        foreach (var e in elementos)
        {
            if (e.Grupo != grupo)
            {
                grupo = e.Grupo;
                _filas.Controls.Add(new Label
                {
                    Text = grupo switch
                    {
                        Grupo.Archivos => T("TUS ARCHIVOS", "YOUR FILES"),
                        Grupo.Aplicaciones => T("NAVEGADORES", "BROWSERS"),
                        Grupo.Sistema => T("SISTEMA", "SYSTEM"),
                        _ => T("OTRAS CARPETAS", "OTHER FOLDERS"),
                    },
                    Font = new Font(Estilo.Pequena, FontStyle.Bold), ForeColor = Estilo.Gris, AutoSize = true,
                    Margin = new Padding(0, _items.Count == 0 ? 0 : 8, 0, 2), BackColor = Estilo.Tarjeta,
                });
            }
            var (activo, motivo) = permitido?.Invoke(e) ?? (true, null);
            var c = new CheckBox
            {
                Text = e.Nombre, AutoSize = true, Checked = e.PorDefecto && activo, Enabled = activo,
                Margin = new Padding(0, 2, 0, 0), BackColor = Estilo.Tarjeta, Font = Estilo.Normal,
            };
            var info = new Label
            {
                Text = motivo ?? e.Descripcion + (medir ? " · " + T("calculando…", "measuring…") : ""),
                AutoSize = true, MaximumSize = new Size(_ancho - 60, 0), ForeColor = motivo is null ? Estilo.TextoSuave : Estilo.Ambar,
                Font = Estilo.Pequena, Margin = new Padding(18, 0, 0, 2), BackColor = Estilo.Tarjeta,
            };
            if (!medir) info.Tag = 0L;
            c.CheckedChanged += (_, _) => Cambio?.Invoke();
            _filas.Controls.Add(c);
            _filas.Controls.Add(info);
            _items.Add((e, c, info));
        }
        if (medir) _ = MedirAsync();
        Cambio?.Invoke();
    }

    public void Agregar(Elemento e)
    {
        var todos = _items.Select(i => i.E).Append(e).ToList();
        var marcados = _items.ToDictionary(i => i.E.Id, i => i.C.Checked);
        Cargar(todos, true);
        foreach (var i in _items) if (marcados.TryGetValue(i.E.Id, out bool m)) i.C.Checked = m;
    }

    private async Task MedirAsync()
    {
        var cts = _medicion = new CancellationTokenSource();
        foreach (var (e, _, info) in _items.ToList())
        {
            if (cts.IsCancellationRequested) return;
            long t;
            try { t = await Task.Run(() => e.Medir(cts.Token), cts.Token); }
            catch (OperationCanceledException) { return; }
            if (info.IsDisposed) return;
            info.Tag = t;
            if (info.ForeColor != Estilo.Ambar)
                info.Text = e.Descripcion + " · " + (e is ElementoSistema ? "~" : "") + Sistema.Bytes(t);
            Cambio?.Invoke();
        }
    }

    protected override void Dispose(bool disposing)
    {
        _medicion?.Cancel();
        base.Dispose(disposing);
    }
}
