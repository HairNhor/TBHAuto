using System;
using System.IO;
using System.Windows;

namespace TBHAutoStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        string verifyDir = null;
        for (int i = 0; i < e.Args.Length - 1; i++)
        {
            if (string.Equals(e.Args[i], "--verify-ui", StringComparison.OrdinalIgnoreCase))
            {
                verifyDir = e.Args[i + 1];
            }
        }

        DispatcherUnhandledException += (_, exArgs) =>
        {
            if (!string.IsNullOrEmpty(verifyDir))
            {
                Directory.CreateDirectory(verifyDir);
                File.WriteAllText(Path.Combine(verifyDir, "verify_error.txt"), exArgs.Exception.ToString());
                exArgs.Handled = true;
                Shutdown(2);
                return;
            }
            MessageBox.Show(exArgs.Exception.Message, "TBH Auto — Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            exArgs.Handled = true;
        };

        base.OnStartup(e);

        try
        {
            var win = new MainWindow();
            MainWindow = win;
            if (!string.IsNullOrEmpty(verifyDir))
            {
                win.Loaded += (_, _) =>
                {
                    try
                    {
                        win.RunUiVerification(verifyDir);
                        Environment.Exit(0);
                    }
                    catch (Exception ex)
                    {
                        Directory.CreateDirectory(verifyDir);
                        File.WriteAllText(Path.Combine(verifyDir, "verify_error.txt"), ex.ToString());
                        Environment.Exit(3);
                    }
                };
            }
            win.Show();
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(verifyDir))
            {
                Directory.CreateDirectory(verifyDir);
                File.WriteAllText(Path.Combine(verifyDir, "verify_error.txt"), ex.ToString());
                Shutdown(1);
                return;
            }
            MessageBox.Show(ex.ToString(), "TBH Auto — Lỗi khởi tạo", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
