using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace BluetoothRadar;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BluetoothRadar");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"), $"{DateTime.Now:o} {e.Exception}\n\n");
        }
        catch { }
        MessageBox.Show(e.Exception.Message + "\n\nDetails were written to %LOCALAPPDATA%\\BluetoothRadar\\error.log",
            "Bluetooth Radar error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
