using System.Runtime.InteropServices;
using System.Text;

namespace MicListen;

internal static class Program
{
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll")] static extern bool SetStdHandle(int which, IntPtr handle);

    [STAThread]
    static int Main(string[] args)
    {
        var cmd = args.FirstOrDefault(a => !a.StartsWith("--"))?.ToLowerInvariant();
        var backend = ParseBackend(args);

        if (cmd != null)
        {
            AttachParentConsole();
            return Cli.Run(cmd, backend, args.Contains("--all"));
        }

        using var mutex = new Mutex(true, "Local\\MicListen.Tray", out bool created);
        if (!created) return 0; // уже запущено

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Line("КРАХ: " + e.ExceptionObject);
        Application.ThreadException += (_, e) => Log.Line("Ошибка UI: " + e.Exception);

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp(backend, args.Contains("--autostart")));
        return 0;
    }

    static Backend ParseBackend(string[] args)
    {
        var a = args.FirstOrDefault(x => x.StartsWith("--backend=", StringComparison.OrdinalIgnoreCase));
        return a?.Substring("--backend=".Length).ToLowerInvariant() switch
        {
            "fx" => Backend.PolicyFx,
            "nofx" => Backend.PolicyNoFx,
            _ => Backend.Store,
        };
    }

    /// <summary>Приложение — GUI (WinExe), поэтому для CLI-режимов подключаемся к консоли родителя.</summary>
    static void AttachParentConsole()
    {
        try
        {
            if (!AttachConsole(-1)) return;
            var h = CreateFileW("CONOUT$", 0x40000000, 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
            SetStdHandle(-11, h);
            SetStdHandle(-12, h);
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        }
        catch { /* всё равно пишем в лог-файл */ }
    }
}
