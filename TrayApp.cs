using Microsoft.Win32;

namespace MicListen;

internal sealed class TrayApp : ApplicationContext
{
    readonly Backend _backend;
    readonly NotifyIcon _tray;
    readonly System.Windows.Forms.Timer _timer;
    readonly ToolStripMenuItem _miToggle;
    readonly ToolStripMenuItem _miDevice;
    readonly ToolStripMenuItem _miWarn;
    readonly ToolStripMenuItem _miAuto;

    Icon _iconOff = null!, _iconOn = null!;
    bool _light;
    bool _listening;
    string? _name;
    string? _enabledByUsId;      // устройство, на котором Listen включили МЫ (его и гасим при выходе/блокировке)
    string _shownKey = "";
    int _lastToggleTick;

    bool _syncing;

    public TrayApp(Backend backend, bool autostart)
    {
        _backend = backend;
        _light = TrayIcons.IsLightTheme();
        BuildIcons();

        _miDevice = new ToolStripMenuItem("Микрофон: …") { Enabled = false };
        _miToggle = new ToolStripMenuItem("Включить прослушивание", null, (_, _) => Toggle());
        _miWarn = new ToolStripMenuItem("Предупреждать, если вывод на колонки") { CheckOnClick = true, Checked = Settings.WarnSpeakers };
        _miWarn.CheckedChanged += (_, _) => Settings.WarnSpeakers = _miWarn.Checked;
        Autostart.RefreshPath();
        _miAuto = new ToolStripMenuItem("Запускать вместе с Windows") { CheckOnClick = true, Checked = Autostart.IsEnabled };
        _miAuto.CheckedChanged += (_, _) => { if (!_syncing) Autostart.Set(_miAuto.Checked); };
        var miExit = new ToolStripMenuItem("Выход", null, (_, _) => ExitApp());
        var menu = new ContextMenuStrip();
        menu.Items.AddRange(new ToolStripItem[] { _miDevice, _miToggle, new ToolStripSeparator(), _miWarn, _miAuto, new ToolStripSeparator(), miExit });

        // галочка автозапуска всегда отражает реальное состояние в системе
        menu.Opening += (_, _) =>
        {
            bool real = Autostart.IsEnabled;
            if (_miAuto.Checked != real) { _syncing = true; _miAuto.Checked = real; _syncing = false; }
        };

        _tray = new NotifyIcon { ContextMenuStrip = menu, Icon = _iconOff, Text = "MicListen", Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Toggle(); };

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();

        SystemEvents.SessionEnding += OnSessionEnding;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Application.ApplicationExit += (_, _) => SafeOff("завершение приложения");

        string uptime = TimeSpan.FromMilliseconds(Environment.TickCount64).ToString("c");
        Log.Line($"Трей запущен (backend={_backend}, автозапуск={autostart}, аптайм ПК={uptime}). Лог: {Log.LogPath}");
        Refresh();

        // Запуск вместе с Windows: прослушивание не должно «пережить» перезагрузку.
        if (autostart && _listening && AudioCore.GetDefaultCaptureId() is { } id)
        {
            int hr = AudioCore.SetListen(id, false, _backend);
            var st = AudioCore.WaitForState(id, false);
            Log.Line($"Автозапуск: прослушивание было включено с прошлого сеанса → выключено (0x{hr:X8}, теперь {st.Enabled})");
            Refresh();
        }
    }

    void BuildIcons()
    {
        _iconOff?.Dispose();
        _iconOn?.Dispose();
        _iconOff = TrayIcons.Create(false, _light);
        _iconOn = TrayIcons.Create(true, _light);
        _shownKey = ""; // заставить обновить значок
    }

    // ── состояние ──

