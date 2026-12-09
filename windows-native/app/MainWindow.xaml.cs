using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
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
using System.Windows.Interop;
using System.Windows.Threading;

namespace Algorithomus.Windows
{
    public partial class MainWindow : Window
    {
        private const string DefaultServerUrl = "https://algorithomus.com.br/";
        private const string LocalHostName = "appassets.algorithomus.local";
        private const string StorageMessagePrefix = "algorithomus:storage:";
        private const string ExitMessage = "algorithomus:exit";

        private static readonly IntPtr HwndTopmost = new IntPtr(-1);
        private const uint MonitorDefaultToNearest = 2;
        private const uint SwpShowWindow = 0x0040;
        private const uint SwpFrameChanged = 0x0020;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        private readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        });
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);
        private readonly DispatcherTimer _networkTimer = new DispatcherTimer();
        private readonly DispatcherTimer _storageSaveTimer = new DispatcherTimer();
        private readonly HashSet<string> _storageOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly JavaScriptSerializer _jsonSerializer = new JavaScriptSerializer
        {
            MaxJsonLength = 32 * 1024 * 1024,
            RecursionLimit = 100
        };

        private string _configurationDirectory;
        private string _serverUrlFile;
        private string _localRoot;
        private string _storageFile;
        private string _storageScriptTemplate;
        private string _pendingStorageJson;
        private Uri _serverUri;
        private bool _webViewReady;
        private bool _isLocalMode = true;
        private bool _isClosing;
        private bool _closeRequested;
        private bool _allowFinalClose;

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

            _storageSaveTimer.Interval = TimeSpan.FromMilliseconds(400);
            _storageSaveTimer.Tick += (sender, args) =>
            {
                _storageSaveTimer.Stop();
                PersistPendingStorage();
            };

            NetworkChange.NetworkAvailabilityChanged += NetworkAvailabilityChanged;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                ApplyFullscreenBounds();

                _configurationDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Algorithomus");
                Directory.CreateDirectory(_configurationDirectory);
                _serverUrlFile = Path.Combine(_configurationDirectory, "server-url.txt");
                _serverUri = ReadConfiguredServerUri();

                string localDataDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Algorithomus");
                Directory.CreateDirectory(localDataDirectory);
                _storageFile = Path.Combine(localDataDirectory, "local-storage.json");

                _localRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "www");
                if (!File.Exists(Path.Combine(_localRoot, "index.html")))
                {
                    throw new FileNotFoundException(
                        "A cópia offline do Algorithomus não foi encontrada. Reinstale o aplicativo.",
                        Path.Combine(_localRoot, "index.html"));
                }

                string userDataFolder = Path.Combine(localDataDirectory, "WebView2");
                Directory.CreateDirectory(userDataFolder);

                CoreWebView2Environment environment =
                    await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await Browser.EnsureCoreWebView2Async(environment);

                CoreWebView2 core = Browser.CoreWebView2;
                core.Settings.IsScriptEnabled = true;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;

                core.SetVirtualHostNameToFolderMapping(
                    LocalHostName,
                    _localRoot,
                    CoreWebView2HostResourceAccessKind.Allow);

                string assetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
                string layoutScript = File.ReadAllText(Path.Combine(assetDirectory, "windows-layout.js"));
                string desktopScript = File.ReadAllText(Path.Combine(assetDirectory, "windows-desktop.js"));
                string gamepadScript = File.ReadAllText(Path.Combine(assetDirectory, "windows-gamepad.js"));
                _storageScriptTemplate = File.ReadAllText(Path.Combine(assetDirectory, "windows-storage.js"));

                await core.AddScriptToExecuteOnDocumentCreatedAsync(layoutScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(desktopScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(gamepadScript);

                // Register storage restoration before the first page is loaded.
                await RegisterStorageBridgeForOriginAsync(new Uri(LocalIndexUrl));
                await RegisterStorageBridgeForOriginAsync(_serverUri);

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
                LoadingText.Text = "Não foi possível iniciar o aplicativo.";
                MessageBox.Show(
                    "O Algorithomus não conseguiu preparar o jogo para Windows.\n\n" +
                    ex.Message,
                    "Algorithomus — erro de inicialização",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Close();
            }
        }

        private void ApplyFullscreenBounds()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero) return;

                IntPtr monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
                if (monitor == IntPtr.Zero) return;

                MonitorInfo info = new MonitorInfo();
                info.Size = Marshal.SizeOf(typeof(MonitorInfo));
                if (!GetMonitorInfo(monitor, ref info)) return;

                int width = info.Monitor.Right - info.Monitor.Left;
                int height = info.Monitor.Bottom - info.Monitor.Top;
                if (width <= 0 || height <= 0) return;

                Topmost = true;
                SetWindowPos(
                    handle,
                    HwndTopmost,
                    info.Monitor.Left,
                    info.Monitor.Top,
                    width,
                    height,
                    SwpFrameChanged | SwpShowWindow);
            }
            catch
            {
                // Keep the borderless app usable if Windows refuses a monitor-bound update.
            }
        }

        private void Window_Activated(object sender, EventArgs e)
        {
            ApplyFullscreenBounds();
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            // Let the user switch to other Windows apps. Fullscreen is restored on activation.
            Topmost = false;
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

        private async Task RegisterStorageBridgeForOriginAsync(Uri target)
        {
            if (target == null || Browser.CoreWebView2 == null || String.IsNullOrEmpty(_storageScriptTemplate))
                return;

            string origin = target.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            if (_storageOrigins.Contains(origin)) return;

            string snapshot = ReadStorageSnapshotJson();
            string script = _storageScriptTemplate
                .Replace("__ALG_ORIGIN_LITERAL__", JavaScriptString(origin))
                .Replace("__ALG_STORAGE_LITERAL__", snapshot);

            await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(script);
            _storageOrigins.Add(origin);
        }

        private string ReadStorageSnapshotJson()
        {
            if (!File.Exists(_storageFile)) return "{}";

            try
            {
                string raw = File.ReadAllText(_storageFile, Encoding.UTF8);
                Dictionary<string, string> values =
                    _jsonSerializer.Deserialize<Dictionary<string, string>>(raw);
                return _jsonSerializer.Serialize(values ?? new Dictionary<string, string>());
            }
            catch
            {
                // Preserve a damaged file for recovery instead of silently overwriting it.
                try
                {
                    string backup = _storageFile + ".corrupted-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Move(_storageFile, backup);
                }
                catch { }
                return "{}";
            }
        }

        private static string JavaScriptString(string value)
        {
            return "\"" + (value ?? String.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\u2028", "\\u2028")
                .Replace("\u2029", "\\u2029") + "\"";
        }

        private void Core_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string message;
            try
            {
                message = e.TryGetWebMessageAsString();
            }
            catch
            {
                return;
            }

            if (String.Equals(message, ExitMessage, StringComparison.Ordinal))
            {
                Close();
                return;
            }

            if (String.IsNullOrEmpty(message) ||
                !message.StartsWith(StorageMessagePrefix, StringComparison.Ordinal))
                return;

            Uri source;
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out source)) return;
            string sourceOrigin = source.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            if (!_storageOrigins.Contains(sourceOrigin)) return;

            string payload = message.Substring(StorageMessagePrefix.Length);
            if (payload.Length > 24 * 1024 * 1024) return;

            try
            {
                Dictionary<string, string> values =
                    _jsonSerializer.Deserialize<Dictionary<string, string>>(payload);
                if (values == null) return;

                _pendingStorageJson = _jsonSerializer.Serialize(values);
                _storageSaveTimer.Stop();
                _storageSaveTimer.Start();
            }
            catch
            {
                // Ignore malformed storage messages; keep the last valid local save.
            }
        }

        private void PersistPendingStorage()
        {
            if (String.IsNullOrEmpty(_pendingStorageJson) || String.IsNullOrEmpty(_storageFile))
                return;

            string json = _pendingStorageJson;
            _pendingStorageJson = null;

            try
            {
                string directory = Path.GetDirectoryName(_storageFile);
                Directory.CreateDirectory(directory);
                string temporary = _storageFile + ".tmp";
                File.WriteAllText(temporary, json, new UTF8Encoding(false));

                if (File.Exists(_storageFile))
                {
                    try
                    {
                        File.Replace(temporary, _storageFile, null);
                    }
                    catch
                    {
                        File.Delete(_storageFile);
                        File.Move(temporary, _storageFile);
                    }
                }
                else
                {
                    File.Move(temporary, _storageFile);
                }
            }
            catch
            {
                try
                {
                    string temporary = _storageFile + ".tmp";
                    if (File.Exists(temporary)) File.Delete(temporary);
                }
                catch { }
            }
        }

        private async Task FlushBrowserStorageAsync()
        {
            if (!_webViewReady || Browser.CoreWebView2 == null) return;

            try
            {
                await Browser.CoreWebView2.ExecuteScriptAsync(
                    "if (window.__algorithomusPersistNow) window.__algorithomusPersistNow();");
                await Task.Delay(250);
            }
            catch { }

            _storageSaveTimer.Stop();
            PersistPendingStorage();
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
            if (!_webViewReady || _isClosing) return;

            await _refreshLock.WaitAsync();
            try
            {
                bool serverAvailable = await IsServerReachableAsync();
                if (_isClosing || !_webViewReady) return;

                if (serverAvailable)
                {
                    await RegisterStorageBridgeForOriginAsync(_serverUri);
                    if (forceNavigation || _isLocalMode)
                    {
                        if (!_isLocalMode) await FlushBrowserStorageAsync();
                        _isLocalMode = false;
                        LoadingText.Text = "Conectando ao servidor Algorithomus...";
                        LoadingOverlay.Visibility = Visibility.Visible;
                        Browser.CoreWebView2.Navigate(_serverUri.AbsoluteUri);
                    }
                }
                else
                {
                    await RegisterStorageBridgeForOriginAsync(new Uri(LocalIndexUrl));
                    if (forceNavigation || !_isLocalMode)
                    {
                        if (!_isLocalMode) await FlushBrowserStorageAsync();
                        _isLocalMode = true;
                        LoadingText.Text = "Abrindo a versão local incluída no aplicativo...";
                        LoadingOverlay.Visibility = Visibility.Visible;
                        Browser.CoreWebView2.Navigate(LocalIndexUrl);
                    }
                }
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private void Core_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (_isClosing) return;

            if (e.IsSuccess)
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            if (!_isLocalMode)
            {
                _isLocalMode = true;
                LoadingText.Text = "Servidor indisponível — abrindo a versão local...";
                LoadingOverlay.Visibility = Visibility.Visible;
                Browser.CoreWebView2.Navigate(LocalIndexUrl);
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
            if (String.IsNullOrWhiteSpace(e.Uri)) return;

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
                    MessageBox.Show(
                        "Não foi possível abrir o link externo.\n\n" + ex.Message,
                        "Algorithomus",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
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
            if (_isClosing) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_webViewReady || _isClosing) return;
                try
                {
                    if (_isLocalMode)
                        Browser.CoreWebView2.Navigate(LocalIndexUrl);
                    else
                        Browser.CoreWebView2.Navigate(_serverUri.AbsoluteUri);
                }
                catch
                {
                    _isLocalMode = true;
                    Browser.CoreWebView2.Navigate(LocalIndexUrl);
                }
            }));
        }

        private void NetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            if (_isClosing) return;

            Dispatcher.BeginInvoke(new Action(async () =>
            {
                await RefreshConnectionAsync(false);
            }));
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ConfigureServerFromKeyboard()
        {
            try
            {
                if (!File.Exists(_serverUrlFile))
                    File.WriteAllText(_serverUrlFile, DefaultServerUrl + Environment.NewLine);

                Topmost = false;
                Process.Start(new ProcessStartInfo("notepad.exe", "\"" + _serverUrlFile + "\"")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Não foi possível abrir a configuração do servidor.\n\n" + ex.Message,
                    "Algorithomus",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool altF4 = (e.Key == Key.System && e.SystemKey == Key.F4 &&
                          (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) ||
                         (e.Key == Key.F4 && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt);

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
                    await RegisterStorageBridgeForOriginAsync(_serverUri);
                    await RefreshConnectionAsync(true);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        ex.Message,
                        "Algorithomus",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                return;
            }

            if (e.Key == Key.S &&
                (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) ==
                (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                ConfigureServerFromKeyboard();
            }
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_allowFinalClose)
            {
                _isClosing = true;
                _networkTimer.Stop();
                _storageSaveTimer.Stop();
                NetworkChange.NetworkAvailabilityChanged -= NetworkAvailabilityChanged;
                _httpClient.Dispose();
                return;
            }

            e.Cancel = true;
            if (_closeRequested) return;
            _closeRequested = true;
            _isClosing = true;
            _networkTimer.Stop();

            await FlushBrowserStorageAsync();
            await Task.Delay(200);
            _storageSaveTimer.Stop();
            PersistPendingStorage();

            _allowFinalClose = true;
            Close();
        }
    }
}