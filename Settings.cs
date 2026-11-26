namespace MicListen;

/// <summary>Простые настройки в %LOCALAPPDATA%\MicListen\settings.txt (формат ключ=значение).</summary>
internal static class Settings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicListen", "settings.txt");

    static Dictionary<string, string> Load()
    {
        try
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var p = line.Split('=', 2);
                if (p.Length == 2) d[p[0].Trim()] = p[1].Trim();
            }
            return d;
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    static void Save(Dictionary<string, string> d)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, d.Select(kv => $"{kv.Key}={kv.Value}"));
        }
        catch { /* настройки не должны ронять приложение */ }
    }

    /// <summary>Предупреждать, если звук по умолчанию идёт на колонки (риск обратной связи). По умолчанию включено.</summary>
    public static bool WarnSpeakers
    {
        get => !Load().TryGetValue("WarnSpeakers", out var v) || v != "0";
        set { var d = Load(); d["WarnSpeakers"] = value ? "1" : "0"; Save(d); }
    }
}
