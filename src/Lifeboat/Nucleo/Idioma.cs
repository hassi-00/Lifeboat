using System.Runtime.InteropServices;

namespace Lifeboat.Nucleo;

/// <summary>
/// Español o inglés según el idioma de Windows (español, catalán, gallego y euskera → español).
/// Uso: <c>T("Texto en español", "English text")</c>.
/// </summary>
public static class Idioma
{
    [DllImport("kernel32.dll")] private static extern ushort GetUserDefaultUILanguage();

    public static readonly bool Espanol = DetectarEspanol();

    private static bool DetectarEspanol()
    {
        try
        {
            int primario = GetUserDefaultUILanguage() & 0x3FF;
            // 0x0A español, 0x03 catalán, 0x56 gallego, 0x2D euskera
            return primario is 0x0A or 0x03 or 0x56 or 0x2D;
        }
        catch { return true; }
    }

    public static string T(string es, string en) => Espanol ? es : en;
}
