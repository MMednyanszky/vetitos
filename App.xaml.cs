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
            MessageBox.Show(I18n.F("UnexpectedError", e.Exception.Message),
                I18n.T("AppName"), MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        var settings = SettingsService.Load();
        I18n.Init(settings.Language);                       // before any window is created
        ThemeService.Apply(settings.Theme);
        base.OnStartup(e);
    }
}
