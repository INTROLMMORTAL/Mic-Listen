using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MicListen;

// ───────────────────────── COM-интерфейсы ─────────────────────────

internal enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
internal enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid fmtid;
    public uint pid;
    public PropertyKey(Guid g, uint p) { fmtid = g; pid = p; }
}

/// <summary>PROPVARIANT на 64-битной системе = 24 байта: vt в начале, данные со смещения 8.</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct PropVariant
{
    [FieldOffset(0)] public ushort vt;
    [FieldOffset(8)] public IntPtr ptr;
    [FieldOffset(8)] public short boolVal;
    [FieldOffset(8)] public uint uintVal;
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IntPtr devices);
    [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
        [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore properties);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int GetAt(uint index, out PropertyKey key);
    [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
    [PreserveSig] int Commit();
}

// IPolicyConfig — НЕдокументированный интерфейс (CLSID CPolicyConfigClient).
// Порядок методов в vtable важен; для неиспользуемых методов аргументы — заглушки.
// Вариант "NoFx": SetPropertyValue(name, key, pv)            — старая сигнатура.
// Вариант "Fx"  : SetPropertyValue(name, bFxStore, key, pv)  — сигнатура с флагом хранилища.
// Какая из двух верна на вашей сборке — выясняется командой  MicListen.exe on --backend=fx|nofx
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfigNoFx
{
    [PreserveSig] int GetMixFormat(IntPtr n, IntPtr f);
    [PreserveSig] int GetDeviceFormat(IntPtr n, int def, IntPtr f);
    [PreserveSig] int ResetDeviceFormat(IntPtr n);
    [PreserveSig] int SetDeviceFormat(IntPtr n, IntPtr a, IntPtr b);
    [PreserveSig] int GetProcessingPeriod(IntPtr n, int def, IntPtr a, IntPtr b);
    [PreserveSig] int SetProcessingPeriod(IntPtr n, IntPtr a);
    [PreserveSig] int GetShareMode(IntPtr n, IntPtr m);
    [PreserveSig] int SetShareMode(IntPtr n, IntPtr m);
    [PreserveSig] int GetPropertyValue(IntPtr n, IntPtr key, IntPtr pv);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ref PropertyKey key, ref PropVariant pv);
    [PreserveSig] int SetDefaultEndpoint(IntPtr n, int role);
    [PreserveSig] int SetEndpointVisibility(IntPtr n, int vis);
}

[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfigFx
{
    [PreserveSig] int GetMixFormat(IntPtr n, IntPtr f);
    [PreserveSig] int GetDeviceFormat(IntPtr n, int def, IntPtr f);
    [PreserveSig] int ResetDeviceFormat(IntPtr n);
    [PreserveSig] int SetDeviceFormat(IntPtr n, IntPtr a, IntPtr b);
    [PreserveSig] int GetProcessingPeriod(IntPtr n, int def, IntPtr a, IntPtr b);
    [PreserveSig] int SetProcessingPeriod(IntPtr n, IntPtr a);
    [PreserveSig] int GetShareMode(IntPtr n, IntPtr m);
    [PreserveSig] int SetShareMode(IntPtr n, IntPtr m);
    [PreserveSig] int GetPropertyValue(IntPtr n, int fx, IntPtr key, IntPtr pv);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bFxStore, ref PropertyKey key, ref PropVariant pv);
    [PreserveSig] int SetDefaultEndpoint(IntPtr n, int role);
    [PreserveSig] int SetEndpointVisibility(IntPtr n, int vis);
}

// ───────────────────────── Публичная часть ─────────────────────────

internal enum Backend
{
    /// <summary>Документированный IPropertyStore (OpenPropertyStore c записью). Может дать E_ACCESSDENIED без прав админа.</summary>
    Store,
    /// <summary>Недокументированный IPolicyConfig, сигнатура с bFxStore.</summary>
    PolicyFx,
    /// <summary>Недокументированный IPolicyConfig, старая сигнатура без bFxStore.</summary>
    PolicyNoFx,
}

internal readonly record struct ListenState(int Hr, bool? Enabled);

internal static class AudioCore
{
    // Ключи свойств эндпоинта. Для Listen — по моим данным (проверяется командой dump).
    static readonly Guid ListenFmt = new("24dbb0fc-9311-4b3d-9cf0-18ff155639d4");
    static readonly PropertyKey KeyListenEnable = new(ListenFmt, 1);
    // pid 4 — устройство воспроизведения для Listen (пусто = по умолчанию). Прототип его НЕ меняет, только показывает в dump.
    static readonly PropertyKey KeyFriendlyName = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    static readonly PropertyKey KeyFormFactor = new(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    const uint STGM_READ = 0, STGM_READWRITE = 2;
    const ushort VT_EMPTY = 0, VT_I4 = 3, VT_UI4 = 19, VT_BOOL = 11, VT_LPWSTR = 31;

    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);

