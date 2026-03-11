using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System;
using System.IO;
using Windows.ApplicationModel;

namespace Markora;

internal static class WindowIconHelper
{
    private const string RelativeIconPath = "Assets\\icons_originals\\icon.ico";

    public static void TryApply(Window window)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(windowId);

            try
            {
                appWindow.TitleBar.IconShowOptions = IconShowOptions.ShowIconAndSystemMenu;
            }
            catch
            {
                // ignore
            }

            var iconPath = ResolveIconPath();
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
                appWindow.SetIcon(iconPath);
        }
        catch
        {
            // ignore
        }
    }

    private static string ResolveIconPath()
    {
        try
        {
            var installedPath = Package.Current.InstalledLocation.Path;
            if (!string.IsNullOrWhiteSpace(installedPath))
                return Path.Combine(installedPath, RelativeIconPath);
        }
        catch
        {
            // ignore
        }

        return Path.Combine(AppContext.BaseDirectory, RelativeIconPath);
    }
}
