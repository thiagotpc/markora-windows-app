using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System;
using System.Reflection;
using Windows.Graphics;
using Windows.System;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Resources;

namespace Markora;

/// <summary>
/// Janela simples "Sobre".
/// Mantida separada da janela principal para evitar acoplamento com o WebView e com os painéis.
/// </summary>
public sealed partial class AboutWindow : Window
{
    private static readonly ResourceLoader Resources = ResourceLoader.GetForViewIndependentUse();

    private static string SR(string key, string? fallback = null)
    {
        try
        {
            var value = Resources.GetString(key);
            return string.IsNullOrEmpty(value) ? (fallback ?? key) : value;
        }
        catch
        {
            return fallback ?? key;
        }
    }

    public AboutWindow()
    {
        InitializeComponent();

        WindowIconHelper.TryApply(this);

        TryResizeWindow(580, 475);
        Title = SR("AboutWindow_Title", "Sobre — Markora");

        VersionText.Text = GetAppVersionString();
        CopyrightText.Text = $"© {DateTime.Now.Year}";
    }

    private void Legal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe)
            return;

        if (fe.Tag is not string relativePath)
            return;

        string title = relativePath switch
        {
            "TERMS.md" => SR("Legal_Terms_Title", "Termos de Uso"),
            "LICENSE" => SR("Legal_License_Title", "Licença (GPLv3)"),
            "PRIVACY.md" => SR("Legal_Privacy_Title", "Política de Privacidade"),
            "THIRD-PARTY-NOTICES.md" => SR("Legal_ThirdParty_Title", "Avisos de Terceiros"),
            _ => SR("Legal_Generic_Title", "Documento")
        };

        var w = new LegalWindow(title, relativePath);
        w.Activate();
    }

    private static string GetAppVersionString()
    {
        // Preferir versão do pacote quando disponível (MSIX). Em modo unpackaged,
        // Package.Current pode falhar.
        try
        {
            var v = Package.Current.Id.Version;
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }
        catch
        {
            // ignore
        }

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        if (version is null)
            return "-";

        // Normalmente a versão de assembly pode incluir Revision; omitimos para ficar conciso.
        return version.Build >= 0
            ? $"{version.Major}.{version.Minor}.{version.Build}"
            : $"{version.Major}.{version.Minor}";
    }

    /// <summary>
    /// Abre um link externo (URL em <see cref="FrameworkElement.Tag"/>) no navegador padrão.
    /// </summary>
    private async void Link_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe)
            return;

        if (fe.Tag is not string url)
            return;

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            await Launcher.LaunchUriAsync(uri);
    }

    /// <summary>
    /// Tenta definir um tamanho inicial para a janela. Pode falhar em alguns ambientes/hosts,
    /// então erros são intencionalmente ignorados.
    /// </summary>
    private void TryResizeWindow(int width, int height)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(windowId);
            appWindow.Resize(new SizeInt32(width, height));
        }
        catch
        {
            // ignore
        }
    }
}
