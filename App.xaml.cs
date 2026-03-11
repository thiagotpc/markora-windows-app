using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.Resources.Core;
using Windows.Globalization;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Storage;
using System.Globalization;

using WinAppLanguages = Windows.Globalization.ApplicationLanguages;
using MrtAppLanguages = Microsoft.Windows.Globalization.ApplicationLanguages;
using WinResourceContext = Windows.ApplicationModel.Resources.Core.ResourceContext;
using WinResourceManager = Windows.ApplicationModel.Resources.Core.ResourceManager;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Markora
{
    /// <summary>
     /// Entry point da aplicação WinUI.
     /// Responsável por:
     /// - Interpretar os argumentos de inicialização (ex.: caminho de arquivo passado via linha de comando)
     /// - Criar e ativar a janela principal.
    /// </summary>
    public partial class App : Application
    {
        /// <summary>
        /// Caminho de arquivo opcional detectado na inicialização.
        /// Usado para abrir diretamente um documento ao iniciar a aplicação.
        /// </summary>
        public string? StartupFilePath { get; private set; }

        private Window? _window;

        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        public App()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Invoked when the application is launched.
        /// </summary>
        /// <param name="args">Details about the launch request and process.</param>
        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            // Preferir argumento explícito (--lang) ao valor persistido.
            string? langTag = null;
            string? candidate = null;
            string? fileArg = null;

            try
            {
                var argv = Environment.GetCommandLineArgs();
                for (int i = 1; i < argv.Length; i++)
                {
                    if (string.Equals(argv[i], "--lang", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < argv.Length)
                    {
                        langTag = argv[i + 1];
                        i++;
                        continue;
                    }

                    if (string.Equals(argv[i], "--file", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < argv.Length)
                    {
                        fileArg = argv[i + 1];
                        i++;
                        continue;
                    }

                    if (candidate is null)
                        candidate = argv[i];
                }
            }
            catch
            {
                // ignore
            }

            if (string.IsNullOrWhiteSpace(langTag))
            {
                try
                {
                    if (ApplicationData.Current.LocalSettings.Values.TryGetValue("LanguageOverride", out var lang)
                        && lang is string persisted
                        && !string.IsNullOrWhiteSpace(persisted))
                    {
                        langTag = persisted;
                    }
                }
                catch
                {
                    // ignore
                }
            }

            if (!string.IsNullOrWhiteSpace(langTag))
            {
                try
                {
                    WinAppLanguages.PrimaryLanguageOverride = langTag;
                }
                catch
                {
                    // ignore
                }

                try
                {
                    MrtAppLanguages.PrimaryLanguageOverride = langTag;
                }
                catch
                {
                    // ignore
                }

                try
                {
                    WinResourceContext.SetGlobalQualifierValue("Language", langTag);
                    WinResourceContext.GetForViewIndependentUse().Reset();
                }
                catch
                {
                    // ignore
                }

                try
                {
                    WinResourceManager.Current.DefaultContext.QualifierValues["Language"] = langTag;
                    WinResourceManager.Current.DefaultContext.Reset();
                }
                catch
                {
                    // ignore
                }

                try
                {
                    var culture = CultureInfo.GetCultureInfo(langTag);
                    CultureInfo.DefaultThreadCurrentCulture = culture;
                    CultureInfo.DefaultThreadCurrentUICulture = culture;
                }
                catch
                {
                    // ignore
                }
            }

            // WinUI pode entregar args.Arguments vazio dependendo do modelo de ativação.
            // Por isso há um fallback para Environment.GetCommandLineArgs().

            // Mantém compat: se args.Arguments vier preenchido, usa como fallback do candidate.
            if (string.IsNullOrWhiteSpace(fileArg) && string.IsNullOrWhiteSpace(candidate))
                candidate = string.IsNullOrWhiteSpace(args.Arguments) ? null : args.Arguments.Trim('"');

            // Preferir --file explícito; caso contrário, usa o candidate.
            StartupFilePath = string.IsNullOrWhiteSpace(fileArg) ? candidate : fileArg;

            _window = new MainWindow(StartupFilePath);
            _window.Activate();
        }
    }
}
