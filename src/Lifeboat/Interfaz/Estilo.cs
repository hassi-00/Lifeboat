using System.Drawing.Drawing2D;
using System.Reflection;

namespace Lifeboat.Interfaz;

/// <summary>Colores, fuentes e imágenes compartidos por toda la interfaz.</summary>
internal static class Estilo
{
    public static readonly Color Fondo = Color.FromArgb(246, 247, 249);
    public static readonly Color Tarjeta = Color.White;
    public static readonly Color Borde = Color.FromArgb(226, 229, 234);
    public static readonly Color Texto = Color.FromArgb(17, 24, 39);
    public static readonly Color TextoSuave = Color.FromArgb(100, 108, 122);
    public static readonly Color Azul = Color.FromArgb(37, 99, 235);
    public static readonly Color Verde = Color.FromArgb(22, 163, 74);
    public static readonly Color Ambar = Color.FromArgb(217, 119, 6);
    public static readonly Color Rojo = Color.FromArgb(220, 38, 38);
    public static readonly Color Gris = Color.FromArgb(156, 163, 175);

    public static readonly Font Titulo = new("Segoe UI Semibold", 15f);
    public static readonly Font Subtitulo = new("Segoe UI", 9f);
    public static readonly Font Normal = new("Segoe UI", 9.5f);
    public static readonly Font Negrita = new("Segoe UI Semibold", 10.5f);
    public static readonly Font Pequena = new("Segoe UI", 8.5f);

    public static Bitmap Imagen(string nombre)
    {
        var asm = Assembly.GetExecutingAssembly();
        string recurso = asm.GetManifestResourceNames().First(n => n.EndsWith("." + nombre, StringComparison.OrdinalIgnoreCase));
        using var s = asm.GetManifestResourceStream(recurso)!;
        return new Bitmap(s);
    }

    public static Icon Icono(string nombre)
    {
        using var bmp = Imagen(nombre);
        using var pequeño = new Bitmap(bmp, new Size(32, 32));
        return Icon.FromHandle(pequeño.GetHicon());
    }

    public static GraphicsPath Redondeado(RectangleF r, float radio)
    {
        var p = new GraphicsPath();
        float d = radio * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Button Boton(string texto, bool principal)
    {
        var b = new Button
        {
            Text = texto,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12, 5, 12, 5),
            FlatStyle = FlatStyle.Flat,
            Font = Normal,
            Cursor = Cursors.Hand,
            BackColor = principal ? Azul : Tarjeta,
            ForeColor = principal ? Color.White : Texto,
            Margin = new Padding(0, 0, 8, 0),
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderColor = principal ? Azul : Borde;
        b.FlatAppearance.MouseOverBackColor = principal ? Color.FromArgb(29, 78, 216) : Color.FromArgb(241, 243, 246);
        if (principal)
            b.EnabledChanged += (_, _) =>
            {
                b.BackColor = b.Enabled ? Azul : Color.FromArgb(191, 207, 245);
                b.FlatAppearance.BorderColor = b.BackColor;
            };
        return b;
    }
}

/// <summary>Panel blanco con borde redondeado.</summary>
internal sealed class Tarjeta : Panel
{
    public Tarjeta()
    {
        DoubleBuffered = true;
        BackColor = Estilo.Fondo;
        Padding = new Padding(16, 14, 16, 14);
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Fondo { get; set; } = Estilo.Tarjeta;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color ColorBorde { get; set; } = Estilo.Borde;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var ruta = Estilo.Redondeado(r, 10);
        using var relleno = new SolidBrush(Fondo);
        using var borde = new Pen(ColorBorde);
        e.Graphics.FillPath(relleno, ruta);
        e.Graphics.DrawPath(borde, ruta);
    }

    /// <summary>La altura se ajusta a lo que contiene (todo va apilado con Dock = Top).</summary>
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int alto = Padding.Vertical + Controls.Cast<Control>().Where(c => c.Visible || !IsHandleCreated).Sum(c => c.Height);
        if (alto != Height) Height = alto;
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is Label or CheckBox or FlowLayoutPanel or TableLayoutPanel) e.Control.BackColor = Fondo;
    }
}

/// <summary>Círculo de color que indica el estado.</summary>
internal sealed class Indicador : Control
{
    private Color _color = Estilo.Gris;

    public Indicador()
    {
        DoubleBuffered = true;
        Size = new Size(14, 14);
        BackColor = Estilo.Tarjeta;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Color
    {
        get => _color;
        set { _color = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var halo = new SolidBrush(Color.FromArgb(50, _color));
        using var punto = new SolidBrush(_color);
        e.Graphics.FillEllipse(halo, 0, 0, Width - 1, Height - 1);
        float m = Width * 0.25f;
        e.Graphics.FillEllipse(punto, m, m, Width - 2 * m - 1, Height - 2 * m - 1);
    }
}
