using Microsoft.Web.WebView2.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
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
        private string _storageFile;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        private string _storageDirectory;
        private string _activeOrigin;
        private string _storageScriptId;
        private Uri _serverUri;
        private bool _webViewReady;
        private bool _isLocalMode = true;
        private bool _isClosing;
        private bool _allowClose;
        private bool _closeInProgress;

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

        private void ApplyFullscreenBounds()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;
            ShowInTaskbar = false;
            Topmost = true;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyFullscreenBounds();
            try
            {
                // Borderless full-screen: cover the Windows taskbar and pinned apps.
                WindowState = WindowState.Normal;
                Left = 0;
                Top = 0;
                Width = SystemParameters.PrimaryScreenWidth;
                Height = SystemParameters.PrimaryScreenHeight;
                Topmost = true;
                LoadingText.Text = "Preparando os arquivos locais e o navegador integrado...";
                _configurationDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Algorithomus");
                Directory.CreateDirectory(_configurationDirectory);
                _serverUrlFile = Path.Combine(_configurationDirectory, "server-url.txt");
                _storageFile = Path.Combine(_configurationDirectory, "phone-storage.json");
                _serverUri = ReadConfiguredServerUri();

                _localRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "www");
                if (!File.Exists(Path.Combine(_localRoot, "index.html")))
                {
                    throw new FileNotFoundException(
                        "A cópia offline do Algorithomus não foi encontrada. Reinstale o aplicativo.",
                        Path.Combine(_localRoot, "index.html"));
                }

                string localDataRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Algorithomus");
                string userDataFolder = Path.Combine(localDataRoot, "WebView2");
                _storageDirectory = Path.Combine(localDataRoot, "PersistentStorage");
                Directory.CreateDirectory(userDataFolder);
                Directory.CreateDirectory(_storageDirectory);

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
                string desktopScript = File.ReadAllText(Path.Combine(assetDirectory, "windows-desktop.js"));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(layoutScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(gamepadScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(desktopScript);

                core.NavigationCompleted += Core_NavigationCompleted;
                core.NewWindowRequested += Core_NewWindowRequested;
                core.DownloadStarting += Core_DownloadStarting;
                core.ProcessFailed += Core_ProcessFailed;
                core.WebMessageReceived += Core_WebMessageReceived;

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
                _allowClose = true;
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
                        await NavigateWithStorageAsync(_serverUri.AbsoluteUri);
                    }
                }
                else
                {
                    StatusText.Text = "Modo offline — arquivos locais";
                    if (forceNavigation || !_isLocalMode)
                        await NavigateToLocalCopyAsync();
                }
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private async Task NavigateToLocalCopyAsync()
        {
            if (!_webViewReady || _isClosing)
                return;

            _isLocalMode = true;
            LoadingText.Text = "Abrindo a versão local incluída no instalador...";
            LoadingOverlay.Visibility = Visibility.Visible;
            await NavigateWithStorageAsync(LocalIndexUrl);
        }

        private async Task NavigateWithStorageAsync(string url)
        {
            if (!_webViewReady || _isClosing)
                return;

            Uri target;
            if (!Uri.TryCreate(url, UriKind.Absolute, out target))
                throw new InvalidOperationException("O endereço do Algorithomus é inválido.");

            _activeOrigin = target.GetLeftPart(UriPartial.Authority);
            string snapshotPath = GetStorageSnapshotPath();
            string savedJson = "{}";
            try
            {
                if (File.Exists(snapshotPath))
                {
                    string candidate = File.ReadAllText(snapshotPath, Encoding.UTF8);
                    if (!String.IsNullOrWhiteSpace(candidate) && candidate.TrimStart().StartsWith("{"))
                        savedJson = candidate;
                }
            }
            catch
            {
                savedJson = "{}";
            }

            string assetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
            string template = File.ReadAllText(Path.Combine(assetDirectory, "windows-storage.js"));
            string script = template
                .Replace("__ALG_ORIGIN_LITERAL__", ToJavaScriptStringLiteral(_activeOrigin))
                .Replace("__ALG_STORAGE_LITERAL__", ToJavaScriptStringLiteral(savedJson));

            CoreWebView2 core = Browser.CoreWebView2;
            if (!String.IsNullOrEmpty(_storageScriptId))
            {
                try { core.RemoveScriptToExecuteOnDocumentCreated(_storageScriptId); }
                catch { }
                _storageScriptId = null;
            }

            _storageScriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
            if (_isClosing) return;
            core.Navigate(target.AbsoluteUri);
        }

        private string GetStorageSnapshotPath()
        {
            // One shared snapshot keeps local data consistent when switching
            // between the online site and the packaged offline copy.
            return Path.Combine(_storageDirectory, "browser-storage.json");
        }

        private static string ToJavaScriptStringLiteral(string value)
        {
            StringBuilder builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            foreach (char character in value)
            {
                switch (character)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (character < 32 || character == '\u2028' || character == '\u2029')
                            builder.Append("\\u").Append(((int)character).ToString("x4"));
                        else
                            builder.Append(character);
                        break;
                }
            }
            builder.Append('"');
            return builder.ToString();
        }

        private void Core_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch { return; }

            if (message == "algorithomus:exit")
            {
                Dispatcher.BeginInvoke(new Action(() => Close()));
                return;
            }

            if (String.IsNullOrWhiteSpace(message) || message.Length > 12000000 ||
                !message.TrimStart().StartsWith("{") || String.IsNullOrEmpty(_activeOrigin))
                return;

            Uri source;
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out source))
                return;
            string sourceOrigin = source.GetLeftPart(UriPartial.Authority);
            if (!String.Equals(sourceOrigin, _activeOrigin, StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                string destination = GetStorageSnapshotPath();
                string temporary = destination + ".tmp";
                File.WriteAllText(temporary, message, Encoding.UTF8);
                if (File.Exists(destination))
                {
                    try
                    {
                        File.Replace(temporary, destination, null);
                    }
                    catch
                    {
                        if (File.Exists(destination)) File.Delete(destination);
                        File.Move(temporary, destination);
                    }
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            catch
            {
                // WebView2's own persistent profile remains a second save layer.
            }
        }

        private async Task FlushAndCloseAsync()
        {
            if (_closeInProgress) return;
            _closeInProgress = true;
            try
            {
                if (Browser != null && Browser.CoreWebView2 != null)
                {
                    await Browser.CoreWebView2.ExecuteScriptAsync(
                        "try { if (window.__algorithomusPersistNow) window.__algorithomusPersistNow(); } catch (e) {}");
                    await Task.Delay(350);
                }
            }
            catch { }

            _allowClose = true;
            Close();
        }

        private async Task NavigateToLocalCopyFromEventAsync()
        {
            try
            {
                await NavigateToLocalCopyAsync();
            }
            catch (Exception ex)
            {
                LoadingText.Text = "Não foi possível abrir a cópia local do Algorithomus.";
                StatusText.Text = "Falha ao abrir arquivos locais";
                MessageBox.Show(ex.Message, "Algorithomus", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Core_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (_isClosing) return;
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch { return; }

            if (message == "algorithomus:exit")
            {
                Close();
                return;
            }

            try
            {
                Dictionary<string, object> payload = _json.Deserialize<Dictionary<string, object>>(message);
                if (payload == null || !payload.ContainsKey("type") ||
                    !String.Equals(Convert.ToString(payload["type"]), "algorithomus-storage", StringComparison.Ordinal) ||
                    !payload.ContainsKey("origin") || !payload.ContainsKey("values"))
                    return;

                string origin = Convert.ToString(payload["origin"]);
                if (String.IsNullOrWhiteSpace(origin) || origin.Length > 512) return;
                Dictionary<string, object> all = new Dictionary<string, object>();
                if (File.Exists(_storageFile))
                {
                    try { all = _json.Deserialize<Dictionary<string, object>>(File.ReadAllText(_storageFile)) ?? all; }
                    catch { all = new Dictionary<string, object>(); }
                }
                all[origin] = payload["values"];
                string tempFile = _storageFile + ".tmp";
                File.WriteAllText(tempFile, _json.Serialize(all));
                if (File.Exists(_storageFile)) File.Replace(tempFile, _storageFile, null);
                else File.Move(tempFile, _storageFile);
            }
            catch
            {
                // A malformed or oversized browser message must not crash the game.
            }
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
                _ = NavigateToLocalCopyFromEventAsync();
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
                            _ = NavigateToLocalCopyFromEventAsync();
                        else
                            _ = NavigateWithStorageAsync(_serverUri.AbsoluteUri);
                    }
                    catch
                    {
                        _ = NavigateToLocalCopyFromEventAsync();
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

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool altF4 = (e.Key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) ||
                         (e.Key == Key.System && e.SystemKey == Key.F4 &&
                          (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt);
            if (e.Key == Key.Escape || altF4)
            {
                e.Handled = true;
                Close();
                return;
            }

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
            if (!_allowClose && !_isClosing && _webViewReady)
            {
                e.Cancel = true;
                _ = FlushAndCloseAsync();
                return;
            }

            _isClosing = true;
            _networkTimer.Stop();
            NetworkChange.NetworkAvailabilityChanged -= NetworkAvailabilityChanged;
            _httpClient.Dispose();
        }
    }
}