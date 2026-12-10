using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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
        private string _warningAcknowledgementScriptId;
        private HwndSource _windowSource;
        private string _activeOrigin;
        private Uri _serverUri;
        private bool _webViewReady;
        private bool _isLocalMode = true;
        private volatile bool _networkReconnectPending;
        private bool _originalWarningAcknowledged;
        private bool _isNavigatingToServer;
        private bool _isClosing;
        private DateTime _lastManualRefreshUtc = DateTime.MinValue;
        private bool? _lastServerAvailable;
        private bool _allowClose;
        private bool _closeInProgress;
        private bool _isFullscreen = true;
        private bool _changingDisplayMode;
        private Rect _lastWindowedBounds = Rect.Empty;
        private DateTime _lastDisplayModeToggleUtc = DateTime.MinValue;
        private string LocalIndexUrl
        {
            get { return "https://" + LocalHostName + "/index.html"; }
        }

        public MainWindow()
        {
            InitializeComponent();

            // Keep WebView2 visible while its first document loads. Configure the
            // dark surface before CoreWebView2 initialization to avoid white flashes
            // without making the user wait for NavigationCompleted.
            Browser.DefaultBackgroundColor = System.Drawing.Color.FromArgb(5, 7, 12);

            _httpClient.Timeout = TimeSpan.FromSeconds(4);
            _networkTimer.Interval = TimeSpan.FromSeconds(5);
            _networkTimer.Tick += async (sender, args) => await RefreshConnectionAsync(false);
            NetworkChange.NetworkAvailabilityChanged += NetworkAvailabilityChanged;
            NetworkChange.NetworkAddressChanged += NetworkAddressChanged;
            try { SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged; }
            catch { }
        }

        private void ApplyFullscreenBounds()
        {
            // The app covers the taskbar, but never hides or disables Windows Shell.
            // This lets the Windows key open Start normally over the game.
            _isFullscreen = true;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;
            ShowInTaskbar = false;
            Topmost = true;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            UpdateDisplayModeUi();
        }

        private Rect GetDefaultWindowedBounds()
        {
            Rect workArea = SystemParameters.WorkArea;
            if (workArea.IsEmpty || workArea.Width < 100 || workArea.Height < 100)
                workArea = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

            double width = Math.Min(workArea.Width, Math.Max(640, Math.Min(1280, workArea.Width * 0.88)));
            double height = Math.Min(workArea.Height, Math.Max(480, Math.Min(860, workArea.Height * 0.86)));
            return new Rect(
                workArea.Left + (workArea.Width - width) / 2,
                workArea.Top + (workArea.Height - height) / 2,
                width,
                height);
        }

        private Rect ClampWindowedBounds(Rect bounds)
        {
            Rect workArea = SystemParameters.WorkArea;
            if (workArea.IsEmpty || workArea.Width < 100 || workArea.Height < 100)
                workArea = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

            double width = Math.Min(workArea.Width, Math.Max(Math.Min(640, workArea.Width), bounds.Width));
            double height = Math.Min(workArea.Height, Math.Max(Math.Min(480, workArea.Height), bounds.Height));
            double left = Math.Max(workArea.Left, Math.Min(bounds.Left, workArea.Right - width));
            double top = Math.Max(workArea.Top, Math.Min(bounds.Top, workArea.Bottom - height));
            return new Rect(left, top, width, height);
        }

        private void RememberWindowedBounds()
        {
            if (_isFullscreen || _changingDisplayMode || WindowState != WindowState.Normal ||
                ActualWidth < 200 || ActualHeight < 160 ||
                Double.IsNaN(Left) || Double.IsNaN(Top))
                return;

            _lastWindowedBounds = ClampWindowedBounds(new Rect(Left, Top, ActualWidth, ActualHeight));
        }

        private void UpdateDisplayModeUi()
        {
            if (ExitButton != null)
                ExitButton.Visibility = _isFullscreen ? Visibility.Visible : Visibility.Collapsed;

            if (DisplayModeButton != null)
            {
                DisplayModeButton.Content = "Exibição ▾";
                DisplayModeButton.ToolTip = _isFullscreen
                    ? "Abrir em janela — F11"
                    : "Voltar para tela cheia — F11";
            }
        }

        private void NotifyGameViewportChanged()
        {
            if (Browser != null)
                Browser.InvalidateVisual();

            if (_webViewReady && Browser != null && Browser.CoreWebView2 != null)
            {
                try
                {
                    _ = Browser.ExecuteScriptAsync(
                        "try { window.dispatchEvent(new Event('resize')); if (window.visualViewport) window.visualViewport.dispatchEvent(new Event('resize')); } catch (e) {}");
                }
                catch { }
            }
        }

        private void EnterWindowedMode()
        {
            if (_isClosing || !_isFullscreen)
                return;

            _changingDisplayMode = true;
            try
            {
                _isFullscreen = false;
                Topmost = false;
                ShowInTaskbar = true;
                WindowStyle = WindowStyle.SingleBorderWindow;
                ResizeMode = ResizeMode.CanResize;
                WindowState = WindowState.Normal;

                Rect bounds = _lastWindowedBounds.IsEmpty
                    ? GetDefaultWindowedBounds()
                    : ClampWindowedBounds(_lastWindowedBounds);

                Left = bounds.Left;
                Top = bounds.Top;
                Width = bounds.Width;
                Height = bounds.Height;
                _lastWindowedBounds = bounds;
                UpdateDisplayModeUi();
            }
            finally
            {
                _changingDisplayMode = false;
            }

            NotifyGameViewportChanged();
            Browser.Focus();
        }

        private void EnterFullscreenMode()
        {
            if (_isClosing || _isFullscreen)
                return;

            RememberWindowedBounds();
            _changingDisplayMode = true;
            try
            {
                ApplyFullscreenBounds();
            }
            finally
            {
                _changingDisplayMode = false;
            }

            NotifyGameViewportChanged();
            Browser.Focus();
        }

        private void ToggleWindowMode()
        {
            DateTime now = DateTime.UtcNow;
            if (now - _lastDisplayModeToggleUtc < TimeSpan.FromMilliseconds(500))
                return;

            _lastDisplayModeToggleUtc = now;
            if (_isFullscreen)
                EnterWindowedMode();
            else
                EnterFullscreenMode();
        }

        private void DisplayModeButton_Click(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = DisplayModeButton.ContextMenu;
            if (menu == null)
                return;

            menu.PlacementTarget = DisplayModeButton;
            menu.IsOpen = true;
        }

        private void WindowedMode_Click(object sender, RoutedEventArgs e)
        {
            EnterWindowedMode();
        }

        private void FullscreenMode_Click(object sender, RoutedEventArgs e)
        {
            EnterFullscreenMode();
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RememberWindowedBounds();
        }

        private void Window_LocationChanged(object sender, EventArgs e)
        {
            RememberWindowedBounds();
        }

        private void ClampCurrentWindowToWorkArea()
        {
            if (_isFullscreen || WindowState != WindowState.Normal)
                return;

            Rect bounds = ClampWindowedBounds(new Rect(Left, Top, ActualWidth, ActualHeight));
            _changingDisplayMode = true;
            try
            {
                Left = bounds.Left;
                Top = bounds.Top;
                Width = bounds.Width;
                Height = bounds.Height;
                _lastWindowedBounds = bounds;
            }
            finally
            {
                _changingDisplayMode = false;
            }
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

                // Use the WebView2 virtual-host mapping directly, just like the
                // original Windows builds and Android's WebViewAssetLoader. Do not
                // intercept app iframe URLs or folder-style app routes here.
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
                // Open the game's original packaged page immediately. Its own warning dialog
                // is the first screen; no second native dialog or network wait is inserted.
                await NavigateToLocalCopyAsync();
                _networkTimer.Start();
                // Check connectivity after the local page is already on screen.
                // This records an outage without interrupting the original warning.
                _ = RefreshConnectionAsync(false);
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

        private void Browser_PreviewTouchDown(object sender, TouchEventArgs e)
        {
            Browser.Focus();
        }

        private void Browser_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            Browser.Focus();
        }

        private void SystemEvents_DisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_isClosing || Dispatcher.HasShutdownStarted)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing)
                    return;
                if (_isFullscreen)
                {
                    ApplyFullscreenBounds();
                    if (!IsActive)
                        Topmost = false;
                }
                else
                {
                    ClampCurrentWindowToWorkArea();
                }
                NotifyGameViewportChanged();
            }));
        }

        private void DispatchVolumeCommand(string direction)
        {
            if (!_webViewReady || Browser == null || Browser.CoreWebView2 == null)
                return;
            try
            {
                string safeDirection = direction == "up" ? "up" : "down";
                _ = Browser.ExecuteScriptAsync(
                    "try { if (window.__algorithomusHandleVolumeKey) window.__algorithomusHandleVolumeKey('" +
                    safeDirection + "'); } catch (e) {}");
            }
            catch { }
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            _windowSource = PresentationSource.FromVisual(this) as HwndSource;
            if (_windowSource != null)
                _windowSource.AddHook(Window_WndProc);
        }

        private IntPtr Window_WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WmAppCommand = 0x0319;
            const int WmKeyDown = 0x0100;
            const int VkVolumeDown = 0xAE;
            const int VkVolumeUp = 0xAF;

            if (message == WmAppCommand)
            {
                int command = (int)((lParam.ToInt64() >> 16) & 0x0FFF);
                if (command == 10) // APPCOMMAND_VOLUME_UP
                {
                    handled = true;
                    Dispatcher.BeginInvoke(new Action(() => DispatchVolumeCommand("up")));
                }
                else if (command == 9) // APPCOMMAND_VOLUME_DOWN
                {
                    handled = true;
                    Dispatcher.BeginInvoke(new Action(() => DispatchVolumeCommand("down")));
                }
            }
            else if (message == WmKeyDown)
            {
                int virtualKey = wParam.ToInt32();
                if (virtualKey == VkVolumeUp || virtualKey == VkVolumeDown)
                {
                    handled = true;
                    string direction = virtualKey == VkVolumeUp ? "up" : "down";
                    Dispatcher.BeginInvoke(new Action(() => DispatchVolumeCommand(direction)));
                }
            }

            return IntPtr.Zero;
        }

        private void Browser_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.VolumeUp || e.Key == Key.VolumeDown)
            {
                e.Handled = true;
                DispatchVolumeCommand(e.Key == Key.VolumeUp ? "up" : "down");
            }
        }

        private void Window_Activated(object sender, EventArgs e)
        {
            // Restore borderless fullscreen only when fullscreen mode is selected.
            // In windowed mode, activation must not steal the native title bar.
            if (!_isClosing && _isFullscreen)
                ApplyFullscreenBounds();
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (_isClosing)
                return;

            // Let the Windows shell draw Start, the taskbar, pinned apps and
            // other system surfaces above the game while the app is inactive.
            // Window_Activated restores fullscreen/topmost when the user returns.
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

        private static string NormalizeServerHost(string host)
        {
            if (String.IsNullOrWhiteSpace(host))
                return String.Empty;
            return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? host.Substring(4)
                : host;
        }

        private async Task<bool> IsServerReachableAsync()
        {
            try
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, _serverUri))
                {
                    request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue
                    {
                        NoCache = true,
                        NoStore = true
                    };
                    request.Headers.Pragma.ParseAdd("no-cache");
                    using (HttpResponseMessage response = await _httpClient.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead))
                    {
                        Uri finalUri = response.RequestMessage != null
                            ? response.RequestMessage.RequestUri
                            : _serverUri;
                        if (finalUri == null ||
                            !String.Equals(
                                NormalizeServerHost(finalUri.Host),
                                NormalizeServerHost(_serverUri.Host),
                                StringComparison.OrdinalIgnoreCase))
                            return false;

                        // 4xx still proves that the configured server responded.
                        // A redirect to a captive portal or another unrelated host
                        // must not be mistaken for internet access to Algorithomus.
                        return (int)response.StatusCode < 500;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        private void UpdateConnectionStatus(bool serverAvailable)
        {
            string mode = _isLocalMode ? "offline-local" : "online-server";
            if (serverAvailable)
            {
                StatusText.Text = _isLocalMode
                    ? "Internet disponível — cópia local ativa"
                    : "Internet conectada — servidor online";
            }
            else
            {
                StatusText.Text = _isLocalMode
                    ? "Sem internet — jogo funcionando offline"
                    : "Sem internet — mudando para modo offline";
            }

            // Expose the real host connectivity to the current web document as
            // a stable state plus an event. The simulated phone's own Wi-Fi state
            // remains separate from the PC's internet connection.
            try
            {
                if (!_webViewReady || Browser == null || Browser.CoreWebView2 == null)
                    return;

                Dictionary<string, object> state = new Dictionary<string, object>
                {
                    { "serverAvailable", serverAvailable },
                    { "localMode", _isLocalMode },
                    { "mode", mode },
                    { "checkedUtc", DateTime.UtcNow.ToString("o") }
                };
                string json = _json.Serialize(state);
                string script =
                    "(function(state){" +
                    "window.__algorithomusHostConnectivity=state;" +
                    "try{window.dispatchEvent(new CustomEvent('algorithomus:host-connectivity-change',{detail:state}));}catch(e){}" +
                    "})(" + json + ");";
                _ = Browser.ExecuteScriptAsync(script);
            }
            catch { }
        }

        private async Task RefreshConnectionAsync(bool userInitiated, bool serverAddressChanged = false)
        {
            if (!_webViewReady || _isClosing)
                return;

            // A manual F5 must never be silently discarded because the periodic
            // five-second probe happens to be running at the same time.
            await _refreshLock.WaitAsync();

            try
            {
                bool serverAvailable = await IsServerReachableAsync();
                if (_isClosing || !_webViewReady)
                    return;

                _lastServerAvailable = serverAvailable;
                UpdateConnectionStatus(serverAvailable);

                if (serverAvailable)
                {
                    // F5 is a connectivity check, not a forced switch to the
                    // remote copy. Keep the current local session running when
                    // the server was already reachable and no outage occurred.

                    // Do not replace the first local page while the original warning
                    // is still awaiting the user's confirmation. After an actual
                    // outage, reconnect automatically once that warning was dismissed.
                    bool reconnectAfterOutage =
                        _networkReconnectPending &&
                        _originalWarningAcknowledged &&
                        _isLocalMode &&
                        !_isNavigatingToServer;

                    bool shouldConnectToServer =
                        _isLocalMode &&
                        _originalWarningAcknowledged &&
                        (reconnectAfterOutage || serverAddressChanged);
                    bool shouldApplyChangedServer =
                        !_isLocalMode && serverAddressChanged;

                    if (shouldConnectToServer || shouldApplyChangedServer)
                    {
                        _isNavigatingToServer = true;
                        _isLocalMode = false;
                        LoadingText.Text = "Conectando ao servidor Algorithomus...";
                        StatusText.Text = "Internet voltou — conectando ao servidor...";
                        LoadingOverlay.Visibility = Visibility.Visible;
                        try
                        {
                            await NavigateWithStorageAsync(_serverUri.AbsoluteUri);
                        }
                        catch
                        {
                            _isNavigatingToServer = false;
                            _networkReconnectPending = true;
                            await NavigateToLocalCopyAsync();
                        }
                    }
                }
                else
                {
                    _networkReconnectPending = true;
                    _isNavigatingToServer = false;
                    UpdateConnectionStatus(false);
                    if (!_isLocalMode)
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
            _isNavigatingToServer = false;
            LoadingText.Text = "Abrindo a versão local incluída no instalador...";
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

            // Flush the current page before reading the shared snapshot. This keeps
            // the warning acknowledgement and the latest browser state when changing
            // between the local package and the online server.
            if (!String.IsNullOrEmpty(_activeOrigin))
            {
                try
                {
                    await Browser.ExecuteScriptAsync(
                        "try { if (window.__algorithomusPersistNow) window.__algorithomusPersistNow(true); } catch (e) {}");
                    await Task.Delay(120);
                }
                catch { }
            }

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

            if (!String.IsNullOrEmpty(_warningAcknowledgementScriptId))
            {
                try { core.RemoveScriptToExecuteOnDocumentCreated(_warningAcknowledgementScriptId); }
                catch { }
                _warningAcknowledgementScriptId = null;
            }
            if (_originalWarningAcknowledged)
            {
                _warningAcknowledgementScriptId =
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(
                        "window.__algorithomusOriginalWarningAlreadyDismissed = true;");
            }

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

            if (message == "algorithomus:toggle-window-mode")
            {
                Dispatcher.BeginInvoke(new Action(ToggleWindowMode));
                return;
            }

            if (message == "algorithomus:configure-server")
            {
                Dispatcher.BeginInvoke(new Action(() => ConfigureServer_Click(this, new RoutedEventArgs())));
                return;
            }

            if (message == "algorithomus:original-warning-dismissed")
            {
                _originalWarningAcknowledged = true;
                if (_networkReconnectPending)
                    _ = RefreshConnectionAsync(false);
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

                if (!_isLocalMode)
                {
                    _networkReconnectPending = false;
                    _isNavigatingToServer = false;
                }

                LoadingOverlay.Visibility = Visibility.Collapsed;
                // Refresh the visible status after navigation so it describes the
                // final active source, not the source that was used before switching.
                if (_lastServerAvailable.HasValue)
                    UpdateConnectionStatus(_lastServerAvailable.Value);
                // The browser has been visible since launch; restore focus after navigation.
                Browser.Visibility = Visibility.Visible;
                Browser.Focus();
                return;
            }

            if (!_isLocalMode)
            {
                _networkReconnectPending = true;
                _isNavigatingToServer = false;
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

            // The network adapter can report a temporary availability change
            // even when the configured server is still reachable. Let the
            // actual HTTP probe set _networkReconnectPending to avoid a false
            // local-to-server navigation on the user's next F5.
            QueueNetworkRefresh();
        }

        private void NetworkAddressChanged(object sender, EventArgs e)
        {
            if (_isClosing)
                return;

            QueueNetworkRefresh();
        }

        private void QueueNetworkRefresh()
        {
            if (_isClosing || Dispatcher.HasShutdownStarted)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isClosing)
                    _ = RefreshConnectionAsync(false);
            }));
        }

        private async Task RefreshConnectionFromUserAsync()
        {
            Uri previousServerUri = _serverUri;
            Uri configuredServerUri = ReadConfiguredServerUri();
            bool serverAddressChanged = previousServerUri == null ||
                !String.Equals(
                    previousServerUri.AbsoluteUri,
                    configuredServerUri.AbsoluteUri,
                    StringComparison.OrdinalIgnoreCase);

            _serverUri = configuredServerUri;
            await RefreshConnectionAsync(true, serverAddressChanged);
        }

        private async void Reload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await RefreshConnectionFromUserAsync();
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

        private void QueueManualConnectionRefresh()
        {
            DateTime now = DateTime.UtcNow;
            if (now - _lastManualRefreshUtc < TimeSpan.FromMilliseconds(650))
                return;

            _lastManualRefreshUtc = now;
            if (_isClosing || !_webViewReady)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _ = RefreshConnectionFromKeyboardAsync();
            }));
        }

        private async Task RefreshConnectionFromKeyboardAsync()
        {
            try
            {
                await RefreshConnectionFromUserAsync();
            }
            catch (Exception ex)
            {
                StatusText.Text = "Não foi possível verificar a conexão";
                MessageBox.Show(ex.Message, "Algorithomus",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.VolumeUp || e.Key == Key.VolumeDown)
            {
                e.Handled = true;
                DispatchVolumeCommand(e.Key == Key.VolumeUp ? "up" : "down");
                return;
            }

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

            if (e.Key == Key.F11)
            {
                e.Handled = true;
                ToggleWindowMode();
                return;
            }

            if (e.Key == Key.F5)
            {
                e.Handled = true;
                QueueManualConnectionRefresh();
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
            NetworkChange.NetworkAddressChanged -= NetworkAddressChanged;
            try { SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged; }
            catch { }
            if (_windowSource != null)
            {
                try { _windowSource.RemoveHook(Window_WndProc); }
                catch { }
                _windowSource = null;
            }
            _httpClient.Dispose();
        }
    }
}