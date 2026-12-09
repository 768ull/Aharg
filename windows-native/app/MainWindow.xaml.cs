using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        private readonly JavaScriptSerializer _json =
            new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        private string _configurationDirectory;
        private string _serverUrlFile;
        private string _localRoot;
        private string _storageDirectory;
        private string _storageScriptId;
        private string _activeOrigin;
        private Uri _serverUri;
        private bool _webViewReady;
        private bool _isLocalMode = true;
        private bool _isClosing;
        private bool _allowClose;
        private bool _closeInProgress;
        private readonly List<TaskbarWindowState> _taskbarWindows = new List<TaskbarWindowState>();
        private bool _taskbarStateCaptured;

        private const int SwHide = 0;
        private const int SwShow = 5;

        private sealed class TaskbarWindowState
        {
            public IntPtr Handle;
            public bool WasVisible;
        }

        private delegate bool EnumWindowsCallback(IntPtr windowHandle, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr windowHandle, StringBuilder className, int maxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr windowHandle);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr windowHandle, int command);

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
            AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;
        }

        private void CurrentDomain_ProcessExit(object sender, EventArgs e)
        {
            try { RestoreWindowsTaskbar(); }
            catch { }
        }

        private void ApplyFullscreenBounds()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;
            ShowInTaskbar = false;
            Topmost = true;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            HideWindowsTaskbar();
        }

        private void HideWindowsTaskbar()
        {
            if (!_taskbarStateCaptured)
            {
                _taskbarWindows.Clear();
                EnumWindows(delegate(IntPtr handle, IntPtr lParam)
                {
                    StringBuilder className = new StringBuilder(128);
                    GetClassName(handle, className, className.Capacity);
                    string name = className.ToString();
                    if (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")
                    {
                        _taskbarWindows.Add(new TaskbarWindowState
                        {
                            Handle = handle,
                            WasVisible = IsWindowVisible(handle)
                        });
                    }
                    return true;
                }, IntPtr.Zero);
                _taskbarStateCaptured = true;
            }

            foreach (TaskbarWindowState taskbar in _taskbarWindows)
            {
                if (taskbar.WasVisible)
                    ShowWindow(taskbar.Handle, SwHide);
            }
        }

        private void RestoreWindowsTaskbar()
        {
            foreach (TaskbarWindowState taskbar in _taskbarWindows)
            {
                if (taskbar.WasVisible)
                    ShowWindow(taskbar.Handle, SwShow);
            }
            _taskbarWindows.Clear();
            _taskbarStateCaptured = false;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyFullscreenBounds();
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
                    throw new FileNotFoundException(
                        "A cópia offline do Algorithomus não foi encontrada. Reinstale o aplicativo.",
                        Path.Combine(_localRoot, "index.html"));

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
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    File.ReadAllText(Path.Combine(assetDirectory, "windows-layout.js")));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    File.ReadAllText(Path.Combine(assetDirectory, "windows-gamepad.js")));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(
                    File.ReadAllText(Path.Combine(assetDirectory, "windows-desktop.js")));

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

        private void Window_Activated(object sender, EventArgs e)
        {
            if (!_isClosing)
                ApplyFullscreenBounds();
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

        private string GetStorageSnapshotPath()
        {
            return Path.Combine(_storageDirectory, "browser-storage.json");
        }

        private async Task NavigateWithStorageAsync(string url)
        {
            if (!_webViewReady || _isClosing)
                return;

            Uri target;
            if (!Uri.TryCreate(url, UriKind.Absolute, out target))
                throw new InvalidOperationException("O endereço do Algorithomus é inválido.");

            _activeOrigin = target.GetLeftPart(UriPartial.Authority);
            string savedJson = "{}";
            string snapshotPath = GetStorageSnapshotPath();

            try
            {
                if (File.Exists(snapshotPath))
                {
                    string candidate = File.ReadAllText(snapshotPath, Encoding.UTF8);
                    object parsed = _json.DeserializeObject(candidate);
                    if (parsed is Dictionary<string, object>)
                        savedJson = candidate;
                }
            }
            catch
            {
                // A cópia do WebView2 também permanece disponível como segunda camada.
            }

            string assetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
            string template = File.ReadAllText(Path.Combine(assetDirectory, "windows-storage.js"));
            string script = template.Replace("__ALG_STORAGE_LITERAL__", savedJson);

            CoreWebView2 core = Browser.CoreWebView2;
            if (!String.IsNullOrEmpty(_storageScriptId))
            {
                try { core.RemoveScriptToExecuteOnDocumentCreated(_storageScriptId); }
                catch { }
                _storageScriptId = null;
            }

            _storageScriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
            if (!_isClosing)
                core.Navigate(target.AbsoluteUri);
        }

        private void SaveStorageSnapshot(string message, string sourceOrigin)
        {
            if (String.IsNullOrWhiteSpace(message) || message.Length > 12000000 ||
                String.IsNullOrEmpty(sourceOrigin))
                return;

            Uri sourceUri;
            if (!Uri.TryCreate(sourceOrigin, UriKind.Absolute, out sourceUri) ||
                (sourceUri.Scheme != Uri.UriSchemeHttp && sourceUri.Scheme != Uri.UriSchemeHttps))
                return;

            try
            {
                Dictionary<string, object> payload =
                    _json.Deserialize<Dictionary<string, object>>(message);
                if (payload == null || !payload.ContainsKey("type") ||
                    !String.Equals(Convert.ToString(payload["type"]), "algorithomus-storage", StringComparison.Ordinal) ||
                    !payload.ContainsKey("origin") || !payload.ContainsKey("values") ||
                    !String.Equals(Convert.ToString(payload["origin"]), sourceOrigin, StringComparison.OrdinalIgnoreCase))
                    return;

                Dictionary<string, object> values = payload["values"] as Dictionary<string, object>;
                if (values == null)
                    return;

                bool isTopLevel = payload.ContainsKey("topLevel") &&
                    String.Equals(Convert.ToString(payload["topLevel"]), "true", StringComparison.OrdinalIgnoreCase);

                string destination = GetStorageSnapshotPath();
                Dictionary<string, object> snapshot = new Dictionary<string, object>();
                if (File.Exists(destination))
                {
                    try
                    {
                        Dictionary<string, object> existing =
                            _json.Deserialize<Dictionary<string, object>>(File.ReadAllText(destination, Encoding.UTF8));
                        if (existing != null)
                            snapshot = existing;
                    }
                    catch
                    {
                        // Start a clean versioned snapshot if the previous file is damaged.
                    }
                }

                Dictionary<string, object> origins =
                    snapshot.ContainsKey("origins") && snapshot["origins"] is Dictionary<string, object>
                        ? (Dictionary<string, object>)snapshot["origins"]
                        : new Dictionary<string, object>();

                Dictionary<string, object> shared =
                    snapshot.ContainsKey("shared") && snapshot["shared"] is Dictionary<string, object>
                        ? (Dictionary<string, object>)snapshot["shared"]
                        : null;

                // Migrate the previous flat localStorage snapshot into the shared phone bucket.
                if (shared == null && snapshot.Count > 0 && !snapshot.ContainsKey("version") &&
                    !snapshot.ContainsKey("origins"))
                {
                    shared = new Dictionary<string, object>
                    {
                        { "localStorage", snapshot },
                        { "sessionStorage", new Dictionary<string, object>() }
                    };
                }

                if (isTopLevel)
                {
                    shared = values;
                }
                else
                {
                    origins[sourceOrigin] = values;
                }

                if (shared == null)
                {
                    shared = new Dictionary<string, object>
                    {
                        { "localStorage", new Dictionary<string, object>() },
                        { "sessionStorage", new Dictionary<string, object>() }
                    };
                }

                snapshot = new Dictionary<string, object>
                {
                    { "version", 3 },
                    { "shared", shared },
                    { "origins", origins },
                    { "updatedUtc", DateTime.UtcNow.ToString("o") }
                };

                string temporary = destination + ".tmp";
                File.WriteAllText(temporary, _json.Serialize(snapshot), new UTF8Encoding(false));

                if (File.Exists(destination))
                {
                    try
                    {
                        File.Replace(temporary, destination, null);
                    }
                    catch
                    {
                        // Keep the old file until the new snapshot is safely written.
                        string backup = destination + ".bak";
                        if (File.Exists(backup)) File.Delete(backup);
                        File.Move(destination, backup);
                        try
                        {
                            File.Move(temporary, destination);
                            File.Delete(backup);
                        }
                        catch
                        {
                            if (!File.Exists(destination) && File.Exists(backup))
                                File.Move(backup, destination);
                            throw;
                        }
                    }
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            catch (Exception ex)
            {
                try
                {
                    string logPath = Path.Combine(_storageDirectory, "autosave-errors.log");
                    File.AppendAllText(logPath,
                        DateTime.UtcNow.ToString("o") + " " + ex + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch { }
            }
        }
        private void Core_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (_isClosing)
                return;

            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch { return; }

            if (message == "algorithomus:exit")
            {
                Dispatcher.BeginInvoke(new Action(() => _ = FlushAndCloseAsync()));
                return;
            }

            if (message == "algorithomus:configure-server")
            {
                Dispatcher.BeginInvoke(new Action(() => ConfigureServer_Click(this, new RoutedEventArgs())));
                return;
            }

            if (message == "algorithomus:reload")
            {
                Dispatcher.BeginInvoke(new Action(() => Reload_Click(this, new RoutedEventArgs())));
                return;
            }

            Uri source;
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out source))
                return;

            SaveStorageSnapshot(message, source.GetLeftPart(UriPartial.Authority));
        }

        private async Task FlushAndCloseAsync()
        {
            if (_closeInProgress)
                return;

            _closeInProgress = true;
            try
            {
                if (Browser != null && Browser.CoreWebView2 != null)
                {
                    await Browser.CoreWebView2.ExecuteScriptAsync(
                        "try { if (window.__algorithomusPersistNow) window.__algorithomusPersistNow(); } catch (e) {}");
                    await Task.Delay(750);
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
                MessageBox.Show(ex.Message, "Algorithomus",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Core_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (_isClosing)
                return;

            if (e.IsSuccess)
            {
                // Follow a server redirect (for example to a canonical host)
                // so autosave validates the origin that WebView2 actually loaded.
                Uri currentPage = Browser.Source;
                if (currentPage != null &&
                    (currentPage.Scheme == Uri.UriSchemeHttp || currentPage.Scheme == Uri.UriSchemeHttps))
                {
                    _activeOrigin = currentPage.GetLeftPart(UriPartial.Authority);
                }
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
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads", "Algorithomus");
                Directory.CreateDirectory(directory);

                string name = Path.GetFileName(e.ResultFilePath);
                if (String.IsNullOrWhiteSpace(name))
                    name = "download-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                e.ResultFilePath = Path.Combine(directory, name);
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
                if (!_webViewReady || _isClosing)
                    return;

                StatusText.Text = "Reiniciando o navegador integrado...";
                if (_isLocalMode)
                    _ = NavigateToLocalCopyFromEventAsync();
                else
                    _ = NavigateWithStorageAsync(_serverUri.AbsoluteUri);
            }));
        }

        private void NetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            if (_isClosing)
                return;

            Dispatcher.BeginInvoke(new Action(async () =>
                await RefreshConnectionAsync(false)));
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

                // Let Notepad appear above the borderless game window.
                Topmost = false;
                Process.Start(new ProcessStartInfo(
                    "notepad.exe", "\"" + _serverUrlFile + "\"")
                {
                    UseShellExecute = true
                });

                StatusText.Text = "Configuração aberta no Bloco de Notas — salve e clique em Recarregar.";
            }
            catch (Exception ex)
            {
                Topmost = true;
                MessageBox.Show("Não foi possível abrir a configuração.\n\n" + ex.Message,
                    "Algorithomus", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            _ = FlushAndCloseAsync();
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool altF4 =
                (e.Key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) ||
                (e.Key == Key.System && e.SystemKey == Key.F4 &&
                 (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt);

            if (e.Key == Key.Escape || altF4)
            {
                e.Handled = true;
                await FlushAndCloseAsync();
                return;
            }

            if (e.Key == Key.S &&
                (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) ==
                (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                ConfigureServer_Click(this, new RoutedEventArgs());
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
            RestoreWindowsTaskbar();
            _networkTimer.Stop();
            NetworkChange.NetworkAvailabilityChanged -= NetworkAvailabilityChanged;
            _httpClient.Dispose();
        }
    }
}