package br.com.algorithomus.android

import android.app.DownloadManager
import android.content.Context
import android.content.res.Configuration
import android.graphics.Color
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.Uri
import android.view.InputDevice
import android.view.KeyEvent
import android.view.MotionEvent
import android.net.http.SslError
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.view.View
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.webkit.CookieManager
import android.webkit.DownloadListener
import android.webkit.SslErrorHandler
import android.webkit.URLUtil
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.widget.Toast
import androidx.webkit.WebSettingsCompat
import androidx.webkit.WebViewAssetLoader
import androidx.webkit.WebViewFeature

class MainActivity : android.app.Activity() {
    companion object {
        private const val REMOTE_URL = "https://algorithomus.com.br/"
        private const val LOCAL_URL = "https://appassets.androidplatform.net/assets/www/index.html"
        private const val OFFLINE_URL = "https://appassets.androidplatform.net/assets/www/offline.html"
    }

    private lateinit var webView: WebView
    private lateinit var connectivityManager: ConnectivityManager
    private lateinit var assetLoader: WebViewAssetLoader
    private var localMode = false
    private var networkCallback: ConnectivityManager.NetworkCallback? = null
    private var localAssetRetryUsed = false
    private var localAssetRetryInProgress = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enterImmersiveMode()
        connectivityManager = getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
        assetLoader = WebViewAssetLoader.Builder()
            .addPathHandler("/assets/", WebViewAssetLoader.AssetsPathHandler(this))
            .build()

        val root = FrameLayout(this).apply {
            setBackgroundColor(Color.BLACK)
            fitsSystemWindows = false
        }
        webView = WebView(this).apply {
            setBackgroundColor(Color.BLACK)
            isVerticalScrollBarEnabled = BuildConfig.GOOGLEBOOK_EDITION
            isHorizontalScrollBarEnabled = false
            overScrollMode = View.OVER_SCROLL_NEVER
            setLayerType(View.LAYER_TYPE_HARDWARE, null)
            isFocusable = true
            isFocusableInTouchMode = true
            fitsSystemWindows = false
        }
        root.addView(webView, FrameLayout.LayoutParams(-1, -1))
        setContentView(root)
        webView.requestFocus()

