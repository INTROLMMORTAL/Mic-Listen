namespace MicListen;

/// <summary>Диагностические команды: status | dump | on | off  [--all] [--backend=store|fx|nofx]</summary>
internal static class Cli
{
    public static int Run(string cmd, Backend backend, bool all = false)
    {
        Log.Line($"--- MicListen {cmd} (backend={backend}) ---");

        if (cmd is not ("status" or "dump" or "on" or "off" or "probe"))
        {
            Log.Line("Команды: status | dump | probe | on | off   [--all] [--backend=store|fx|nofx]");
            Log.Line("Без аргументов — запускается значок в трее.");
            return 1;
        }

        var id = AudioCore.GetDefaultCaptureId();
        if (id == null) { Log.Line("Микрофон по умолчанию не найден."); return 2; }
        Log.Line($"Микрофон по умолчанию: {AudioCore.GetName(id) ?? "?"}  [{id}]");

        switch (cmd)
        {
            case "status":
                Log.Line($"Listen сейчас: {Fmt(AudioCore.ReadListen(id))}");
                var ff = AudioCore.DefaultRenderFormFactor();
                Log.Line($"FormFactor вывода по умолчанию: {(ff?.ToString() ?? "н/д")} (1 = колонки, 3 = наушники, 5 = гарнитура)");
                return 0;

            case "probe":
                return Probe(id, backend);

            case "dump":
                AudioCore.Dump(id, all);
                return 0;

            default: // on / off
                return Set(id, cmd == "on", backend);
        }
    }

    /// <summary>Один прогон: читаем → включаем → читаем через паузы → выключаем → читаем. Всё в лог.</summary>
    static int Probe(string id, Backend backend)
    {
        Log.Line("[0] старт — читаем как есть");
        Log.Line("    " + AudioCore.ReadListenRaw(id));
        AudioCore.Dump(id);

        Log.Line("[1] пишем ВКЛ");
        Log.Line($"    SetListen → 0x{AudioCore.SetListen(id, true, backend):X8}");
        foreach (var ms in new[] { 0, 300, 1000, 2500 })
        {
            Thread.Sleep(ms == 0 ? 0 : ms);
            Log.Line($"    +{ms} мс: {AudioCore.ReadListenRaw(id)}");
        }
        AudioCore.Dump(id);

        Log.Line("[2] пишем выкл");
        Log.Line($"    SetListen → 0x{AudioCore.SetListen(id, false, backend):X8}");
        foreach (var ms in new[] { 0, 300, 1000, 2500 })
        {
            Thread.Sleep(ms == 0 ? 0 : ms);
            Log.Line($"    +{ms} мс: {AudioCore.ReadListenRaw(id)}");
        }
        AudioCore.Dump(id);
        Log.Line("--- конец probe. Прослушивание должно быть выключено; если слышите себя — снимите галочку в Windows ---");
        return 0;
    }

    static int Set(string id, bool on, Backend backend)
    {
        Log.Line($"До:     {Fmt(AudioCore.ReadListen(id))}");
        int hr = AudioCore.SetListen(id, on, backend);
        Log.Line($"Запись: HRESULT 0x{hr:X8}");
        var after = AudioCore.WaitForState(id, on); // служба аудио применяет изменение не мгновенно
        Log.Line($"После:  {Fmt(after)}");

        bool ok = after.Enabled == on;
        Log.Line(ok ? "РЕЗУЛЬТАТ: OK, состояние совпало с запрошенным"
                    : "РЕЗУЛЬТАТ: состояние НЕ изменилось");
        return ok ? 0 : 3;
    }

    static string Fmt(ListenState s) =>
        $"read=0x{s.Hr:X8}, listen={(s.Enabled?.ToString() ?? "н/д")}";
}
