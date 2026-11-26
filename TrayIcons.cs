using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MicListen;

/// <summary>Рисует тонкий контурный значок микрофона в стиле виджетов панели задач.</summary>
internal static class TrayIcons
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    public static bool IsLightTheme()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        }
        catch { return false; }
    }

    public static Icon Create(bool listening, bool lightTheme)
    {
        int s = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            Color color = listening ? Color.FromArgb(255, 77, 79)             // красный = идёт прослушивание
                        : lightTheme ? Color.FromArgb(32, 32, 32)             // светлая тема
                                     : Color.FromArgb(190, 240, 226);         // мятный, как в примере
            float w = Math.Max(1.4f, s / 12f);
            using var pen = new Pen(color, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var brush = new SolidBrush(color);

            // капсула микрофона
            float cw = s * 0.30f, cx = (s - cw) / 2f, cy = s * 0.10f, ch = s * 0.44f;
            using var path = new GraphicsPath();
            path.AddArc(cx, cy, cw, cw, 180, 180);
            path.AddArc(cx, cy + ch - cw, cw, cw, 0, 180);
            path.CloseFigure();
            if (listening) g.FillPath(brush, path); // заливка = заметный статус
            g.DrawPath(pen, path);

            // дуга-держатель, ножка, основание
            g.DrawArc(pen, s * 0.22f, s * 0.30f, s * 0.56f, s * 0.42f, 0, 180);
            g.DrawLine(pen, s * 0.5f, s * 0.72f, s * 0.5f, s * 0.88f);
            g.DrawLine(pen, s * 0.36f, s * 0.88f, s * 0.64f, s * 0.88f);
        }

        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone(); // клон владеет своей копией, оригинальный handle освобождаем
        }
        finally { DestroyIcon(h); }
    }
}
