using System.Windows;

namespace HymnProjector;

public partial class App : Application
{
    public App()
    {
        // Váratlan hibánál se omoljon össze a program.
        DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show("Váratlan hiba történt: " + e.Exception.Message,
                "Énekvetítő", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
    }
}