    static IMMDeviceEnumerator NewEnumerator() =>
        (IMMDeviceEnumerator)Activator.CreateInstance(
            Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;

    static object NewPolicyConfig() =>
        Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"))!)!;

    static void Rel(object? o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }

    // ── устройства ──

    static string? DefaultId(EDataFlow flow)
    {
        var en = NewEnumerator();
        try
        {
            if (en.GetDefaultAudioEndpoint(flow, ERole.eConsole, out var dev) != 0 || dev == null) return null;
            try { return dev.GetId(out var id) == 0 ? id : null; }
            finally { Rel(dev); }
        }
        finally { Rel(en); }
    }

    /// <summary>ID микрофона, выбранного в Windows «по умолчанию».</summary>
    public static string? GetDefaultCaptureId() => DefaultId(EDataFlow.eCapture);

    static IPropertyStore? OpenStore(string id, uint access, out int hr)
    {
        var en = NewEnumerator();
        try
        {
            hr = en.GetDevice(id, out var dev);
            if (hr != 0 || dev == null) return null;
            try
            {
                hr = dev.OpenPropertyStore(access, out var ps);
                return hr == 0 ? ps : null;
            }
            finally { Rel(dev); }
        }
        finally { Rel(en); }
    }

    public static string? GetName(string id)
    {
        var ps = OpenStore(id, STGM_READ, out _);
        if (ps == null) return null;
        try
        {
            var key = KeyFriendlyName;
            if (ps.GetValue(ref key, out var pv) != 0) return null;
            try { return pv.vt == VT_LPWSTR ? Marshal.PtrToStringUni(pv.ptr) : null; }
            finally { PropVariantClear(ref pv); }
        }
        finally { Rel(ps); }
    }

    /// <summary>FormFactor устройства вывода по умолчанию (1 = колонки, 3 = наушники, 5 = гарнитура).</summary>
    public static uint? DefaultRenderFormFactor()
    {
        var id = DefaultId(EDataFlow.eRender);
        if (id == null) return null;
        var ps = OpenStore(id, STGM_READ, out _);
        if (ps == null) return null;
        try
        {
            var key = KeyFormFactor;
            if (ps.GetValue(ref key, out var pv) != 0) return null;
            try { return pv.vt == VT_UI4 ? pv.uintVal : null; }
            finally { PropVariantClear(ref pv); }
        }
        finally { Rel(ps); }
    }

    // ── состояние Listen ──

    const string ListenValueName = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},1";

    static string EndpointRegPath(string id) =>
        $@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\{id.Substring(id.LastIndexOf('.') + 1)}\Properties";

