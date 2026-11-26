using System.Text;

namespace MicListen;

/// <summary>Пишет и в консоль (если есть), и в %LOCALAPPDATA%\MicListen\log.txt.</summary>
internal static class Log
{
    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicListen");
    static readonly string FilePath = Path.Combine(Dir, "log.txt");

    public static string LogPath => FilePath;

    public static void Line(string text)
    {
        try { Console.WriteLine(text); } catch { /* консоли может не быть */ }
        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}", Encoding.UTF8);
        }
        catch { /* лог не должен ронять приложение */ }
    }
}
