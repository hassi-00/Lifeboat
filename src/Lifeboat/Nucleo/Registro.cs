using System.Text;

namespace Lifeboat.Nucleo;

/// <summary>Registro sencillo en un archivo de texto junto a los ajustes.</summary>
public static class Registro
{
    private static readonly object Cerrojo = new();
    private static string? _ruta;

    public static string Ruta => _ruta ??= Path.Combine(Ajustes.Carpeta, "Lifeboat.log");

    public static void Escribir(string mensaje)
    {
        try
        {
            lock (Cerrojo)
            {
                var info = new FileInfo(Ruta);
                if (info.Exists && info.Length > 512 * 1024) info.Delete();
                File.AppendAllText(Ruta, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {mensaje}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
            // El registro nunca debe tumbar la aplicación.
        }
    }
}