    /// <summary>Источник правды — система: читаем реальный флаг Listen у текущего микрофона по умолчанию.</summary>
    void Refresh()
    {
        if (TrayIcons.IsLightTheme() != _light)
        {
            _light = !_light;
            BuildIcons();
        }

        var id = AudioCore.GetDefaultCaptureId();

        // Сменили микрофон по умолчанию, пока слушали → гасим на старом, на новом НЕ включаем.
        if (_enabledByUsId != null && id != _enabledByUsId)
        {
            int hr = AudioCore.SetListen(_enabledByUsId, false, _backend);
            Log.Line($"Микрофон по умолчанию сменился → выключаю прослушивание на прежнем (0x{hr:X8})");
            _enabledByUsId = null;
        }

        if (id == null)
        {
            _name = null;
            _listening = false;
        }
        else
        {
            _name = AudioCore.GetName(id);
            var st = AudioCore.ReadListen(id);
            _listening = st.Enabled == true;
            if (!_listening) _enabledByUsId = null; // выключили где-то ещё
        }
        UpdateUi();
    }

    void UpdateUi()
    {
        string dev = _name ?? "микрофон не найден";
        string key = $"{_listening}|{dev}";
        if (key == _shownKey) return;
        _shownKey = key;

        _tray.Icon = _listening ? _iconOn : _iconOff;
        string tip = _listening ? $"Прослушивание ВКЛ — {dev}" : $"Прослушивание выкл — {dev}";
        _tray.Text = tip.Length > 120 ? tip[..120] : tip;
        _miToggle.Text = _listening ? "Выключить прослушивание" : "Включить прослушивание";
        _miDevice.Text = "Микрофон: " + dev;
    }

    // ── действия ──

    void Toggle()
    {
        // защита от двойного срабатывания при двойном клике
        int now = Environment.TickCount;
        if (unchecked(now - _lastToggleTick) < 400) return;
        _lastToggleTick = now;

        var id = AudioCore.GetDefaultCaptureId();
        if (id == null)
        {
            _tray.ShowBalloonTip(3000, "MicListen", "Микрофон по умолчанию не найден.", ToolTipIcon.Warning);
            return;
        }

        bool target = !AudioCore.ReadListen(id).Enabled.GetValueOrDefault();

        if (target && _miWarn.Checked && AudioCore.DefaultRenderFormFactor() == 1)
        {
            var r = MessageBox.Show(
                "Звук по умолчанию идёт на колонки: возможна обратная связь (свист/эхо).\n\nВсё равно включить прослушивание?",
                "MicListen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
        }

        int hr = AudioCore.SetListen(id, target, _backend);
        var after = AudioCore.WaitForState(id, target);
        Log.Line($"Переключение → {(target ? "ВКЛ" : "выкл")}: запись 0x{hr:X8}, фактически {after.Enabled}; чтение: {AudioCore.ReadListenRaw(id)}");

        if (after.Enabled == target)
        {
            _enabledByUsId = target ? id : null;
        }
        else
        {
            _tray.ShowBalloonTip(4000, "MicListen",
                (hr == 0 ? $"Запись прошла (0x00000000), но система не применила изменение. Подробности в логе." : $"Не удалось {(target ? "включить" : "выключить")} прослушивание (0x{hr:X8}). Подробности в логе."),
                ToolTipIcon.Error);
        }
        _shownKey = "";
        Refresh();
    }

    /// <summary>Выключает Listen, только если его включили мы в этой сессии.</summary>
    void SafeOff(string reason)
    {
        var id = _enabledByUsId;
        if (id == null) return;
        _enabledByUsId = null;
        int hr = AudioCore.SetListen(id, false, _backend);
        Log.Line($"Автовыключение ({reason}): 0x{hr:X8}");
    }

    void OnSessionEnding(object? s, SessionEndingEventArgs e) => SafeOff("завершение сеанса Windows");

    void OnSessionSwitch(object? s, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect
            or SessionSwitchReason.RemoteDisconnect)
            SafeOff("блокировка сеанса");
    }

    void OnPowerModeChanged(object? s, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) SafeOff("сон");
    }

    void ExitApp()
    {
        _timer.Stop();
        SystemEvents.SessionEnding -= OnSessionEnding;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SafeOff("выход из меню");
        _tray.Visible = false;
        _tray.Dispose();
        ExitThread();
    }
}
