using Markdig;
using Microsoft.UI.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.Resources;
using Windows.Globalization;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Markora;

/// <summary>
/// Janela principal do Markora.
/// 
/// Responsabilidades:
/// - Carregar e renderizar Markdown (Markdig) dentro de um <c>WebView2</c>
/// - Suportar sintaxe estilo "wiki" (links e imagens) antes da renderização
/// - Gerar um sumário (TOC) a partir dos headings renderizados
/// - Exibir uma árvore de arquivos Markdown da pasta atual e navegar entre eles
/// - Interceptar cliques em links no HTML para suportar navegação interna/externa
/// - Manter histórico de navegação para o botão "Voltar"
/// - Monitorar mudanças no arquivo atual e recarregar automaticamente (com debounce)
/// </summary>
public sealed partial class MainWindow : Window
{
    private static readonly ResourceLoader Resources = ResourceLoader.GetForViewIndependentUse();

    private const string LanguageOverrideSettingKey = "LanguageOverride";

    // Suporte a sintaxe estilo Obsidian:
    // - ![[image.png]]  -> imagem
    // - [[doc]] / [[doc|Label]] -> link
    private static readonly Regex WikiImageRegex = new(@"!\[\[([^\]]+)\]\]", RegexOptions.Compiled);
    private static readonly Regex WikiLinkRegex = new(@"(?<!!)\[\[([^\]]+)\]\]", RegexOptions.Compiled);

    // Regex aplicada no HTML já renderizado para:
    // - extrair títulos (h1..h4)
    // - garantir IDs únicos
    // - montar TOC
    private static readonly Regex HeadingRegex = new(@"<h(?<level>[1-4])(?<attrs>[^>]*)>(?<inner>.*?)</h\k<level>>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private const string VirtualHostName = "markora.local";
    private const string TocWidthSettingKey = "TocWidth";
    private const string FolderWidthSettingKey = "FolderWidth";
    private const double TocMinWidth = 180;
    private const double TocSplitterWidth = 10;

    private const double FolderMinWidth = 220;
    private const double FolderSplitterWidth = 10;
    private const double FolderPaneWidth = 280;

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

    // Garante que a renderização inicial ocorra apenas uma vez (primeira ativação da janela).
    private bool _loaded;
    private string? _currentFilePath;

    private bool _isClosing;

    private bool _webMessageHooked;
    private bool _navigationHooked;

    private AboutWindow? _aboutWindow;

    private string? _mappedDirectory;

    private double _tocWidth = 320;

    private string? _folderBaseDirectory;

    private double _folderWidth = FolderPaneWidth;

    private bool _isResizingFolder;
    private double _folderResizeStartX;
    private double _folderResizeStartWidth;

    private bool _isResizingToc;
    private double _tocResizeStartX;
    private double _tocResizeStartWidth;

    // Histórico de navegação simples (LIFO) para o botão "Voltar".
    private readonly Stack<string> _history = new();

    // Observa o arquivo atual para recarregar automaticamente ao salvar.
    private FileSystemWatcher? _watcher;
    private Timer? _reloadDebounceTimer;
    private readonly TimeSpan _reloadDebounce = TimeSpan.FromMilliseconds(350);

    /// <summary>
    /// Item do sumário (TOC) gerado a partir de headings do documento.
    /// </summary>
    private sealed record TocItem(int Level, string Title, string Id)
    {
        public override string ToString() => Title;
    }

    /// <summary>
    /// Mantém o layout da barra superior consistente ao redimensionar a janela.
    /// O <c>CommandBar.Content</c> não estica automaticamente em alguns cenários, então
    /// ajustamos manualmente a largura do container para permitir alinhamento à direita.
    /// </summary>
    private void TopCommandBar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (TopCommandBarContentGrid is null)
            return;

        TopCommandBarContentGrid.Width = e.NewSize.Width;
    }

    /// <summary>
    /// Abre um arquivo como "documento raiz": limpa o histórico de navegação e redefine
    /// a pasta base para o painel de arquivos.
    /// Usado por Abrir e Drag-and-Drop.
    /// </summary>
    private async Task OpenRootDocumentAsync(string targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            return;

        _history.Clear();

        string? dir = null;
        try
        {
            dir = Path.GetDirectoryName(targetPath);
        }
        catch
        {
            // ignore
        }

        _folderBaseDirectory = (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) ? dir : null;

        await RenderAsync(targetPath);

        if (FolderPane.Visibility == Visibility.Visible)
            await RefreshFolderTreeAsync();
    }

