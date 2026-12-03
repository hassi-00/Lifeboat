using System.Diagnostics;
using Lifeboat.Nucleo;
using static Lifeboat.Nucleo.Idioma;

namespace Lifeboat.Interfaz;

internal sealed class VentanaPrincipal : Form
{
    private const int Ancho = 520;
    private readonly Label _estadoSemanal = new();

    public VentanaPrincipal(string? abrir)
    {
        Text = "Lifeboat";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        BackColor = Estilo.Fondo;
        Font = Estilo.Normal;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(20, 16, 20, 14);

        var pila = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, BackColor = Estilo.Fondo };
        Controls.Add(pila);

        // Cabecera
        var cab = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 12) };
        cab.Controls.Add(new PictureBox { Image = Estilo.Imagen("app.png"), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(48, 48), Margin = new Padding(0, 0, 12, 0) }, 0, 0);
        var tit = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        tit.Controls.Add(new Label { Text = "Lifeboat", Font = Estilo.Titulo, ForeColor = Estilo.Texto, AutoSize = true, Margin = Padding.Empty });
        tit.Controls.Add(new Label
        {
            Text = T("Salva tus archivos, programas y ajustes antes de formatear,\ny déjalo todo igual en el Windows nuevo.",
                     "Save your files, programs and settings before reinstalling,\nand get everything back on the new Windows."),
            Font = Estilo.Subtitulo, ForeColor = Estilo.TextoSuave, AutoSize = true, Margin = Padding.Empty,
        });
        cab.Controls.Add(tit, 1, 0);
        pila.Controls.Add(cab);

        // Aviso de permisos
        if (!Sistema.EsAdministrador())
        {
            var aviso = new Tarjeta { Width = Ancho, Margin = new Padding(0, 0, 0, 10), Fondo = Color.FromArgb(255, 251, 235), ColorBorde = Color.FromArgb(253, 230, 138) };
            var fila = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, BackColor = Color.FromArgb(255, 251, 235) };
            fila.Controls.Add(new Label
            {
                Text = T("Para copiar drivers, contraseñas WiFi y crear la imagen del sistema hacen falta permisos de administrador.",
                         "Copying drivers, WiFi passwords and creating the system image need administrator permissions."),
                AutoSize = true, MaximumSize = new Size(Ancho - 190, 0), Margin = new Padding(0, 4, 10, 0), BackColor = Color.FromArgb(255, 251, 235),
            });
            var b = Estilo.Boton(T("Abrir como administrador", "Open as administrator"), false);
            b.Click += (_, _) => { if (Sistema.ReabrirComoAdministrador()) Close(); };
            fila.Controls.Add(b);
            aviso.Controls.Add(fila);
            pila.Controls.Add(aviso);
        }

        pila.Controls.Add(Opcion("1", T("Copia antes de formatear", "Backup before reinstalling"),
            T("Guarda en un disco externo tus documentos, fotos, navegadores, redes WiFi, drivers y la lista de tus programas.",
              "Saves your documents, photos, browsers, WiFi networks, drivers and the list of your programs to an external drive."),
            T("Hacer copia", "Back up"), true, () => Abrir(new DialogoCopia())));

        pila.Controls.Add(Opcion("2", T("Restaurar en un Windows nuevo", "Restore on a new Windows"),
            T("Después de reinstalar, devuelve todo a su sitio y vuelve a instalar tus programas automáticamente.",
              "After reinstalling, puts everything back and reinstalls your programs automatically."),
            T("Restaurar", "Restore"), false, () => Abrir(new DialogoRestaurar())));

        pila.Controls.Add(Opcion("3", T("Imagen completa del sistema", "Full system image"),
            T("Una copia exacta del disco C: (Windows, programas y archivos) para recuperar el PC si el disco se rompe.",
              "An exact copy of drive C: (Windows, programs and files) to recover the PC if the drive fails."),
            T("Crear imagen", "Create image"), false, () => Abrir(new DialogoImagen())));

        var semanal = Opcion("4", T("Copia automática semanal", "Automatic weekly backup"),
            T("Copia tus carpetas personales cada semana a un disco, sin que tengas que acordarte.",
              "Copies your personal folders to a drive every week, without you having to remember."),
            T("Configurar", "Set up"), false, () => { Abrir(new DialogoSemanal()); _ = ActualizarSemanalAsync(); });
        _estadoSemanal.AutoSize = true;
        _estadoSemanal.Font = Estilo.Pequena;
        _estadoSemanal.Dock = DockStyle.Top;
        _estadoSemanal.ForeColor = Estilo.TextoSuave;
        semanal.Controls.Add(_estadoSemanal);
        _estadoSemanal.BringToFront();
        pila.Controls.Add(semanal);

        var pie = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        var guia = new LinkLabel { Text = T("Guía: cómo reinstalar Windows paso a paso", "Guide: how to reinstall Windows step by step"), AutoSize = true, LinkColor = Estilo.Azul, Margin = new Padding(0, 0, 14, 0) };
        guia.LinkClicked += (_, _) => { using var d = new DialogoGuia(); d.ShowDialog(this); };
        var reg = new LinkLabel { Text = T("Ver registro", "View log"), AutoSize = true, LinkColor = Estilo.Azul, Margin = new Padding(0, 0, 14, 0) };
        reg.LinkClicked += (_, _) => { if (File.Exists(Registro.Ruta)) Process.Start(new ProcessStartInfo(Registro.Ruta) { UseShellExecute = true }); };
        pie.Controls.Add(guia);
        pie.Controls.Add(reg);
        pie.Controls.Add(new Label { Text = "v" + Application.ProductVersion.Split('+')[0], AutoSize = true, ForeColor = Estilo.Gris, Font = Estilo.Pequena, Margin = new Padding(0, 1, 0, 0) });
        pila.Controls.Add(pie);

        Shown += async (_, _) =>
        {
            await ActualizarSemanalAsync();
            switch (abrir)
            {
                case "--copia": Abrir(new DialogoCopia()); break;
                case "--restaurar": Abrir(new DialogoRestaurar()); break;
                case "--imagen": Abrir(new DialogoImagen()); break;
            }
        };
    }

    private Tarjeta Opcion(string numero, string titulo, string texto, string boton, bool principal, Action accion)
    {
        var t = new Tarjeta { Width = Ancho, Margin = new Padding(0, 0, 0, 10) };
        var tabla = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Top, BackColor = Estilo.Tarjeta };
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var num = new Numero { Text = numero, Margin = new Padding(0, 2, 12, 0) };
        var textos = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Estilo.Tarjeta };
        textos.Controls.Add(new Label { Text = titulo, Font = Estilo.Negrita, ForeColor = Estilo.Texto, AutoSize = true, Margin = new Padding(0, 0, 0, 2) });
        textos.Controls.Add(new Label { Text = texto, ForeColor = Estilo.TextoSuave, AutoSize = true, MaximumSize = new Size(Ancho - 210, 0), Margin = Padding.Empty });
        var b = Estilo.Boton(boton, principal);
        b.Anchor = AnchorStyles.Right;
        b.Margin = new Padding(10, 0, 0, 0);
        b.Click += (_, _) => accion();
        tabla.Controls.Add(num, 0, 0);
        tabla.Controls.Add(textos, 1, 0);
        tabla.Controls.Add(b, 2, 0);
        t.Controls.Add(tabla);
        return t;
    }

    private void Abrir(Form f)
    {
        using (f) f.ShowDialog(this);
    }

    private async Task ActualizarSemanalAsync()
    {
        bool activa = await CopiaProgramada.ActivaAsync();
        _estadoSemanal.Padding = new Padding(42, 6, 0, 0);
        _estadoSemanal.Text = activa
            ? T($"● Activada: se copia en {CopiaProgramada.Destino}", $"● On: copying to {CopiaProgramada.Destino}")
            : T("○ Desactivada", "○ Off");
        _estadoSemanal.ForeColor = activa ? Estilo.Verde : Estilo.TextoSuave;
    }
}

/// <summary>Círculo con el número de paso.</summary>
internal sealed class Numero : Control
{
    public Numero()
    {
        DoubleBuffered = true;
        Size = new Size(30, 30);
        BackColor = Estilo.Tarjeta;
        Font = Estilo.Negrita;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Color.FromArgb(225, 239, 254));
        e.Graphics.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Estilo.Azul, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