    /// <summary>
    /// Читает системный флаг «Прослушивать с данного устройства» из реестра MMDevices (права админа не нужны).
    /// Чтение через IPropertyStore на этой системе возвращало «пусто», реестр — надёжен.
    /// </summary>
    public static ListenState ReadListen(string id)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(EndpointRegPath(id));
            if (k == null) return new ListenState(unchecked((int)0x80070002), null); // ключа эндпоинта нет
            var v = k.GetValue(ListenValueName);
            return new ListenState(0, v != null && ParseBool(v)); // значения нет = выключено
        }
        catch { return new ListenState(unchecked((int)0x80004005), null); }
    }

    static bool ParseBool(object v) => v switch
    {
        byte[] b when b.Length >= 10 && BitConverter.ToUInt16(b, 0) == VT_BOOL => b[8] != 0 || b[9] != 0,
        int i => i != 0,
        _ => false,
    };

    /// <summary>Ждёт, пока система применит запись (служба аудио обновляет реестр не мгновенно).</summary>
    public static ListenState WaitForState(string id, bool target, int timeoutMs = 2000)
    {
        var sw = Stopwatch.StartNew();
        ListenState s;
        while (true)
        {
            s = ReadListen(id);
            if (s.Enabled == target || sw.ElapsedMilliseconds >= timeoutMs) return s;
            Thread.Sleep(100);
        }
    }

    /// <summary>Включает/выключает Listen. Возвращает HRESULT (0 = успех записи; фактическое состояние проверяйте ReadListen).</summary>
    public static int SetListen(string id, bool on, Backend backend)
    {
        var key = KeyListenEnable;
        var pv = new PropVariant { vt = VT_BOOL, boolVal = (short)(on ? -1 : 0) };

        switch (backend)
        {
            case Backend.Store:
            {
                var ps = OpenStore(id, STGM_READWRITE, out var hr);
                if (ps == null) return hr;
                try
                {
                    hr = ps.SetValue(ref key, ref pv);
                    return hr != 0 ? hr : ps.Commit();
                }
                finally { Rel(ps); }
            }
            case Backend.PolicyFx:
            {
                var pc = NewPolicyConfig();
                try { return ((IPolicyConfigFx)pc).SetPropertyValue(id, 0, ref key, ref pv); }
                finally { Rel(pc); }
            }
            case Backend.PolicyNoFx:
            {
                var pc = NewPolicyConfig();
                try { return ((IPolicyConfigNoFx)pc).SetPropertyValue(id, ref key, ref pv); }
                finally { Rel(pc); }
            }
            default:
                return unchecked((int)0x80004001); // E_NOTIMPL
        }
    }

    // ── диагностика ──

    /// <summary>Сырой результат чтения Listen: hr, тип и значение — для лога.</summary>
    public static string ReadListenRaw(string id)
    {
        var r = ReadListen(id);
        return $"реестр: hr=0x{r.Hr:X8}, listen={r.Enabled}; store: {ReadListenViaStore(id)}";
    }

    static string ReadListenViaStore(string id)
    {
        var ps = OpenStore(id, STGM_READ, out var hr);
        if (ps == null) return $"open hr=0x{hr:X8}";
        try
        {
            var key = KeyListenEnable;
            hr = ps.GetValue(ref key, out var pv);
            string d = hr == 0 ? Describe(pv) : "-";
            if (hr == 0) PropVariantClear(ref pv);
            return $"get hr=0x{hr:X8}, {d}";
        }
        finally { Rel(ps); }
    }

    /// <summary>Печатает свойства эндпоинта из группы Listen — чтобы сверить номера (pid) на вашей сборке.</summary>
    public static void Dump(string id, bool all = false)
    {
        var ps = OpenStore(id, STGM_READ, out var hr);
        if (ps == null) { Log.Line($"OpenPropertyStore(read) не удался: 0x{hr:X8}"); return; }
        try
        {
            ps.GetCount(out var n);
            int found = 0;
            for (uint i = 0; i < n; i++)
            {
                if (ps.GetAt(i, out var k) != 0 || (!all && k.fmtid != ListenFmt)) continue;
                if (ps.GetValue(ref k, out var pv) != 0) continue;
                Log.Line($"  {{{k.fmtid}}},{k.pid} = {Describe(pv)}");
                PropVariantClear(ref pv);
                found++;
            }
            Log.Line($"Свойств в хранилище: {n}; выведено: {found}{(all ? "" : " (только группа Listen)")}");
            if (found == 0 && !all)
                Log.Line("  (если Listen сейчас выключен и никогда не включался — свойств может не быть; повторите при включённой галочке в Windows)");
        }
        finally { Rel(ps); }
        DumpRegistry(id);
    }

    /// <summary>Печатает значения группы Listen прямо из реестра MMDevices (чтение без прав админа).</summary>
    public static void DumpRegistry(string id)
    {
        string guid = id.Substring(id.LastIndexOf('.') + 1); // "{...}" — GUID эндпоинта
        foreach (var sub in new[] { "Properties", "FxProperties" })
        {
            string path = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\{guid}\{sub}";
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(path);
                if (k == null) { Log.Line($"  reg {sub}: ключа нет"); continue; }
                int n = 0;
                foreach (var name in k.GetValueNames())
                {
                    if (!name.StartsWith("{24dbb0fc", StringComparison.OrdinalIgnoreCase)) continue;
                    var v = k.GetValue(name);
                    string val = v is byte[] b ? BitConverter.ToString(b) : v?.ToString() ?? "null";
                    Log.Line($"  reg {sub}\\{name} [{k.GetValueKind(name)}] = {val}");
                    n++;
                }
                if (n == 0) Log.Line($"  reg {sub}: значений группы Listen нет");
            }
            catch (Exception e) { Log.Line($"  reg {sub}: ошибка {e.GetType().Name}: {e.Message}"); }
        }
    }

    static string Describe(PropVariant pv) => pv.vt switch
    {
        VT_EMPTY => "<пусто>",
        VT_BOOL => pv.boolVal != 0 ? "BOOL true" : "BOOL false",
        VT_UI4 => $"UI4 {pv.uintVal}",
        VT_LPWSTR => $"STR \"{Marshal.PtrToStringUni(pv.ptr)}\"",
        _ => $"vt={pv.vt}",
    };
}
