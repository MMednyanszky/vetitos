using System.Windows;
using HymnProjector.Services;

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

    protected override void OnStartup(StartupEventArgs e)
    {
        ThemeService.Apply(SettingsService.Load().Theme);   // a főablak létrehozása előtt
        base.OnStartup(e);
    }
}
