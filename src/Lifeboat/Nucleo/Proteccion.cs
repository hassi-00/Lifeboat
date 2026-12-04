using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Lifeboat.Nucleo;

/// <summary>
/// Cifra con contraseña los datos sensibles de una copia (contraseñas WiFi y clave de Windows).
/// Esos datos se exportan primero a una carpeta temporal del PC y solo llegan al disco de copia ya cifrados,
/// así nunca quedan en claro en el disco externo.
/// Formato del archivo: "LBP1" | sal (16) | nonce (12) | etiqueta (16) | ZIP cifrado con AES-256-GCM.
/// La clave se deriva de la contraseña con PBKDF2-SHA256.
/// </summary>
public static class Proteccion
{
    public const string Archivo = "protegido.lifeboat";
    public const int LongitudMinima = 6;
    private static readonly byte[] Cabecera = "LBP1"u8.ToArray();
    private const int Iteraciones = 600_000;

    /// <summary>Elementos cuyo contenido se cifra.</summary>
    public static bool EsSensible(string id) => id is "wifi" or "windows";

    public static string CarpetaTemporal()
    {
        string c = Path.Combine(Path.GetTempPath(), "Lifeboat-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(c);
        return c;
    }

    /// <summary>Comprime todo lo que hay en <paramref name="origen"/> y lo guarda cifrado en la raíz de la copia.</summary>
    public static void Cifrar(string origen, string raizCopia, string contrasena)
    {
        byte[] zip;
        using (var ms = new MemoryStream())
        {
            ZipFile.CreateFromDirectory(origen, ms, CompressionLevel.Optimal, false);
            zip = ms.ToArray();
        }
        byte[] sal = RandomNumberGenerator.GetBytes(16);
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] etiqueta = new byte[16];
        byte[] cifrado = new byte[zip.Length];
        using (var aes = new AesGcm(Clave(contrasena, sal), 16))
            aes.Encrypt(nonce, zip, cifrado, etiqueta, Cabecera);
        CryptographicOperations.ZeroMemory(zip);

        using var f = File.Create(Path.Combine(raizCopia, Archivo));
        f.Write(Cabecera);
        f.Write(sal);
        f.Write(nonce);
        f.Write(etiqueta);
        f.Write(cifrado);
    }

    /// <summary>Descifra los datos protegidos en una carpeta temporal y devuelve su ruta.</summary>
    /// <exception cref="CryptographicException">La contraseña no es correcta o el archivo está dañado.</exception>
    public static string Descifrar(string raizCopia, string contrasena)
    {
        byte[] datos = File.ReadAllBytes(Path.Combine(raizCopia, Archivo));
        if (datos.Length < 48 || !datos.AsSpan(0, 4).SequenceEqual(Cabecera))
            throw new CryptographicException("Archivo protegido no válido");
        var sal = datos.AsSpan(4, 16);
        var nonce = datos.AsSpan(20, 12);
        var etiqueta = datos.AsSpan(32, 16);
        var cifrado = datos.AsSpan(48);
        byte[] zip = new byte[cifrado.Length];
        using (var aes = new AesGcm(Clave(contrasena, sal.ToArray()), 16))
            aes.Decrypt(nonce, cifrado, etiqueta, zip, Cabecera);

        string destino = CarpetaTemporal();
        using (var ms = new MemoryStream(zip))
            ZipFile.ExtractToDirectory(ms, destino);
        CryptographicOperations.ZeroMemory(zip);
        return destino;
    }

    public static bool HayProtegido(string raizCopia) => File.Exists(Path.Combine(raizCopia, Archivo));

    /// <summary>El archivo existe y tiene la cabecera correcta (la contraseña se comprueba al descifrar).</summary>
    public static bool PareceValido(string raizCopia)
    {
        try
        {
            using var f = File.OpenRead(Path.Combine(raizCopia, Archivo));
            Span<byte> c = stackalloc byte[4];
            return f.Length >= 48 && f.Read(c) == 4 && c.SequenceEqual(Cabecera);
        }
        catch { return false; }
    }

    public static void Borrar(string? carpeta)
    {
        if (carpeta is null) return;
        try { Directory.Delete(carpeta, true); } catch { }
    }

    private static byte[] Clave(string contrasena, byte[] sal) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(contrasena), sal, Iteraciones, HashAlgorithmName.SHA256, 32);
}
