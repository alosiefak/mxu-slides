using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// Gives every window of the app a dark title bar that matches its top bar, instead of
/// Windows' white one. Windows draws the title bar itself (it is outside WPF), so it is asked
/// through the Desktop Window Manager: "dark mode" (Windows 10 2004 and later) and, on
/// Windows 11, the exact caption, text and edge colours from Themes/Dark.xaml.
/// It only changes how the title bar looks; nothing about the window moves or behaves differently.
/// </summary>
public static class DarkTitleBars
{
    // The Desktop Window Manager's attribute numbers (dwmapi.h).
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    /// <summary>Once, at start-up, on the UI thread: every window loaded from then on gets the dark title bar.</summary>
    public static void Install() =>
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is Window window) Apply(window);
        }));

    /// <summary>Paints one window's title bar. Older Windows ignores what it doesn't know, which is fine.</summary>
    public static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        try
        {
            Set(handle, UseImmersiveDarkMode, 1);
            if (Application.Current?.TryFindResource("ChromeBarColor") is Color caption) Set(handle, CaptionColor, ColorRef(caption));
            if (Application.Current?.TryFindResource("TextColor") is Color text) Set(handle, TextColor, ColorRef(text));
            if (Application.Current?.TryFindResource("BorderColor") is Color edge) Set(handle, BorderColor, ColorRef(edge));
        }
        catch (DllNotFoundException)
        {
            // No Desktop Window Manager (a very stripped-down Windows): keep the standard title bar.
        }
    }

    /// <summary>
    /// A colour the way Win32 wants it (a COLORREF): red in the lowest byte, then green, then
    /// blue, and the top byte zero. WPF's colours are the other way round (#RRGGBB).
    /// </summary>
    public static int ColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    private static void Set(IntPtr handle, int attribute, int value) => DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));

    // Returns an HRESULT; a failure (an attribute this Windows doesn't have) is simply ignored.
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
