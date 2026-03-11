using Markdig;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Resources;
using Windows.Globalization;
using Windows.Graphics;
using Windows.System;

namespace Markora;

/// <summary>
/// Exibe documentos legais (Termos, Licença, Privacidade, Third-Party Notices)
/// incluídos junto com a distribuição.
/// </summary>
public sealed partial class LegalWindow : Window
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

    private static string GetPrimaryLanguageTag()
    {
        return Localization.GetPrimaryLanguageTag("pt-BR");
    }

    private readonly string _documentTitle;
    private readonly string _relativePath;
    private bool _loaded;

    public LegalWindow(string documentTitle, string relativePath)
    {
        _documentTitle = documentTitle;
        _relativePath = relativePath;

        InitializeComponent();

        WindowIconHelper.TryApply(this);

        Title = documentTitle;
        HeaderText.Text = documentTitle;

        TryResizeWindow(900, 700);

        Activated += LegalWindow_Activated;
    }

    private async void LegalWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (_loaded)
            return;

        _loaded = true;
        await RenderAsync();
    }

    private async Task RenderAsync()
    {
        string appRoot = GetAppRoot();
        string fullPath = ResolveLocalizedPath(appRoot, _relativePath);

        string raw;
        try
        {
            raw = File.Exists(fullPath)
                ? File.ReadAllText(fullPath, Encoding.UTF8)
                : $"{SR("Legal_FileNotFound", "Arquivo não encontrado")}: {_relativePath}";
        }
        catch
        {
            raw = $"{SR("Legal_CantLoad", "Não foi possível carregar")}: {_relativePath}";
        }

        string htmlBody;
        string ext = Path.GetExtension(fullPath);

        if (string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase))
        {
            var pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();
            htmlBody = Markdown.ToHtml(raw, pipeline);
        }
        else
        {
            htmlBody = $"<pre style=\"white-space: pre-wrap;\">{WebUtility.HtmlEncode(raw)}</pre>";
        }

        string languageTag = GetPrimaryLanguageTag();

        string html = $@"<!doctype html>
 <html lang=""{WebUtility.HtmlEncode(languageTag)}"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>{WebUtility.HtmlEncode(_documentTitle)}</title>
  <style>
    :root {{ color-scheme: light; }}
    body {{
      font-family: Segoe UI, system-ui, -apple-system, Arial, sans-serif;
      margin: 24px;
      line-height: 1.55;
      background: #ffffff;
      color: #111;
    }}
    a {{ color: #0b57d0; }}
    pre {{
      padding: 12px;
      overflow: auto;
      border-radius: 8px;
      background: #f6f8fa;
    }}
    code {{ font-family: Consolas, 'Cascadia Mono', monospace; font-size: 0.95em; }}
    blockquote {{
      margin: 16px 0;
      padding: 8px 12px;
      border-left: 4px solid #ddd;
      background: #fafafa;
    }}
  </style>
</head>
<body>
{htmlBody}
</body>
</html>";

        await Viewer.EnsureCoreWebView2Async();

        // Abrir links externos fora do WebView.
        Viewer.CoreWebView2.NavigationStarting += async (_, args) =>
        {
            if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri)
                && (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                    || uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                    || uri.Scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase)))
            {
                args.Cancel = true;
                await Launcher.LaunchUriAsync(uri);
            }
        };

        Viewer.NavigateToString(html);
    }

    private static string ResolveLocalizedPath(string appRoot, string relativePath)
    {
        string original = Path.Combine(appRoot, relativePath);

        // Apenas para arquivos com extensão (ex.: TERMS.md). LICENSE não tem extensão.
        string ext = Path.GetExtension(relativePath);
        if (string.IsNullOrWhiteSpace(ext))
            return original;

        string baseName = Path.GetFileNameWithoutExtension(relativePath);
        string directory = Path.GetDirectoryName(relativePath) ?? string.Empty;

        foreach (string lang in Localization.GetLanguageCandidates())
        {
            string localizedName = $"{baseName}.lang-{lang}{ext}";
            string candidateRel = string.IsNullOrWhiteSpace(directory)
                ? localizedName
                : Path.Combine(directory, localizedName);

            string candidateAbs = Path.Combine(appRoot, candidateRel);
            if (File.Exists(candidateAbs))
                return candidateAbs;

            // Compat (nomes antigos sem qualifier)
            localizedName = $"{baseName}.{lang}{ext}";
            candidateRel = string.IsNullOrWhiteSpace(directory)
                ? localizedName
                : Path.Combine(directory, localizedName);

            candidateAbs = Path.Combine(appRoot, candidateRel);
            if (File.Exists(candidateAbs))
                return candidateAbs;
        }

        return original;
    }

    private static string GetAppRoot()
    {
        try
        {
            return Package.Current.InstalledLocation.Path;
        }
        catch
        {
            return AppContext.BaseDirectory;
        }
    }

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
