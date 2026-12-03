using Lifeboat.Interfaz;
using Lifeboat.Nucleo;

namespace Lifeboat;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Registro.Escribir("Error no controlado: " + e.ExceptionObject);

        // Copia semanal lanzada por el Programador de tareas: sin ventanas.
        if (args.Length > 0 && args[0] == CopiaProgramada.Argumento)
            return CopiaProgramada.EjecutarAsync(args.Length > 1 ? args[1] : null).GetAwaiter().GetResult();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Registro.Escribir("Error no controlado: " + e.Exception);
            MessageBox.Show(e.Exception.Message, "Lifeboat", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        ApplicationConfiguration.Initialize();
        Application.Run(new VentanaPrincipal(args.FirstOrDefault()));
        return 0;
    }
}