    /// <summary>
    /// Abre um seletor de arquivo para escolher um Markdown (.md/.markdown) no sistema.
    /// </summary>
    private async void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };

            picker.FileTypeFilter.Add(".md");
            picker.FileTypeFilter.Add(".markdown");

            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            StorageFile? file = await picker.PickSingleFileAsync();
            if (file is null)
                return;

            await OpenRootDocumentAsync(file.Path);
        }
        catch
        {
            await ShowMessageAsync("Abrir arquivo", "Não foi possível abrir o arquivo selecionado.");
        }
    }

    /// <summary>
    /// Configura a UI de drag-and-drop quando um item é arrastado sobre a janela.
    /// </summary>
    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = SR("DnD_CaptionOpenMarkdown", "Abrir arquivo Markdown");
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.IsContentVisible = true;
        e.DragUIOverride.IsGlyphVisible = true;
        e.Handled = true;
    }

    /// <summary>
    /// Recebe um arquivo do sistema via drag-and-drop e abre se for suportado.
    /// </summary>
    private async void Root_Drop(object sender, DragEventArgs e)
    {
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            if (items is null || items.Count == 0)
                return;

            StorageFile? firstFile = items.OfType<StorageFile>().FirstOrDefault();
            if (firstFile is null)
            {
                await ShowMessageAsync(
                    SR("Dialogs_UnsupportedFile_Title", "Arquivo não suportado"),
                    SR("Dialogs_UnsupportedFolder_Message", "Arraste um arquivo `.md` ou `.markdown`. Pastas não são suportadas."));
                return;
            }

            string ext = Path.GetExtension(firstFile.Name);
            if (!string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ext, ".markdown", StringComparison.OrdinalIgnoreCase))
            {
                await ShowMessageAsync(
                    SR("Dialogs_UnsupportedFile_Title", "Arquivo não suportado"),
                    SR("Dialogs_UnsupportedFile_Message", "Arraste um arquivo `.md` ou `.markdown`."));
                return;
            }

            await OpenRootDocumentAsync(firstFile.Path);
        }
        catch
        {
            await ShowMessageAsync(
                SR("Dialogs_DropFailed_Title", "Falha ao abrir"),
                SR("Dialogs_DropFailed_Message", "Não foi possível abrir o item arrastado."));
        }
    }

    /// <summary>
    /// Mostra uma mensagem modal simples (melhor esforço).
    /// É usado para feedback amigável em falhas de abertura e tipos não suportados.
    /// </summary>
    private async Task ShowMessageAsync(string title, string message)
    {
        try
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = message,
                CloseButtonText = SR("Common_OK", "OK"),
                XamlRoot = Root.XamlRoot
            };

            await dialog.ShowAsync();
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>
    /// Representa um arquivo Markdown no painel de navegação.
    /// </summary>
    private sealed record DocItem(string FilePath, string FileName, string? Title)
    {
        public override string ToString()
            => string.IsNullOrWhiteSpace(Title) ? FileName : $"{FileName} — {Title}";
    }

    /// <summary>
    /// Modelo intermediário para construção da árvore de pastas/arquivos.
    /// Usado antes de converter para <see cref="TreeViewNode"/>.
    /// </summary>
    private sealed class FolderNodeModel(string name)
    {
        public string Name { get; } = name;
        public List<FolderNodeModel> Folders { get; } = new();
        public List<DocItem> Docs { get; } = new();
    }

    /// <summary>
    /// Abre/ativa a janela "Sobre" (singleton por sessão).
    /// </summary>
    private void AboutButton_Click(object sender, RoutedEventArgs e)
    {
        if (_aboutWindow is null)
        {
            _aboutWindow = new AboutWindow();
            _aboutWindow.Closed += (_, __) => _aboutWindow = null;
        }

        _aboutWindow.Activate();
    }

    /// <summary>
    /// Inicializa a janela principal e configura estado inicial (painéis, hotkeys e caminho inicial).
    /// </summary>
    public MainWindow(string? filePath = null)
    {
        InitializeComponent();

        WindowIconHelper.TryApply(this);

        UpdateLanguageButtonText();

        FolderToggleButton.IsChecked = false;

        _folderWidth = LoadFolderWidth() ?? _folderWidth;

        _tocWidth = LoadTocWidth() ?? _tocWidth;

        TocToggleButton.Checked += TocToggleButton_Checked;
        TocToggleButton.Unchecked += TocToggleButton_Unchecked;
        ApplyTocVisibility(TocToggleButton.IsChecked ?? false);

        FolderToggleButton.Checked += FolderToggleButton_Checked;
        FolderToggleButton.Unchecked += FolderToggleButton_Unchecked;
        ApplyFolderVisibility(FolderToggleButton.IsChecked ?? false);

        TryResizeWindow(1100, 800);

        _currentFilePath = string.IsNullOrWhiteSpace(filePath) ? null : filePath;

        Activated += MainWindow_Activated;

        Closed += (_, __) =>
        {
            _isClosing = true;
            StopWatching();
        };

        var openCtrlO = new KeyboardAccelerator
        {
            Key = VirtualKey.O,
            Modifiers = VirtualKeyModifiers.Control
        };
        openCtrlO.Invoked += (_, args) =>
        {
            args.Handled = true;
            OpenButton_Click(OpenButton, new RoutedEventArgs());
        };
        Root.KeyboardAccelerators.Add(openCtrlO);

        var backAltLeft = new KeyboardAccelerator
        {
            Key = VirtualKey.Left,
            Modifiers = VirtualKeyModifiers.Menu
        };
        backAltLeft.Invoked += (_, args) =>
        {
            args.Handled = true;
            BackButton_Click(BackButton, new RoutedEventArgs());
        };
        Root.KeyboardAccelerators.Add(backAltLeft);

        var toggleTocCtrlT = new KeyboardAccelerator
        {
            Key = VirtualKey.T,
            Modifiers = VirtualKeyModifiers.Control
        };
        toggleTocCtrlT.Invoked += (_, args) =>
        {
            args.Handled = true;
            TocToggleButton.IsChecked = !(TocToggleButton.IsChecked ?? false);
        };
        Root.KeyboardAccelerators.Add(toggleTocCtrlT);

        var toggleFilesCtrlA = new KeyboardAccelerator
        {
            Key = VirtualKey.A,
            Modifiers = VirtualKeyModifiers.Control
        };
        toggleFilesCtrlA.Invoked += (_, args) =>
        {
            args.Handled = true;
            FolderToggleButton.IsChecked = !(FolderToggleButton.IsChecked ?? false);
        };
        Root.KeyboardAccelerators.Add(toggleFilesCtrlA);

        var aboutF1 = new KeyboardAccelerator { Key = VirtualKey.F1 };
        aboutF1.Invoked += (_, args) =>
        {
            args.Handled = true;
            AboutButton_Click(AboutButton, new RoutedEventArgs());
        };
        Root.KeyboardAccelerators.Add(aboutF1);

        var reloadF5 = new KeyboardAccelerator { Key = VirtualKey.F5 };
        reloadF5.Invoked += async (_, args) =>
        {
            args.Handled = true;
            await RenderAsync(_currentFilePath);
        };
        Viewer.KeyboardAccelerators.Add(reloadF5);

        var reloadCtrlR = new KeyboardAccelerator
        {
            Key = VirtualKey.R,
            Modifiers = VirtualKeyModifiers.Control
        };
        reloadCtrlR.Invoked += async (_, args) =>
        {
            args.Handled = true;
            await RenderAsync(_currentFilePath);
        };
        Viewer.KeyboardAccelerators.Add(reloadCtrlR);
    }

    private void UpdateLanguageButtonText()
    {
        if (LanguageButtonText is null)
            return;

        // Prefer explicit override when set.
        try
        {
            var overrideTag = ApplicationLanguages.PrimaryLanguageOverride;
            if (!string.IsNullOrWhiteSpace(overrideTag))
            {
                LanguageButtonText.Text = Localization.GetLanguageDisplayName(overrideTag);
                return;
            }
        }
        catch
        {
            // ignore
        }

        LanguageButtonText.Text = Localization.GetLanguageDisplayName(Localization.GetPrimaryLanguageTag("pt-BR"));
    }

    private void LanguageFlyout_Opening(object sender, object e)
    {
        if (LanguagePtBrItem is not null)
            LanguagePtBrItem.Text = Localization.GetLanguageDisplayName("pt-BR");

        if (LanguageEnUsItem is not null)
            LanguageEnUsItem.Text = Localization.GetLanguageDisplayName("en-US");

        string current = Localization.GetPrimaryLanguageTag("pt-BR");

        try
        {
            var overrideTag = ApplicationLanguages.PrimaryLanguageOverride;
            if (!string.IsNullOrWhiteSpace(overrideTag))
                current = overrideTag;
        }
        catch
        {
            // ignore
        }

        if (LanguagePtBrItem is not null)
            LanguagePtBrItem.IsChecked = string.Equals(current, "pt-BR", StringComparison.OrdinalIgnoreCase);

        if (LanguageEnUsItem is not null)
            LanguageEnUsItem.IsChecked = string.Equals(current, "en-US", StringComparison.OrdinalIgnoreCase);

        UpdateLanguageButtonText();
    }

    private void LanguageMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe)
            return;

        var tag = fe.Tag as string;
        if (string.IsNullOrWhiteSpace(tag))
            return;

        _ = ApplyLanguageOverrideAsync(tag);
    }

    private async Task ApplyLanguageOverrideAsync(string languageTag)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
            return;

        try
        {
            var current = ApplicationLanguages.PrimaryLanguageOverride;
            if (string.Equals(current, languageTag, StringComparison.OrdinalIgnoreCase))
                return;
        }
        catch
        {
            // ignore
        }

        try
        {
            ApplicationData.Current.LocalSettings.Values[LanguageOverrideSettingKey] = languageTag;
        }
        catch
        {
            // ignore
        }

        // Em WinUI/Windows App SDK, a troca de idioma em runtime nem sempre re-resolve
        // recursos XAML/MRT de forma confiável dentro do mesmo processo.
        // Para garantir consistência (UI + Welcome + docs), reiniciamos o app.
        string args = $"--lang {languageTag}";
        if (!string.IsNullOrWhiteSpace(_currentFilePath))
            args += $" --file \"{_currentFilePath}\"";

        try
        {
            _ = Microsoft.Windows.AppLifecycle.AppInstance.Restart(args);
        }
        catch
        {
            try
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = args,
                        UseShellExecute = true
                    });
                }
            }
            catch
            {
                // ignore
            }
        }

        _isClosing = true;
        try
        {
            Application.Current.Exit();
        }
        catch
        {
            // ignore
        }

        await Task.CompletedTask;
    }

    /// <summary>
    /// Exibe o painel de arquivos e garante que a árvore seja carregada.
    /// </summary>
    private async void FolderToggleButton_Checked(object sender, RoutedEventArgs e)
    {
        ApplyFolderVisibility(true);
        await EnsureFolderTreeAsync();
    }

    /// <summary>
    /// Oculta o painel de arquivos.
    /// </summary>
    private void FolderToggleButton_Unchecked(object sender, RoutedEventArgs e)
    {
        ApplyFolderVisibility(false);
    }

    /// <summary>
    /// Aplica visibilidade e largura do painel de arquivos (inclui persistência de largura ao ocultar).
    /// </summary>
    private void ApplyFolderVisibility(bool show)
    {
        if (FolderPane is null || FolderColumn is null || FolderSplitterColumn is null || FolderSplitter is null)
            return;

        if (!show)
        {
            if (FolderColumn.ActualWidth > 0)
                _folderWidth = Math.Max(FolderMinWidth, FolderColumn.ActualWidth);

            SaveFolderWidth(_folderWidth);
        }

        FolderPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        FolderSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        FolderColumn.Width = show ? new GridLength(_folderWidth) : new GridLength(0);
        FolderColumn.MinWidth = show ? FolderMinWidth : 0;
        FolderSplitterColumn.Width = show ? new GridLength(FolderSplitterWidth) : new GridLength(0);
    }

    // --- Redimensionamento do painel de arquivos (arrastar a borda) ---
    private void FolderSplitter_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        FolderSplitter.SetResizeCursor(true);
    }

    private void FolderSplitter_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingFolder)
            FolderSplitter.SetResizeCursor(false);
    }

    private void FolderSplitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (FolderPane.Visibility != Visibility.Visible)
            return;

        _isResizingFolder = true;
        _folderResizeStartWidth = FolderColumn.ActualWidth;
        _folderResizeStartX = e.GetCurrentPoint(Root).Position.X;

        FolderSplitter.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void FolderSplitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingFolder)
            return;

        double x = e.GetCurrentPoint(Root).Position.X;
        double delta = x - _folderResizeStartX;
        double newWidth = _folderResizeStartWidth + delta;

        double minWidth = Math.Max(FolderMinWidth, FolderColumn.MinWidth);

        double rightReserved = 0;
        if (TocPane.Visibility == Visibility.Visible)
            rightReserved += TocColumn.ActualWidth + SplitterColumn.ActualWidth;

        double maxWidth = Math.Max(minWidth, Root.ActualWidth - rightReserved - 220);
        newWidth = Math.Clamp(newWidth, minWidth, maxWidth);

        _folderWidth = newWidth;
        FolderColumn.Width = new GridLength(newWidth);

        e.Handled = true;
    }

    private void FolderSplitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingFolder)
            return;

        _isResizingFolder = false;
        FolderSplitter.ReleasePointerCapture(e.Pointer);
        SaveFolderWidth(_folderWidth);
        FolderSplitter.SetResizeCursor(false);
        e.Handled = true;
    }

    private void FolderSplitter_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isResizingFolder = false;
        SaveFolderWidth(_folderWidth);
        FolderSplitter.SetResizeCursor(false);
    }

    /// <summary>
    /// Define a pasta base (se necessário) e recarrega a árvore de arquivos.
    /// </summary>
    private async Task EnsureFolderTreeAsync()
    {
        if (_folderBaseDirectory is null)
        {
            _folderBaseDirectory = (!string.IsNullOrWhiteSpace(_currentFilePath) && File.Exists(_currentFilePath))
                ? Path.GetDirectoryName(_currentFilePath)
                : null;
        }

        await RefreshFolderTreeAsync();
    }

    /// <summary>
    /// Reconstroi o modelo de árvore de pastas/arquivos a partir de <see cref="_folderBaseDirectory"/>
    /// e atualiza o <see cref="TreeView"/> do painel.
    /// </summary>
    private async Task RefreshFolderTreeAsync()
    {
        if (FolderTree is null || FolderEmptyText is null)
            return;

        string? baseDir = _folderBaseDirectory;
        if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir))
        {
            FolderTree.RootNodes.Clear();
            FolderTree.Visibility = Visibility.Collapsed;
            FolderEmptyText.Text = SR("MainWindow_FolderEmptyText_OpenFileHint", "Abra um arquivo `.md` para listar a pasta");
            FolderEmptyText.Visibility = Visibility.Visible;
            return;
        }

        FolderNodeModel root = await Task.Run(() => BuildFolderTreeModel(baseDir));
        List<TreeViewNode> nodes = BuildFolderTreeNodes(root);

        FolderTree.RootNodes.Clear();
        foreach (var n in nodes)
            FolderTree.RootNodes.Add(n);

        if (nodes.Count == 0)
        {
            FolderTree.Visibility = Visibility.Collapsed;
            FolderEmptyText.Text = SR("MainWindow_FolderEmptyText.Text", "Nenhum arquivo Markdown encontrado");
            FolderEmptyText.Visibility = Visibility.Visible;
            return;
        }

        FolderEmptyText.Visibility = Visibility.Collapsed;
        FolderTree.Visibility = Visibility.Visible;

        SyncFolderTreeSelectionToCurrentDocument();
    }

    /// <summary>
    /// Mantém o painel de arquivos sincronizado com o documento exibido.
    /// Útil após navegação por links ou histórico.
    /// </summary>
    private void SyncFolderTreeSelectionToCurrentDocument()
    {
        if (FolderTree is null)
            return;

        if (FolderPane.Visibility != Visibility.Visible)
            return;

        if (string.IsNullOrWhiteSpace(_currentFilePath))
        {
            FolderTree.SelectedNode = null;
            return;
        }

        TreeViewNode? node = FindDocNodeByPath(FolderTree.RootNodes, _currentFilePath);
        if (node is null)
            return;

        for (var p = node.Parent; p is not null; p = p.Parent)
            p.IsExpanded = true;

        FolderTree.SelectedNode = node;
    }

    /// <summary>
    /// Procura recursivamente um <see cref="TreeViewNode"/> cujo conteúdo seja um <see cref="DocItem"/>
    /// com caminho correspondente.
    /// </summary>
    private static TreeViewNode? FindDocNodeByPath(IList<TreeViewNode> nodes, string filePath)
    {
        foreach (var node in nodes)
        {
            if (node.Content is DocItem doc
                && string.Equals(doc.FilePath, filePath, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            if (node.Children.Count > 0)
            {
                var found = FindDocNodeByPath(node.Children, filePath);
                if (found is not null)
                    return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Varre recursivamente a pasta <paramref name="baseDir"/> e cria um modelo hierárquico com:
    /// - subpastas
    /// - arquivos Markdown (.md/.markdown)
    /// 
    /// Observação: esta operação pode ser custosa, por isso é executada em <see cref="Task.Run"/>.
    /// </summary>
    private static FolderNodeModel BuildFolderTreeModel(string baseDir)
    {
        var root = new FolderNodeModel(string.Empty);
        var dirNodeMap = new Dictionary<string, FolderNodeModel>(StringComparer.OrdinalIgnoreCase)
        {
            [string.Empty] = root
        };

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(baseDir, "*.*", SearchOption.AllDirectories)
                .Where(p =>
                {
                    string ext = Path.GetExtension(p);
                    return string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ext, ".markdown", StringComparison.OrdinalIgnoreCase);
                });
        }
        catch
        {
            return root;
        }

        foreach (string file in files)
        {
            string relative;
            try
            {
                relative = Path.GetRelativePath(baseDir, file);
            }
            catch
            {
                continue;
            }

            var parts = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;

            FolderNodeModel currentFolder = root;
            string currentKey = string.Empty;

            for (int i = 0; i < parts.Length - 1; i++)
            {
                string segment = parts[i];
                currentKey = string.IsNullOrEmpty(currentKey) ? segment : currentKey + "/" + segment;

                if (!dirNodeMap.TryGetValue(currentKey, out var dirNode))
                {
                    dirNode = new FolderNodeModel(segment);
                    currentFolder.Folders.Add(dirNode);
                    dirNodeMap[currentKey] = dirNode;
                }

                currentFolder = dirNode;
            }

            string fileName = parts[^1];
            string? title = TryReadMarkdownTitle(file);
            var doc = new DocItem(file, fileName, title);

            currentFolder.Docs.Add(doc);
        }

        SortFolderTreeModel(root);
        return root;
    }

    /// <summary>
    /// Ordena recursivamente pastas e arquivos para exibição amigável no TreeView.
    /// </summary>
    private static void SortFolderTreeModel(FolderNodeModel node)
    {
        node.Folders.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        node.Docs.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.FileName, b.FileName));
        foreach (var child in node.Folders)
            SortFolderTreeModel(child);
    }

    /// <summary>
    /// Converte o modelo <see cref="FolderNodeModel"/> em nós do <see cref="TreeView"/>.
    /// </summary>
    private static List<TreeViewNode> BuildFolderTreeNodes(FolderNodeModel root)
    {
        var nodes = new List<TreeViewNode>();

        foreach (var folder in root.Folders)
        {
            var folderNode = new TreeViewNode { Content = folder.Name, IsExpanded = true };
            foreach (var child in BuildFolderTreeNodes(folder))
                folderNode.Children.Add(child);
            nodes.Add(folderNode);
        }

        foreach (var doc in root.Docs)
            nodes.Add(new TreeViewNode { Content = doc });

        return nodes;
    }

    /// <summary>
    /// Tenta extrair o primeiro título H1 (<c># Título</c>) de um arquivo Markdown.
    /// Usa leitura parcial (até ~200 linhas) e ignora blocos de código.
    /// </summary>
    private static string? TryReadMarkdownTitle(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

            bool inCodeBlock = false;
            for (int i = 0; i < 200; i++)
            {
                string? line = sr.ReadLine();
                if (line is null)
                    break;

                string trimmed = line.Trim();
                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    inCodeBlock = !inCodeBlock;
                    continue;
                }

                if (inCodeBlock)
                    continue;

                var m = Regex.Match(line, @"^\s*#(?!#)\s+(?<t>.+?)\s*$");
                if (!m.Success)
                    continue;

                string title = m.Groups["t"].Value.Trim();
                title = Regex.Replace(title, @"\s+#*\s*$", "");
                return string.IsNullOrWhiteSpace(title) ? null : title;
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    /// <summary>
    /// Renderização inicial: ocorre na primeira ativação para garantir que a janela
    /// já possua <c>XamlRoot</c> e dimensões válidas.
    /// </summary>
    private async void MainWindow_Activated(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;

        await RenderAsync(_currentFilePath);
    }

    /// <summary>
    /// Pipeline principal de renderização:
    /// 1) Carrega markdown (arquivo ou página de boas-vindas)
    /// 2) Pré-processa sintaxe wiki
    /// 3) Renderiza HTML (Markdig)
    /// 4) Injeta IDs em headings + monta TOC
    /// 5) Monta HTML completo (CSS/JS locais) e navega no WebView2
    /// 6) Atualiza painéis (TOC/árvore de arquivos) e watchers
    /// </summary>
    private async Task RenderAsync(string? filePath)
    {
        if (_isClosing)
            return;

        string md;
        string? currentDirectory = null;

        if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
        {
            _currentFilePath = filePath;
            md = File.ReadAllText(filePath);
            currentDirectory = Path.GetDirectoryName(filePath);
            Title = string.Format(CultureInfo.CurrentUICulture, SR("MainWindow_TitleWithFile", "Markora — {0}"), Path.GetFileName(filePath));
        }
        else
        {
            _currentFilePath = null;
            md = LoadWelcomeMarkdown();
            Title = SR("MainWindow_Title", "Markora");
        }

        StartWatchingCurrentFile();
        BackButton.IsEnabled = _history.Count > 0;

        if (FolderPane.Visibility == Visibility.Visible
            && _folderBaseDirectory is null
            && !string.IsNullOrWhiteSpace(currentDirectory)
            && Directory.Exists(currentDirectory))
        {
            _folderBaseDirectory = currentDirectory;
            await RefreshFolderTreeAsync();
        }

        string preparedMarkdown = PreprocessWikiSyntax(md);

        var pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .Build();

        string htmlBody = Markdown.ToHtml(preparedMarkdown, pipeline);

        var tocItems = new List<TocItem>();
        htmlBody = InjectHeadingIdsAndExtractToc(htmlBody, tocItems);

        string assetsRoot = GetAssetsRoot();

        // Para a tela de boas-vindas (sem arquivo aberto), ainda precisamos de uma base
        // para carregar recursos empacotados em Assets (ex.: imagens do Welcome.md).
        // Nesses casos, mapeamos o host virtual para a pasta Assets.
        string resourceDirectory = !string.IsNullOrWhiteSpace(currentDirectory) ? currentDirectory : assetsRoot;

        string hlCss = ReadTextSafe(Path.Combine(assetsRoot, "css", "github.css"));
        string hlJs = ReadTextSafe(Path.Combine(assetsRoot, "js", "highlight.min.js"));

        await Viewer.EnsureCoreWebView2Async();

        if (_isClosing || Viewer.CoreWebView2 is null)
            return;

        UpdateVirtualHostMapping(resourceDirectory);

        string copyLabel = SR("Common_Copy", "Copiar");
        string copiedLabel = SR("Common_Copied", "Copiado");

        string hotkeysJs = @"
document.addEventListener('keydown', (e) => {
  const key = e.key;

  const isF5 = (key === 'F5');
  const isF1 = (key === 'F1');

  const isCtrlR = (e.ctrlKey && (key === 'r' || key === 'R'));
  const isCtrlO = (e.ctrlKey && (key === 'o' || key === 'O'));
  const isCtrlT = (e.ctrlKey && (key === 't' || key === 'T'));
  const isCtrlA = (e.ctrlKey && (key === 'a' || key === 'A'));

  const isAltLeft = (e.altKey && (key === 'ArrowLeft' || key === 'Left'));

  if (!(isF5 || isCtrlR || isCtrlO || isAltLeft || isCtrlT || isCtrlA || isF1)) return;

  e.preventDefault();
  e.stopPropagation();

  let msg = '';
  if (isF5 || isCtrlR) msg = 'reload';
  else if (isCtrlO) msg = 'open';
  else if (isAltLeft) msg = 'back';
  else if (isCtrlT) msg = 'toggle-toc';
  else if (isCtrlA) msg = 'toggle-files';
  else if (isF1) msg = 'about';

  if (msg && window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage(msg);
  }
}, true);
";

        string copyCodeJs = $@"
(function() {{
  const COPY_LABEL = {System.Text.Json.JsonSerializer.Serialize(copyLabel)};
  const COPIED_LABEL = {System.Text.Json.JsonSerializer.Serialize(copiedLabel)};

  const COPY_SVG = '<svg viewBox=""0 0 24 24"" aria-hidden=""true"" focusable=""false""><path fill=""currentColor"" d=""M16 1H6c-1.1 0-2 .9-2 2v12h2V3h10V1zm3 4H10c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h9c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2zm0 16h-9V7h9v14z""/></svg>';
  const CHECK_SVG = '<svg viewBox=""0 0 24 24"" aria-hidden=""true"" focusable=""false""><path fill=""currentColor"" d=""M9 16.2l-3.5-3.5L4 14.2l5 5 12-12-1.4-1.4z""/></svg>';

  function getCodeLanguage(codeEl) {{
    if (!codeEl) return null;

    // Markdig emite: <code class='language-javascript'>...
    // highlight.js pode adicionar outras classes, mas a linguagem costuma permanecer.
    const classes = (codeEl.getAttribute('class') || '').split(/\s+/).filter(Boolean);
    for (const c of classes) {{
      if (c.startsWith('language-') && c.length > 9) return c.substring(9);
      if (c.startsWith('lang-') && c.length > 5) return c.substring(5);
    }}

    return null;
  }}

  function attachCopyButtons() {{
    const blocks = document.querySelectorAll('pre > code');
    for (const codeEl of blocks) {{
      const pre = codeEl.parentElement;
      if (!pre || pre.dataset.mkCopyAttached === '1') continue;
      pre.dataset.mkCopyAttached = '1';

      let lang = getCodeLanguage(codeEl);
      if (lang) {{
        lang = String(lang).trim();
        const normalized = lang.toLowerCase();
        if (normalized === 'undefined' || normalized === 'plaintext' || normalized === 'text')
          lang = null;
      }}

      if (lang && !pre.querySelector('.mk-code-lang')) {{
        pre.classList.add('mk-has-lang');
        const badge = document.createElement('span');
        badge.className = 'mk-code-lang';
        badge.textContent = lang;
        pre.appendChild(badge);
      }}

      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'mk-copy-btn';
      btn.title = COPY_LABEL;
      btn.setAttribute('aria-label', COPY_LABEL);
      btn.innerHTML = COPY_SVG;

      btn.addEventListener('click', (e) => {{
        e.preventDefault();
        e.stopPropagation();

        const text = codeEl.innerText || codeEl.textContent || '';

        try {{
          if (window.chrome && window.chrome.webview) {{
            window.chrome.webview.postMessage(JSON.stringify({{ type: 'copy-code', text }}));
          }} else if (navigator.clipboard && navigator.clipboard.writeText) {{
            navigator.clipboard.writeText(text);
          }}
        }} catch {{
          // ignore
        }}

        btn.classList.add('copied');
        btn.title = COPIED_LABEL;
        btn.setAttribute('aria-label', COPIED_LABEL);
        btn.innerHTML = CHECK_SVG;

        window.setTimeout(() => {{
          btn.classList.remove('copied');
          btn.title = COPY_LABEL;
          btn.setAttribute('aria-label', COPY_LABEL);
          btn.innerHTML = COPY_SVG;
        }}, 1200);
      }}, true);

      pre.appendChild(btn);
    }}
  }}

  if (document.readyState === 'loading') {{
    document.addEventListener('DOMContentLoaded', attachCopyButtons, {{ once: true }});
  }} else {{
    attachCopyButtons();
  }}
}})();
";

        string linkHandlingJs = @"
document.addEventListener('click', (e) => {
  const anchor = e.target.closest('a[href]');
  if (!anchor) return;

  const href = anchor.getAttribute('href');
  if (!href || href.startsWith('#')) return;

  e.preventDefault();
  e.stopPropagation();

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage('open-link:' + href);
  }
}, true);
";

        string baseHrefTag = $"<base href=\"https://{VirtualHostName}/\" />";

        string languageTag = GetPrimaryLanguageTag();

        string html =
$@"<!doctype html>
 <html lang=""{WebUtility.HtmlEncode(languageTag)}"">
<head>
  <meta charset=""utf-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
  <title>Markora</title>

  {baseHrefTag}

  <style>{hlCss}</style>

  <style>
    :root {{ color-scheme: light; }}
    body {{
      font-family: Segoe UI, system-ui, -apple-system, Arial, sans-serif;
      margin: 24px;
      line-height: 1.55;
      background: #ffffff;
      color: #111;
    }}
    img {{ max-width: 100%; height: auto; }}
    table {{ border-collapse: collapse; margin: 16px 0; }}
    th, td {{ border: 1px solid #ddd; padding: 8px 10px; }}
    th {{ background: #f5f5f5; }}
    pre {{ position: relative; padding: 12px; overflow: auto; border-radius: 8px; background: #f6f8fa; }}
    code {{ font-family: Consolas, 'Cascadia Mono', monospace; font-size: 0.95em; }}

    blockquote {{
      margin: 16px 0;
      padding: 12px 14px;
      background: #f6f8fa;
      border-left: 4px solid #0969da;
      border-radius: 8px;
      color: #24292f;
    }}

    blockquote > :first-child {{ margin-top: 0; }}
    blockquote > :last-child {{ margin-bottom: 0; }}

    blockquote blockquote {{
      margin: 12px 0;
      background: rgba(175, 184, 193, 0.18);
      border-left-color: rgba(9, 105, 218, 0.65);
    }}

    pre.mk-has-lang {{
      padding-top: 38px;
    }}

    .mk-code-lang {{
      position: absolute;
      top: 8px;
      left: 10px;
      font-family: Segoe UI, system-ui, -apple-system, Arial, sans-serif;
      font-size: 12px;
      line-height: 18px;
      padding: 2px 8px;
      border-radius: 999px;
      border: 1px solid rgba(0, 0, 0, 0.12);
      background: rgba(255, 255, 255, 0.92);
      color: #24292f;
      user-select: none;
    }}

    .mk-copy-btn {{
      position: absolute;
      top: 8px;
      right: 8px;
      width: 32px;
      height: 32px;
      padding: 0;
      border-radius: 8px;
      border: 1px solid rgba(0, 0, 0, 0.12);
      background: rgba(255, 255, 255, 0.92);
      color: #111;
      display: flex;
      align-items: center;
      justify-content: center;
      cursor: pointer;
      opacity: 0;
      transition: opacity .12s ease;
    }}

    pre:hover .mk-copy-btn,
    pre:focus-within .mk-copy-btn {{
      opacity: 1;
    }}

    .mk-copy-btn:active {{
      transform: translateY(1px);
    }}

    .mk-copy-btn svg {{
      width: 18px;
      height: 18px;
    }}

    .mk-copy-btn.copied {{
      border-color: rgba(46, 160, 67, 0.65);
      background: rgba(230, 255, 237, 0.95);
      color: #1f883d;
    }}

    hr {{
      display: none;
    }}
  </style>
</head>
<body>
{htmlBody}

<script>
{hlJs}
</script>

<script>
  document.addEventListener('DOMContentLoaded', () => {{
    if (window.hljs) hljs.highlightAll();
  }});
</script>

<script>
{hotkeysJs}
</script>

<script>
{linkHandlingJs}
</script>

<script>
{copyCodeJs}
</script>

</body>
</html>";

        // Mensagens do WebView:
        // - reload (atalhos F5/Ctrl+R capturados no HTML)
        // - open-link:<href> (cliques em links)
        if (!_webMessageHooked && Viewer.CoreWebView2 is not null)
        {
            _webMessageHooked = true;

            Viewer.CoreWebView2.WebMessageReceived += async (_, args) =>
            {
                var msg = args.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(msg))
                    return;

                // Mensagens JSON (ex.: copiar blocos de código)
                if (msg.Length > 0 && msg[0] == '{')
                {
                    try
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(msg);
                        if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                            && doc.RootElement.TryGetProperty("type", out var typeEl))
                        {
                            string? type = typeEl.GetString();
                            if (string.Equals(type, "copy-code", StringComparison.OrdinalIgnoreCase)
                                && doc.RootElement.TryGetProperty("text", out var textEl))
                            {
                                string text = textEl.GetString() ?? string.Empty;
                                DispatcherQueue.TryEnqueue(() => CopyTextToClipboard(text));
                                return;
                            }
                        }
                    }
                    catch
                    {
                        // ignore
                    }
                }

                if (string.Equals(msg, "reload", StringComparison.OrdinalIgnoreCase))
                {
                    await RenderAsync(_currentFilePath);
                    return;
                }

                if (string.Equals(msg, "open", StringComparison.OrdinalIgnoreCase))
                {
                    OpenButton_Click(OpenButton, new RoutedEventArgs());
                    return;
                }

                if (string.Equals(msg, "back", StringComparison.OrdinalIgnoreCase))
                {
                    BackButton_Click(BackButton, new RoutedEventArgs());
                    return;
                }

                if (string.Equals(msg, "toggle-toc", StringComparison.OrdinalIgnoreCase))
                {
                    TocToggleButton.IsChecked = !(TocToggleButton.IsChecked ?? false);
                    return;
                }

                if (string.Equals(msg, "toggle-files", StringComparison.OrdinalIgnoreCase))
                {
                    FolderToggleButton.IsChecked = !(FolderToggleButton.IsChecked ?? false);
                    return;
                }

                if (string.Equals(msg, "about", StringComparison.OrdinalIgnoreCase))
                {
                    AboutButton_Click(AboutButton, new RoutedEventArgs());
                    return;
                }

                const string linkPrefix = "open-link:";
                if (msg.StartsWith(linkPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string rawHref = msg[linkPrefix.Length..];
                    await HandleLinkClickAsync(rawHref);
                }
            };
        }

        // Bloqueia navegação do WebView para fora do host virtual e abre links externos
        // no navegador padrão.
        if (!_navigationHooked && Viewer.CoreWebView2 is not null)
        {
            _navigationHooked = true;
            Viewer.CoreWebView2.NavigationStarting += async (_, args) =>
            {
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri)
                    && (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                        || uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
                {
                    args.Cancel = true;
                    await Launcher.LaunchUriAsync(uri);
                }
            };
        }

        UpdateToc(tocItems);
        Viewer.NavigateToString(html);

        SyncFolderTreeSelectionToCurrentDocument();
    }

    /// <summary>
    /// Atualiza o mapeamento de host virtual para permitir que o HTML carregue recursos locais
    /// (imagens referenciadas no Markdown) através de uma URL estável.
    /// </summary>
    private void UpdateVirtualHostMapping(string? currentDirectory)
    {
        if (Viewer.CoreWebView2 is null)
            return;

        string? normalized = (!string.IsNullOrWhiteSpace(currentDirectory) && Directory.Exists(currentDirectory))
            ? Path.GetFullPath(currentDirectory)
            : null;

        if (string.Equals(_mappedDirectory, normalized, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            Viewer.CoreWebView2.ClearVirtualHostNameToFolderMapping(VirtualHostName);
        }
        catch
        {
            // ignore
        }

        _mappedDirectory = normalized;
        if (_mappedDirectory is null)
            return;

        Viewer.CoreWebView2.SetVirtualHostNameToFolderMapping(
            VirtualHostName,
            _mappedDirectory,
            Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);
    }

    /// <summary>
    /// Constrói a árvore de TOC a partir de uma lista plana de headings com níveis.
    /// </summary>
    private void UpdateToc(IReadOnlyList<TocItem> items)
    {
        TocTree.RootNodes.Clear();

        if (items.Count == 0)
        {
            TocEmptyText.Visibility = Visibility.Visible;
            TocTree.Visibility = Visibility.Collapsed;
            return;
        }

        TocEmptyText.Visibility = Visibility.Collapsed;
        TocTree.Visibility = Visibility.Visible;

        var stack = new Stack<(int Level, TreeViewNode Node)>();
        foreach (var item in items)
        {
            var node = new TreeViewNode { Content = item, IsExpanded = true };

            while (stack.Count > 0 && item.Level <= stack.Peek().Level)
                stack.Pop();

            if (stack.Count == 0)
                TocTree.RootNodes.Add(node);
            else
                stack.Peek().Node.Children.Add(node);

            stack.Push((item.Level, node));
        }
    }

    private async void TocTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        TocItem? item = args.InvokedItem as TocItem;
        if (item is null && args.InvokedItem is TreeViewNode node)
            item = node.Content as TocItem;

        if (item is not null)
            await ScrollToHeadingAsync(item.Id);
    }

    private async void FolderTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        DocItem? doc = args.InvokedItem as DocItem;
        string? folder = args.InvokedItem as string;

        TreeViewNode? node = args.InvokedItem as TreeViewNode;
        if (doc is null && node is not null)
            doc = node.Content as DocItem;

        if (folder is null)
            folder = node?.Content as string;

        if (doc is not null)
        {
            await NavigateToDocumentAsync(doc.FilePath);
            return;
        }

        node ??= sender.SelectedNode;
        if (folder is not null && node is not null)
            node.IsExpanded = !node.IsExpanded;
    }

    /// <summary>
    /// Faz scroll suave até o elemento com ID informado dentro do WebView.
    /// </summary>
    private async Task ScrollToHeadingAsync(string id)
    {
        if (Viewer.CoreWebView2 is null || string.IsNullOrWhiteSpace(id))
            return;

        string jsId = System.Text.Json.JsonSerializer.Serialize(id);
        await Viewer.CoreWebView2.ExecuteScriptAsync($@"(function() {{
  const el = document.getElementById({jsId});
  if (!el) return;
  const rect = el.getBoundingClientRect();
  const y = rect.top + window.scrollY - 12;
  window.scrollTo({{ top: y, behavior: 'smooth' }});
}})();");
    }

    /// <summary>
    /// Garante que headings (<c>h1</c>.. <c>h4</c>) possuam um atributo <c>id</c> e
    /// extrai itens para compor o TOC.
    /// </summary>
    private static string InjectHeadingIdsAndExtractToc(string htmlBody, List<TocItem> tocItems)
    {
        var usedIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        return HeadingRegex.Replace(htmlBody, match =>
        {
            int level = int.Parse(match.Groups["level"].Value, CultureInfo.InvariantCulture);
            string attrs = match.Groups["attrs"].Value;
            string inner = match.Groups["inner"].Value;
            string title = ExtractPlainText(inner);

            if (!string.IsNullOrEmpty(attrs) && !char.IsWhiteSpace(attrs[0]))
                attrs = " " + attrs;

            string? existingId = TryExtractId(attrs);
            string id = existingId ?? CreateUniqueId(Slugify(title), usedIds);

            if (existingId is null)
            {
                if (!string.IsNullOrEmpty(attrs) && !char.IsWhiteSpace(attrs[^1]))
                    attrs += " ";

                attrs = string.IsNullOrWhiteSpace(attrs)
                    ? $" id=\"{WebUtility.HtmlEncode(id)}\""
                    : attrs + $"id=\"{WebUtility.HtmlEncode(id)}\"";
            }

            if (!string.IsNullOrWhiteSpace(title))
                tocItems.Add(new TocItem(level, title, id));

            return $"<h{level}{attrs}>{inner}</h{level}>";
        });
    }

    /// <summary>
    /// Tenta extrair o valor do atributo <c>id</c> de um trecho de atributos de tag HTML.
    /// </summary>
    private static string? TryExtractId(string attrs)
    {
        if (string.IsNullOrWhiteSpace(attrs))
            return null;

        var m = Regex.Match(attrs, "\\bid\\s*=\\s*(['\"])(?<id>.*?)\\1", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return m.Success ? m.Groups["id"].Value : null;
    }

    /// <summary>
    /// Remove tags e decodifica entidades HTML para obter texto simples.
    /// Usado para gerar títulos do TOC.
    /// </summary>
    private static string ExtractPlainText(string html)
    {
        string noTags = Regex.Replace(html, @"<[^>]+>", " ");
        string decoded = WebUtility.HtmlDecode(noTags);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    /// <summary>
    /// Gera IDs estáveis e únicos para headings.
    /// Quando <paramref name="baseId"/> já existe, adiciona sufixo numérico.
    /// </summary>
    private static string CreateUniqueId(string baseId, Dictionary<string, int> usedIds)
    {
        if (string.IsNullOrWhiteSpace(baseId))
            baseId = "section";

        if (!usedIds.TryGetValue(baseId, out int count))
        {
            usedIds[baseId] = 0;
            return baseId;
        }

        count++;
        usedIds[baseId] = count;
        return $"{baseId}-{count}";
    }

    /// <summary>
    /// Converte um texto em um "slug" (apenas letras/números e hífens), removendo acentos.
    /// </summary>
    private static string Slugify(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string normalized = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        bool prevDash = false;

        foreach (char c in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
                continue;

            if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
            {
                sb.Append(c);
                prevDash = false;
                continue;
            }

            if (char.IsWhiteSpace(c) || c is '-' or '_' or '.')
            {
                if (!prevDash && sb.Length > 0)
                {
                    sb.Append('-');
                    prevDash = true;
                }
            }
        }

        string result = sb.ToString().Trim('-').Normalize(NormalizationForm.FormC);
        return result;
    }

    /// <summary>
    /// Exibe o painel de TOC.
    /// </summary>
    private void TocToggleButton_Checked(object sender, RoutedEventArgs e)
    {
        ApplyTocVisibility(true);
    }

    /// <summary>
    /// Oculta o painel de TOC.
    /// </summary>
    private void TocToggleButton_Unchecked(object sender, RoutedEventArgs e)
    {
        ApplyTocVisibility(false);
    }

    /// <summary>
    /// Aplica visibilidade e largura do painel de TOC (inclui persistência de largura ao ocultar).
    /// </summary>
    private void ApplyTocVisibility(bool show)
    {
        if (TocPane is null || TocColumn is null || TocSplitter is null || SplitterColumn is null)
            return;

        if (!show)
        {
            if (TocColumn.ActualWidth > 0)
                _tocWidth = Math.Max(TocMinWidth, TocColumn.ActualWidth);

            SaveTocWidth(_tocWidth);
        }

        TocPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        TocSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        SplitterColumn.Width = show ? new GridLength(TocSplitterWidth) : new GridLength(0);
        TocColumn.Width = show ? new GridLength(_tocWidth) : new GridLength(0);
        TocColumn.MinWidth = show ? TocMinWidth : 0;
    }

    // --- Redimensionamento do painel de TOC (arrastar a borda) ---
    private void TocSplitter_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        TocSplitter.SetResizeCursor(true);
    }

    private void TocSplitter_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingToc)
            TocSplitter.SetResizeCursor(false);
    }

    private void TocSplitter_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (TocPane.Visibility != Visibility.Visible)
            return;

        _isResizingToc = true;
        _tocResizeStartWidth = TocColumn.ActualWidth;
        _tocResizeStartX = e.GetCurrentPoint(Root).Position.X;

        TocSplitter.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void TocSplitter_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingToc)
            return;

        double x = e.GetCurrentPoint(Root).Position.X;
        double delta = _tocResizeStartX - x;
        double newWidth = _tocResizeStartWidth + delta;

        double minWidth = Math.Max(TocMinWidth, TocColumn.MinWidth);
        double maxWidth = Math.Max(minWidth, Root.ActualWidth - 220);

        newWidth = Math.Clamp(newWidth, minWidth, maxWidth);

        _tocWidth = newWidth;
        TocColumn.Width = new GridLength(newWidth);

        e.Handled = true;
    }

    private void TocSplitter_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isResizingToc)
            return;

        _isResizingToc = false;
        TocSplitter.ReleasePointerCapture(e.Pointer);
        SaveTocWidth(_tocWidth);
        TocSplitter.SetResizeCursor(false);
        e.Handled = true;
    }

    private void TocSplitter_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isResizingToc = false;
        SaveTocWidth(_tocWidth);
        TocSplitter.SetResizeCursor(false);
    }

    /// <summary>
    /// Carrega a última largura do TOC persistida em <see cref="ApplicationData.Current"/>.
    /// </summary>
    private static double? LoadTocWidth()
    {
        try
        {
            if (ApplicationData.Current.LocalSettings.Values.TryGetValue(TocWidthSettingKey, out object? value)
                && value is double d
                && d is >= TocMinWidth and <= 1200)
            {
                return d;
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    /// <summary>
    /// Persiste a largura do TOC em configurações locais (clamp para evitar valores inválidos).
    /// </summary>
    private static void SaveTocWidth(double width)
    {
        try
        {
            width = Math.Clamp(width, TocMinWidth, 1200);
            ApplicationData.Current.LocalSettings.Values[TocWidthSettingKey] = width;
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>
    /// Carrega a última largura do painel de arquivos persistida.
    /// </summary>
    private static double? LoadFolderWidth()
    {
        try
        {
            if (ApplicationData.Current.LocalSettings.Values.TryGetValue(FolderWidthSettingKey, out object? value)
                && value is double d
                && d is >= FolderMinWidth and <= 1200)
            {
                return d;
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    /// <summary>
    /// Persiste a largura do painel de arquivos.
    /// </summary>
    private static void SaveFolderWidth(double width)
    {
        try
        {
            width = Math.Clamp(width, FolderMinWidth, 1200);
            ApplicationData.Current.LocalSettings.Values[FolderWidthSettingKey] = width;
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>
    /// Converte sintaxe wiki (links/imagens) em Markdown padrão antes de passar para o Markdig.
    /// </summary>
    private string PreprocessWikiSyntax(string markdown)
    {
        var withWikiImages = WikiImageRegex.Replace(markdown, match =>
        {
            string target = match.Groups[1].Value.Trim();
            return $"![]({NormalizeLinkTarget(target)})";
        });

        return WikiLinkRegex.Replace(withWikiImages, match =>
        {
            string target = match.Groups[1].Value.Trim();
            string label = target;

            if (target.Contains('|'))
            {
                var parts = target.Split('|', 2);
                target = parts[0].Trim();
                label = parts[1].Trim();
            }

            if (!Path.HasExtension(target))
            {
                target += ".md";
            }

            return $"[{label}]({NormalizeLinkTarget(target)})";
        });
    }

    private static string NormalizeLinkTarget(string target)
    {
        return target.Replace('\\', '/');
    }

    /// <summary>
    /// Processa links clicados no HTML renderizado.
    /// - Links web/mailto: abre externamente
    /// - Links para Markdown: navega internamente
    /// - Outros: tentativa de tratar como URL
    /// </summary>
    private async Task HandleLinkClickAsync(string href)
    {
        if (string.IsNullOrWhiteSpace(href))
            return;

        string decodedHref = Uri.UnescapeDataString(href.Trim());

        if (Uri.TryCreate(decodedHref, UriKind.Absolute, out var absoluteUri))
        {
            if (absoluteUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                || absoluteUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                || absoluteUri.Scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase))
            {
                await Launcher.LaunchUriAsync(absoluteUri);
                return;
            }

            if (absoluteUri.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase)
                && TryResolveMarkdownTarget(absoluteUri.LocalPath, out var fileTarget))
            {
                await NavigateToDocumentAsync(fileTarget);
            }

            return;
        }

        if (TryResolveMarkdownTarget(decodedHref, out var markdownPath))
        {
            await NavigateToDocumentAsync(markdownPath);
            return;
        }

        if (Uri.TryCreate($"https://{decodedHref}", UriKind.Absolute, out var probablyWeb))
        {
            await Launcher.LaunchUriAsync(probablyWeb);
        }
    }

    /// <summary>
    /// Navega para um documento mantendo histórico (para suporte ao botão Voltar).
    /// </summary>
    private async Task NavigateToDocumentAsync(string targetPath)
    {
        if (!string.IsNullOrWhiteSpace(_currentFilePath) && File.Exists(_currentFilePath))
        {
            _history.Push(_currentFilePath);
        }

        await RenderAsync(targetPath);
    }

    /// <summary>
    /// Resolve um <c>href</c> em um caminho de arquivo Markdown local.
    /// Aceita caminhos relativos e URLs <c>file://</c>.
    /// 
    /// Observação: para links sem extensão, o padrão atual é <c>.md</c>.
    /// </summary>
    private bool TryResolveMarkdownTarget(string href, out string markdownPath)
    {
        markdownPath = string.Empty;

        if (string.IsNullOrWhiteSpace(href))
            return false;

        string candidate = href.Split('#', 2)[0].Trim();
        if (string.IsNullOrWhiteSpace(candidate))
            return false;

        if (Uri.TryCreate(candidate, UriKind.Absolute, out var absoluteUri))
        {
            if (!absoluteUri.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
                return false;

            candidate = absoluteUri.LocalPath;
        }

        string baseDir = !string.IsNullOrWhiteSpace(_currentFilePath)
            ? Path.GetDirectoryName(_currentFilePath) ?? string.Empty
            : string.Empty;

        string resolvedPath = Path.IsPathRooted(candidate)
            ? candidate
            : Path.GetFullPath(Path.Combine(baseDir, candidate));

        if (!Path.HasExtension(resolvedPath))
        {
            resolvedPath += ".md";
        }

        if (!File.Exists(resolvedPath))
            return false;

        if (!string.Equals(Path.GetExtension(resolvedPath), ".md", StringComparison.OrdinalIgnoreCase))
            return false;

        markdownPath = resolvedPath;
        return true;
    }

    /// <summary>
    /// Volta para o último arquivo empilhado em <see cref="_history"/>.
    /// </summary>
    private async void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_history.Count == 0)
            return;

        string previous = _history.Pop();
        await RenderAsync(previous);
        BackButton.IsEnabled = _history.Count > 0;
    }

    /// <summary>
    /// Carrega um Markdown "Welcome" embutido em Assets para quando não há arquivo aberto.
    /// </summary>
    private string LoadWelcomeMarkdown()
    {
        try
        {
            string assets = GetAssetsRoot();

            // Tenta arquivo específico por idioma primeiro (MRT/PRI qualifier: lang-<bcp47>, ex.: Welcome.lang-en-US.md).
            foreach (string lang in Localization.GetLanguageCandidates())
            {
                string localized = Path.Combine(assets, $"Welcome.lang-{lang}.md");
                if (File.Exists(localized))
                    return File.ReadAllText(localized);

                // Compat (nomes antigos sem qualifier)
                localized = Path.Combine(assets, $"Welcome.{lang}.md");
                if (File.Exists(localized))
                    return File.ReadAllText(localized);
            }

            // Último fallback (compat)
            string welcomePath = Path.Combine(assets, "Welcome.md");
            if (File.Exists(welcomePath))
                return File.ReadAllText(welcomePath);
        }
        catch { }

        return "# Markora\n\nAbra um arquivo `.md` pelo Explorer.";
    }

    /// <summary>
    /// Obtém diretório raiz da aplicação para localizar Assets.
    /// </summary>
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

    private static string GetAssetsRoot()
    {
        string appRoot = GetAppRoot();
        string assets = Path.Combine(appRoot, "Assets");
        if (Directory.Exists(assets))
            return assets;

        // Em alguns cenários (ex.: builds com RID), os arquivos podem ficar em uma subpasta
        // win-*/Assets. Tentar encontrar automaticamente.
        try
        {
            foreach (string dir in Directory.GetDirectories(appRoot, "win-*"))
            {
                string candidate = Path.Combine(dir, "Assets");
                if (Directory.Exists(candidate))
                    return candidate;
            }
        }
        catch
        {
            // ignore
        }

        return assets;
    }

    /// <summary>
    /// Leitura de arquivo "best effort" (retorna string vazia em falha).
    /// Usado para ler assets (CSS/JS).
    /// </summary>
    private static string ReadTextSafe(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// Tenta aplicar um tamanho inicial à janela. Falhas são ignoradas.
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

    /// <summary>
    /// Inicia um <see cref="FileSystemWatcher"/> para o arquivo atual.
    /// Quando o arquivo muda, chama <see cref="RenderAsync"/> com debounce.
    /// </summary>
    private void StartWatchingCurrentFile()
    {
        StopWatching();

        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
            return;

        var dir = Path.GetDirectoryName(_currentFilePath);
        var name = Path.GetFileName(_currentFilePath);

        if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(name))
            return;

        _watcher = new FileSystemWatcher(dir, name)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true
        };

        _watcher.Changed += OnWatchedFileChanged;
        _watcher.Renamed += OnWatchedFileRenamedOrDeleted;
        _watcher.Deleted += OnWatchedFileRenamedOrDeleted;
    }

    /// <summary>
    /// Interrompe o watcher e libera recursos.
    /// </summary>
    private void StopWatching()
    {
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Changed -= OnWatchedFileChanged;
            _watcher.Renamed -= OnWatchedFileRenamedOrDeleted;
            _watcher.Deleted -= OnWatchedFileRenamedOrDeleted;
            _watcher.Dispose();
            _watcher = null;
        }

        _reloadDebounceTimer?.Dispose();
        _reloadDebounceTimer = null;
    }

    /// <summary>
    /// Dispara quando o arquivo atual é salvo. Usa debounce para evitar múltiplos reloads.
    /// </summary>
    private void OnWatchedFileChanged(object sender, FileSystemEventArgs e)
    {
        _reloadDebounceTimer?.Dispose();
        _reloadDebounceTimer = new Timer(_ =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!string.IsNullOrWhiteSpace(_currentFilePath) && File.Exists(_currentFilePath))
                    _ = RenderAsync(_currentFilePath);
            });
        }, null, _reloadDebounce, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Se o arquivo foi renomeado/excluído, para o watcher e volta para a tela de boas-vindas.
    /// </summary>
    private void OnWatchedFileRenamedOrDeleted(object sender, FileSystemEventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            StopWatching();
            _ = RenderAsync(null);
        });
    }

    private static void CopyTextToClipboard(string text)
    {
        try
        {
            var data = new DataPackage();
            data.SetText(text ?? string.Empty);
            Clipboard.SetContent(data);
            Clipboard.Flush();
        }
        catch
        {
            // ignore
        }
    }
}
