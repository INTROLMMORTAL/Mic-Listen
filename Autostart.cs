using Microsoft.Win32;

namespace MicListen;

/// <summary>
/// Автозапуск приложения (только значок в трее) через HKCU\...\Run — права администратора не нужны.
/// Автозапуск НЕ включает прослушивание: оно всегда стартует выключенным.
/// </summary>
internal static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string ValueName = "MicListen";

    static string Command => $"\"{Environment.ProcessPath}\" --autostart";

    /// <summary>Включён ли автозапуск (с учётом того, что его можно отключить в «Параметры → Приложения → Автозагрузка»).</summary>
    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                if (run?.GetValue(ValueName) is not string) return false;

                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                if (approved?.GetValue(ValueName) is byte[] b && b.Length > 0 && (b[0] & 1) == 1)
                    return false; // отключено самой Windows (нечётный первый байт = disabled)
                return true;
            }
            catch { return false; }
        }
    }

    public static void Set(bool enable)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enable)
            {
                run.SetValue(ValueName, Command);
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
                approved?.DeleteValue(ValueName, throwOnMissingValue: false); // снять «отключено» в Параметрах Windows
            }
            else
            {
                run.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            Log.Line($"Автозапуск: {(enable ? "включён" : "выключен")}");
        }
        catch (Exception e) { Log.Line($"Автозапуск: ошибка {e.GetType().Name}: {e.Message}"); }
    }

    /// <summary>Если exe перенесли, а автозапуск включён — обновляет путь в реестре.</summary>
    public static void RefreshPath()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (run?.GetValue(ValueName) is string cur && !string.Equals(cur, Command, StringComparison.OrdinalIgnoreCase))
            {
                run.SetValue(ValueName, Command);
                Log.Line("Автозапуск: путь к exe обновлён");
            }
        }
        catch { /* не критично */ }
    }
}