        configureWebView()
        registerConnectivityCallback()
        if (savedInstanceState != null && webView.restoreState(savedInstanceState) != null) {
            localMode = webView.url?.startsWith("https://appassets.androidplatform.net/") == true
        } else if (hasValidatedInternet()) loadRemote() else loadLocal()
    }

    private fun configureWebView() {
        val settings = webView.settings
        settings.javaScriptEnabled = true
        settings.domStorageEnabled = true
        settings.databaseEnabled = true
        settings.loadsImagesAutomatically = true
        settings.mediaPlaybackRequiresUserGesture = false
        settings.useWideViewPort = true
        settings.loadWithOverviewMode = false
        settings.setSupportZoom(false)
        settings.builtInZoomControls = false
        settings.displayZoomControls = false
        settings.javaScriptCanOpenWindowsAutomatically = true
        settings.setSupportMultipleWindows(false)
        settings.cacheMode = WebSettings.LOAD_DEFAULT
        settings.mixedContentMode = WebSettings.MIXED_CONTENT_NEVER_ALLOW
        settings.allowFileAccess = false
        settings.allowContentAccess = true
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) settings.safeBrowsingEnabled = true
        settings.userAgentString = settings.userAgentString +
            if (BuildConfig.GOOGLEBOOK_EDITION) " AlgorithomusGooglebook/1.0" else " AlgorithomusAndroid/1.0"

        if (WebViewFeature.isFeatureSupported(WebViewFeature.ALGORITHMIC_DARKENING)) {
            WebSettingsCompat.setAlgorithmicDarkeningAllowed(settings, false)
        }
        CookieManager.getInstance().setAcceptCookie(true)
        CookieManager.getInstance().setAcceptThirdPartyCookies(webView, true)

        webView.webViewClient = object : WebViewClient() {
            override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? =
                assetLoader.shouldInterceptRequest(request.url)

            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean = false

            override fun onPageFinished(view: WebView, url: String) {
                super.onPageFinished(view, url)
                if (localAssetRetryInProgress && url.startsWith(LOCAL_URL)) {
                    view.settings.cacheMode = WebSettings.LOAD_DEFAULT
                    localAssetRetryInProgress = false
                }
                applyViewportFix()
                enterImmersiveMode()
            }

            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                super.onReceivedError(view, request, error)
                if (request.isForMainFrame && !localMode) loadLocal()
                else if (request.isForMainFrame) view.loadUrl(OFFLINE_URL)
                else if (localMode && isCriticalLocalAsset(request.url)) retryLocalPageAfterAssetFailure()
            }

            override fun onReceivedHttpError(view: WebView, request: WebResourceRequest, response: WebResourceResponse) {
                super.onReceivedHttpError(view, request, response)
                if (request.isForMainFrame && !localMode && response.statusCode >= 500) loadLocal()
                else if (!request.isForMainFrame && localMode && response.statusCode >= 400 &&
                    isCriticalLocalAsset(request.url)) retryLocalPageAfterAssetFailure()
            }

            override fun onReceivedSslError(view: WebView, handler: SslErrorHandler, error: SslError) {
                handler.cancel()
                if (!localMode) loadLocal()
            }
        }
        webView.webChromeClient = WebChromeClient()
        webView.setDownloadListener(DownloadListener { url, userAgent, disposition, mimeType, _ ->
            startDownload(url, userAgent, disposition, mimeType)
        })
        // Only the private capture build enables CDP for emulator screenshots.
        // Both production APK editions keep WebView debugging disabled.
        WebView.setWebContentsDebuggingEnabled(BuildConfig.SCREENSHOT_CAPTURE_MODE)
    }

    private fun applyViewportFix() {
        if (BuildConfig.GOOGLEBOOK_EDITION) {
            injectGooglebookDesktopSupport()
            return
        }

        val script = """
            (function() {
              var viewport = document.querySelector('meta[name="viewport"]');
              if (viewport && !/viewport-fit\\s*=\\s*cover/i.test(viewport.content)) viewport.content += ',viewport-fit=cover';
              document.documentElement.style.width = '100%';
              if (document.body) document.body.style.width = '100%';

              // Android WebView does not enlarge tiny touch targets as consistently
              // as a full mobile browser. The simulated hardware volume keys are
              // only 3 CSS px wide, so add a transparent hit area without changing
              // their visible shape or moving any part of the phone UI.
              var touchFixId = 'algorithomus-native-device-key-touch-fix';
              if (!document.getElementById(touchFixId)) {
                var touchFix = document.createElement('style');
                touchFix.id = touchFixId;
                touchFix.textContent = [
                  '.device__key { touch-action: manipulation !important; -webkit-tap-highlight-color: transparent !important; -webkit-user-select: none !important; user-select: none !important; pointer-events: auto !important; }',
                  '.device__key::before { content: ""; position: absolute; top: -5px; bottom: -5px; left: -20px; width: 42px; border-radius: 12px; background: transparent; pointer-events: auto; }',
                  '.device__key--power::before { left: auto; right: -20px; }'
                ].join(' ');
                (document.head || document.documentElement).appendChild(touchFix);
              }

              // Keep the virtual phone centered and correctly scaled in portrait mode.
              // The Android activity is locked to portrait, so no CSS rotation is applied.
              if (!window.__algorithomusPortraitLayoutInstalled) {
                window.__algorithomusPortraitLayoutInstalled = true;
                var layoutStyleId = 'algorithomus-native-portrait-device-layout';
                var oldLayoutStyle = document.getElementById(layoutStyleId);
                if (oldLayoutStyle) oldLayoutStyle.remove();
                var layoutStyle = document.createElement('style');
                layoutStyle.id = layoutStyleId;
                layoutStyle.textContent = [
                  'html,body { width:100% !important; height:100% !important; min-height:100% !important; overflow:hidden !important; }',
                  '.stage { position:fixed !important; inset:0 !important; width:100vw !important; height:100dvh !important; min-height:100dvh !important; margin:0 !important; padding:10px !important; display:flex !important; align-items:center !important; justify-content:center !important; overflow:hidden !important; box-sizing:border-box !important; }',
                  '.device { transform-origin:center center !important; rotate:0deg !important; flex:none !important; }'
                ].join(' ');
                (document.head || document.documentElement).appendChild(layoutStyle);

                var updateDeviceScale = function() {
                  var device = document.getElementById('device');
                  if (!device) return;
                  var naturalWidth = device.offsetWidth || 336;
                  var naturalHeight = device.offsetHeight || 656;
                  var viewport = window.visualViewport;
                  var availableWidth = Math.max(1, (viewport ? viewport.width : document.documentElement.clientWidth) - 20);
                  var availableHeight = Math.max(1, (viewport ? viewport.height : document.documentElement.clientHeight) - 20);
                  var scale = Math.min(1.12, availableWidth / naturalWidth, availableHeight / naturalHeight);
                  if (!Number.isFinite(scale) || scale <= 0) scale = 1;
                  document.documentElement.style.setProperty('--device-scale', String(scale));
                };
                var scheduleDeviceScale = function() { window.requestAnimationFrame(updateDeviceScale); };
                window.addEventListener('resize', scheduleDeviceScale, {passive:true});
                if (window.visualViewport) {
                  window.visualViewport.addEventListener('resize', scheduleDeviceScale, {passive:true});
                }
                if (window.ResizeObserver) {
                  new ResizeObserver(scheduleDeviceScale).observe(document.documentElement);
                }
                scheduleDeviceScale();
              }
            })();
        """.trimIndent()

        webView.evaluateJavascript(script, null)
    }

    private fun injectGooglebookDesktopSupport() {
        // These scripts are based on the proven Windows desktop input and layout
        // behavior, but contain no Windows host messaging or WPF-specific actions.
        val scripts = arrayOf("googlebook-desktop.js", "googlebook-gamepad.js")
        scripts.forEach { scriptName ->
            try {
                val source = assets.open(scriptName).bufferedReader().use { it.readText() }
                webView.evaluateJavascript(source, null)
            } catch (_: Exception) {
                // Keep touch and native WebView input available if an optional
                // desktop helper is unavailable on a particular WebView build.
            }
        }
    }

    /**
     * Esta compilação Android é exclusiva para tela sensível ao toque.
     * Teclados físicos, controles, mouses, trackballs e canetas são ignorados.
     * O teclado virtual do Android continua funcionando pelo fluxo normal de IME
     * do WebView para permitir a digitação em campos de texto.
     */
    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        // Googlebook is a desktop Android environment: let the WebView receive
        // physical keyboards and controllers. The standard phone APK stays touch-only.
        if (BuildConfig.GOOGLEBOOK_EDITION) return super.dispatchKeyEvent(event)

        val device = event.device
        val isGameController = event.isFromSource(InputDevice.SOURCE_GAMEPAD) ||
            event.isFromSource(InputDevice.SOURCE_DPAD) ||
            KeyEvent.isGamepadButton(event.keyCode)
        val isPhysicalKeyboard = device != null &&
            !device.isVirtual &&
            device.keyboardType != InputDevice.KEYBOARD_TYPE_NONE

        if (isGameController || isPhysicalKeyboard) return true
        return super.dispatchKeyEvent(event)
    }

    override fun dispatchTouchEvent(event: MotionEvent): Boolean {
        if (BuildConfig.GOOGLEBOOK_EDITION) return super.dispatchTouchEvent(event)

        val isExternalPointer = event.isFromSource(InputDevice.SOURCE_MOUSE) ||
            event.isFromSource(InputDevice.SOURCE_STYLUS)
        if (isExternalPointer) return true
        return super.dispatchTouchEvent(event)
    }

    override fun dispatchGenericMotionEvent(event: MotionEvent): Boolean {
        if (BuildConfig.GOOGLEBOOK_EDITION) return super.dispatchGenericMotionEvent(event)

        val isExternalInput = event.isFromSource(InputDevice.SOURCE_MOUSE) ||
            event.isFromSource(InputDevice.SOURCE_TRACKBALL) ||
            event.isFromSource(InputDevice.SOURCE_JOYSTICK) ||
            event.isFromSource(InputDevice.SOURCE_STYLUS)
        if (isExternalInput) return true
        return super.dispatchGenericMotionEvent(event)
    }

    private fun isCriticalLocalAsset(uri: Uri): Boolean {
        if (uri.host != "appassets.androidplatform.net") return false
        val path = uri.path.orEmpty()
        return path.startsWith("/assets/www/css/") || path.startsWith("/assets/www/js/")
    }

    /**
     * A local page is self-contained. If a critical stylesheet or script fails
     * during an offline startup, retry the document once without using the
     * WebView cache. This prevents a partial first render from being left on
     * screen until the user manually relaunches the app.
     */
    private fun retryLocalPageAfterAssetFailure() {
        if (!localMode || localAssetRetryUsed || localAssetRetryInProgress || !::webView.isInitialized) return
        localAssetRetryUsed = true
        localAssetRetryInProgress = true
        webView.postDelayed({
            if (localMode && webView.url?.startsWith(LOCAL_URL) == true) {
                webView.settings.cacheMode = WebSettings.LOAD_NO_CACHE
                webView.reload()
            } else {
                localAssetRetryInProgress = false
            }
        }, 250)
    }

    private fun loadRemote() {
        if (!hasValidatedInternet()) {
            loadLocal()
            return
        }
        // Evita recarregar repetidamente a página quando o Android envia
        // mais de uma notificação para a mesma conexão recuperada.
        if (!localMode && webView.url?.startsWith(REMOTE_URL) == true) return
        localMode = false
        webView.loadUrl(REMOTE_URL)
    }

    private fun loadLocal() {
        if (localMode && webView.url?.startsWith("https://appassets.androidplatform.net/") == true) return
        localAssetRetryUsed = false
        localAssetRetryInProgress = false
        localMode = true
        webView.loadUrl(LOCAL_URL)
    }

    private fun hasValidatedInternet(): Boolean {
        val network = connectivityManager.activeNetwork ?: return false
        val caps = connectivityManager.getNetworkCapabilities(network) ?: return false
        return caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET) &&
            caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_VALIDATED)
    }

    private fun registerConnectivityCallback() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.N) return
        val callback = object : ConnectivityManager.NetworkCallback() {
            override fun onAvailable(network: Network) {
                runOnUiThread {
                    // Retorna automaticamente ao servidor assim que a rede
                    // padrão estiver validada novamente.
                    if (localMode && hasValidatedInternet()) loadRemote()
                }
            }

            // O Wi-Fi pode continuar conectado mesmo quando o Android perde
            // a validação de acesso à internet (ícone de exclamação).
            // A troca entre servidor e cópia offline é totalmente automática.
            override fun onCapabilitiesChanged(network: Network, capabilities: NetworkCapabilities) {
                runOnUiThread {
                    val internetValidated =
                        capabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET) &&
                        capabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_VALIDATED)

                    if (internetValidated) {
                        if (localMode && hasValidatedInternet()) loadRemote()
                    } else if (!localMode) {
                        loadLocal()
                    }
                }
            }

            override fun onLost(network: Network) {
                runOnUiThread {
                    if (!hasValidatedInternet() && !localMode) loadLocal()
                }
            }
        }
        networkCallback = callback
        try { connectivityManager.registerDefaultNetworkCallback(callback) } catch (_: Exception) { networkCallback = null }
    }

    private fun startDownload(url: String, userAgent: String, disposition: String, mimeType: String) {
        try {
            val filename = URLUtil.guessFileName(url, disposition, mimeType)
            val request = DownloadManager.Request(Uri.parse(url))
                .setTitle(filename)
                .setDescription("Baixando arquivo do Algorithomus")
                .setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED)
                .setAllowedOverMetered(true)
                .setAllowedOverRoaming(false)
                .setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, filename)
                .addRequestHeader("User-Agent", userAgent)
            CookieManager.getInstance().getCookie(url)?.let { request.addRequestHeader("Cookie", it) }
            (getSystemService(Context.DOWNLOAD_SERVICE) as DownloadManager).enqueue(request)
            Toast.makeText(this, "Download iniciado", Toast.LENGTH_SHORT).show()
        } catch (_: Exception) { Toast.makeText(this, "Não foi possível iniciar o download", Toast.LENGTH_LONG).show() }
    }

    private fun enterImmersiveMode() {
        // Both APK editions use the same immersive fullscreen presentation.
        // Googlebook keeps its desktop keyboard, pointer and resizable-activity
        // behavior; fullscreen only hides the Android system bars.
        window.decorView.systemUiVisibility = (
            View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or
            View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
            View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            val params = window.attributes
            params.layoutInDisplayCutoutMode = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R)
                WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
            else WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
            window.attributes = params
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            window.setDecorFitsSystemWindows(false)
            window.insetsController?.let {
                it.hide(WindowInsets.Type.statusBars() or WindowInsets.Type.navigationBars())
                it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            }
        }
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) {
            enterImmersiveMode()
            if (::webView.isInitialized && !webView.hasFocus()) webView.requestFocus()
        }
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        if (BuildConfig.GOOGLEBOOK_EDITION && ::webView.isInitialized) {
            webView.post {
                webView.requestLayout()
                applyViewportFix()
            }
        }
    }

    override fun onMultiWindowModeChanged(isInMultiWindowMode: Boolean) {
        super.onMultiWindowModeChanged(isInMultiWindowMode)
        if (BuildConfig.GOOGLEBOOK_EDITION && ::webView.isInitialized) {
            webView.post { applyViewportFix() }
        }
    }

    override fun onSaveInstanceState(outState: Bundle) { webView.saveState(outState); super.onSaveInstanceState(outState) }

    @Deprecated("Deprecated in Android, kept for WebView navigation compatibility")
    override fun onBackPressed() {
        if (::webView.isInitialized && webView.canGoBack()) webView.goBack() else super.onBackPressed()
    }

    override fun onDestroy() {
        networkCallback?.let { try { connectivityManager.unregisterNetworkCallback(it) } catch (_: Exception) {} }
        if (::webView.isInitialized) { webView.stopLoading(); webView.loadUrl("about:blank"); webView.removeAllViews(); webView.destroy() }
        super.onDestroy()
    }
}
