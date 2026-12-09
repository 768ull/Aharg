using Microsoft.Web.WebView2.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Algorithomus.Windows
{
    public partial class MainWindow : Window
    {
        private const string DefaultServerUrl = "https://algorithomus.com.br/";
        private const string LocalHostName = "appassets.algorithomus.local";
        private readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        });
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer _networkTimer = new DispatcherTimer();
        private string _configurationDirectory;
        private string _serverUrlFile;
        private string _localRoot;
        private Uri _serverUri;
        private bool _webViewReady;
        private bool _isLocalMode = true;
        private bool _isClosing;

        private string LocalIndexUrl
        {
            get { return "https://" + LocalHostName + "/index.html"; }
        }

        public MainWindow()
        {
            InitializeComponent();
            _httpClient.Timeout = TimeSpan.FromSeconds(8);
            _networkTimer.Interval = TimeSpan.FromSeconds(25);
            _networkTimer.Tick += async (sender, args) => await RefreshConnectionAsync(false);
            NetworkChange.NetworkAvailabilityChanged += NetworkAvailabilityChanged;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                LoadingText.Text = "Preparando os arquivos locais e o navegador integrado...";
                _configurationDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Algorithomus");
                Directory.CreateDirectory(_configurationDirectory);
                _serverUrlFile = Path.Combine(_configurationDirectory, "server-url.txt");
                _serverUri = ReadConfiguredServerUri();

                _localRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "www");
                if (!File.Exists(Path.Combine(_localRoot, "index.html")))
                {
                    throw new FileNotFoundException(
                        "A cópia offline do Algorithomus não foi encontrada. Reinstale o aplicativo.",
                        Path.Combine(_localRoot, "index.html"));
                }

                string userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Algorithomus",
                    "WebView2");
                Directory.CreateDirectory(userDataFolder);

                CoreWebView2Environment environment =
                    await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await Browser.EnsureCoreWebView2Async(environment);

                CoreWebView2 core = Browser.CoreWebView2;
                core.Settings.IsScriptEnabled = true;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = true;

                core.SetVirtualHostNameToFolderMapping(
                    LocalHostName,
                    _localRoot,
                    CoreWebView2HostResourceAccessKind.Allow);

                string assetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
                string layoutScript = File.ReadAllText(Path.Combine(assetDirectory, "windows-layout.js"));
                string gamepadScript = File.ReadAllText(Path.Combine(assetDirectory, "windows-gamepad.js"));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(layoutScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(gamepadScript);

                core.NavigationCompleted += Core_NavigationCompleted;
                core.NewWindowRequested += Core_NewWindowRequested;
                core.DownloadStarting += Core_DownloadStarting;
                core.ProcessFailed += Core_ProcessFailed;

                _webViewReady = true;
                _networkTimer.Start();
                await RefreshConnectionAsync(true);
            }
            catch (Exception ex)
            {
                LoadingText.Text = "Não foi possível iniciar o navegador integrado.";
                MessageBox.Show(
                    "O Algorithomus não conseguiu iniciar o Microsoft Edge WebView2 Runtime.\n\n" +
                    ex.Message +
                    "\n\nReinstale o aplicativo para instalar as dependências incluídas.",
                    "Algorithomus — erro de inicialização",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Close();
            }
        }

        private Uri ReadConfiguredServerUri()
        {
            string value = DefaultServerUrl;
            if (File.Exists(_serverUrlFile))
            {
                string configured = File.ReadAllText(_serverUrlFile).Trim();
                if (!String.IsNullOrWhiteSpace(configured))
                    value = configured;
            }
            else
            {
                File.WriteAllText(_serverUrlFile, DefaultServerUrl + Environment.NewLine);
            }

            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException(
                    "O endereço configurado em server-url.txt não é uma URL HTTP ou HTTPS válida.");
            }
            return uri;
        }

        private async Task<bool> IsServerReachableAsync()
        {
            try
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, _serverUri))
                using (HttpResponseMessage response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead))
                {
                    return (int)response.StatusCode < 500;
                }
            }
            catch
            {
                return false;
            }
        }

        private async Task RefreshConnectionAsync(bool forceNavigation)
        {
            if (!_webViewReady || _isClosing)
                return;

            await _refreshLock.WaitAsync();
            try
            {
                bool serverAvailable = await IsServerReachableAsync();
                if (_isClosing || !_webViewReady)
                    return;

                if (serverAvailable)
                {
                    StatusText.Text = "Servidor conectado";
                    if (forceNavigation || _isLocalMode)
                    {
                        _isLocalMode = false;
                        LoadingText.Text = "Conectando ao servidor Algorithomus...";
                        LoadingOverlay.Visibility = Visibility.Visible;
                        Browser.CoreWebView2.Navigate(_serverUri.AbsoluteUri);
                    }
                }
                else
                {
                    StatusText.Text = "Modo offline — arquivos locais";
                    if (forceNavigation || !_isLocalMode)
                        NavigateToLocalCopy();
                }
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private void NavigateToLocalCopy()
        {
            if (!_webViewReady || _isClosing)
                return;

            _isLocalMode = true;
            LoadingText.Text = "Abrindo a versão local incluída no instalador...";
            LoadingOverlay.Visibility = Visibility.Visible;
            Browser.CoreWebView2.Navigate(LocalIndexUrl);
        }

        private void Core_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (_isClosing)
                return;

            if (e.IsSuccess)
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            if (!_isLocalMode)
            {
                StatusText.Text = "Servidor indisponível — usando arquivos locais";
                NavigateToLocalCopy();
            }
            else
            {
                LoadingText.Text = "A cópia local não conseguiu abrir. Feche e abra o aplicativo novamente.";
                LoadingOverlay.Visibility = Visibility.Visible;
            }
        }

        private void Core_NewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            if (String.IsNullOrWhiteSpace(e.Uri))
                return;

            Uri uri;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Não foi possível abrir o link externo.\n\n" + ex.Message,
                        "Algorithomus", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void Core_DownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs e)
        {
            try
            {
                string downloadDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads",
                    "Algorithomus");
                Directory.CreateDirectory(downloadDirectory);
                string name = Path.GetFileName(e.ResultFilePath);
                if (String.IsNullOrWhiteSpace(name))
                    name = "download-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                e.ResultFilePath = Path.Combine(downloadDirectory, name);
            }
            catch
            {
                // Keep WebView2's normal download handling if the custom folder fails.
            }
        }

        private void Core_ProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            if (_isClosing)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_webViewReady && !_isClosing)
                {
                    StatusText.Text = "Reiniciando o navegador integrado...";
                    try
                    {
                        if (_isLocalMode)
                            Browser.CoreWebView2.Navigate(LocalIndexUrl);
                        else
                            Browser.CoreWebView2.Navigate(_serverUri.AbsoluteUri);
                    }
                    catch
                    {
                        NavigateToLocalCopy();
                    }
                }
            }));
        }

        private void NetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            if (_isClosing)
                return;

            Dispatcher.BeginInvoke(new Action(async () =>
            {
                await RefreshConnectionAsync(false);
            }));
        }

        private async void Reload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _serverUri = ReadConfiguredServerUri();
                await RefreshConnectionAsync(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Endereço do servidor inválido",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ConfigureServer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!File.Exists(_serverUrlFile))
                    File.WriteAllText(_serverUrlFile, DefaultServerUrl + Environment.NewLine);

                Process.Start(new ProcessStartInfo("notepad.exe", "\"" + _serverUrlFile + "\"")
                {
                    UseShellExecute = true
                });

                MessageBox.Show(
                    "O arquivo foi aberto no Bloco de Notas.\n\n" +
                    "Deixe o endereço oficial para usar o servidor da internet. " +
                    "Para um servidor na sua rede Wi-Fi local, substitua pelo endereço HTTP ou HTTPS do computador servidor, " +
                    "por exemplo: http://192.168.1.20:8080/\n\n" +
                    "Salve o arquivo e clique em Recarregar.",
                    "Servidor do Algorithomus",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Não foi possível abrir a configuração.\n\n" + ex.Message,
                    "Algorithomus", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5)
            {
                e.Handled = true;
                try
                {
                    _serverUri = ReadConfiguredServerUri();
                    await RefreshConnectionAsync(true);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Algorithomus",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            _networkTimer.Stop();
            NetworkChange.NetworkAvailabilityChanged -= NetworkAvailabilityChanged;
            _httpClient.Dispose();
        }
    }
}