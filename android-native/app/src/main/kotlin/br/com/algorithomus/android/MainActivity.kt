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
import kotlin.math.abs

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
    private val activeJoystickKeys = mutableSetOf<String>()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enterImmersiveMode()
        connectivityManager = getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
        assetLoader = WebViewAssetLoader.Builder()
            .addPathHandler("/assets/", WebViewAssetLoader.AssetsPathHandler(this))
            .build()

        val root = FrameLayout(this).apply { setBackgroundColor(Color.BLACK); fitsSystemWindows = false }
        webView = WebView(this).apply {
            setBackgroundColor(Color.BLACK)
            isVerticalScrollBarEnabled = false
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
        settings.userAgentString = settings.userAgentString + " AlgorithomusAndroid/1.0"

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
                applyViewportFix()
                enterImmersiveMode()
            }

            override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                super.onReceivedError(view, request, error)
                if (request.isForMainFrame && !localMode) loadLocal()
                else if (request.isForMainFrame) view.loadUrl(OFFLINE_URL)
            }

            override fun onReceivedHttpError(view: WebView, request: WebResourceRequest, response: WebResourceResponse) {
                super.onReceivedHttpError(view, request, response)
                if (request.isForMainFrame && !localMode && response.statusCode >= 500) loadLocal()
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
        WebView.setWebContentsDebuggingEnabled(false)
    }

    private fun applyViewportFix() {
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

              // Keep the virtual phone fully visible in both orientations.
              // In landscape the phone itself turns sideways, using the wide
              // screen area instead of shrinking into a tiny portrait handset.
              if (!window.__algorithomusResponsiveLayoutInstalled) {
                window.__algorithomusResponsiveLayoutInstalled = true;
                var layoutStyleId = 'algorithomus-native-responsive-device-layout';
                if (!document.getElementById(layoutStyleId)) {
                  var layoutStyle = document.createElement('style');
                  layoutStyle.id = layoutStyleId;
                  layoutStyle.textContent = [
                    'html,body { width:100% !important; height:100% !important; min-height:100% !important; overflow:hidden !important; }',
                    '.stage { position:fixed !important; inset:0 !important; width:100vw !important; height:100dvh !important; min-height:100dvh !important; margin:0 !important; padding:10px !important; display:flex !important; align-items:center !important; justify-content:center !important; overflow:hidden !important; box-sizing:border-box !important; }',
                    '.device { transform-origin:center center !important; rotate:0deg !important; flex:none !important; }',
                    '@media (orientation:landscape) { .device { rotate:var(--device-landscape-rotation,-90deg) !important; } }',
                    '@media (orientation:portrait) { .device { rotate:0deg !important; } }'
                  ].join(' ');
                  (document.head || document.documentElement).appendChild(layoutStyle);
                }

                var updateDeviceScale = function() {
                  var device = document.getElementById('device');
                  if (!device) return;
                  var landscape = window.matchMedia && window.matchMedia('(orientation: landscape)').matches;
                  // screen.orientation.angle tells which way the handset was turned.
                  // Apply the inverse quarter-turn so the simulated phone remains upright
                  // in both landscape directions instead of appearing upside down.
                  var screenAngle = NaN;
                  try {
                    if (window.screen && window.screen.orientation) screenAngle = Number(window.screen.orientation.angle);
                    if (!Number.isFinite(screenAngle) && typeof window.orientation === 'number') screenAngle = Number(window.orientation);
                  } catch (_) {}
                  screenAngle = Number.isFinite(screenAngle) ? ((screenAngle % 360) + 360) % 360 : 90;
                  var landscapeRotation = screenAngle === 270 ? '90deg' : '-90deg';
                  document.documentElement.style.setProperty('--device-landscape-rotation', landscapeRotation);
                  var naturalWidth = device.offsetWidth || 336;
                  var naturalHeight = device.offsetHeight || 656;
                  var rotatedWidth = landscape ? naturalHeight : naturalWidth;
                  var rotatedHeight = landscape ? naturalWidth : naturalHeight;
                  var viewport = window.visualViewport;
                  var availableWidth = Math.max(1, (viewport ? viewport.width : document.documentElement.clientWidth) - 20);
                  var availableHeight = Math.max(1, (viewport ? viewport.height : document.documentElement.clientHeight) - 20);
                  var scale = Math.min(1.12, availableWidth / rotatedWidth, availableHeight / rotatedHeight);
                  if (!Number.isFinite(scale) || scale <= 0) scale = 1;
                  document.documentElement.style.setProperty('--device-scale', String(scale));
                };
                var scheduleDeviceScale = function() { window.requestAnimationFrame(updateDeviceScale); };
                window.addEventListener('resize', scheduleDeviceScale, {passive:true});
                window.addEventListener('orientationchange', scheduleDeviceScale, {passive:true});
                if (window.screen && window.screen.orientation && window.screen.orientation.addEventListener) {
                  window.screen.orientation.addEventListener('change', scheduleDeviceScale);
                }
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
        installKeyboardAndControllerSupport()
    }

    /**
     * Installs navigation support in the simulator UI and forwards standard
     * keyboard/gamepad commands only to the two built-in mini-games.
     * Mouse clicks and wheel events are left to WebView's native input handling.
     */
    private fun installKeyboardAndControllerSupport() {
        val script = """
            (function() {
              if (window.__algorithomusControlsInstalled) return;
              window.__algorithomusControlsInstalled = true;

              var gamePattern = /(snake|cobrinha|tetris|tetri|jogo\s+da\s+cobrinha|blocos)/i;
              var appRoot = function(doc) {
                try { return doc.querySelector('#appLayer') || doc.body; } catch (_) { return null; }
              };
              var visible = function(el) {
                if (!el || !el.getBoundingClientRect) return false;
                var r = el.getBoundingClientRect();
                if (r.width < 2 || r.height < 2) return false;
                var s = el.ownerDocument.defaultView.getComputedStyle(el);
                if (s.display === 'none' || s.visibility === 'hidden' || Number(s.opacity) === 0) return false;
                if (el.disabled || el.getAttribute('aria-hidden') === 'true') return false;
                if (s.pointerEvents === 'none' || el.closest('.device__key')) return false;
                if (el.closest && el.closest('[aria-hidden="true"]')) return false;
                return true;
              };
              var frameList = function() {
                var root = document.querySelector('#appLayer');
                if (!root) return [];
                return Array.from(root.querySelectorAll('iframe')).filter(visible);
              };
              var describeFrame = function(frame) {
                var parts = [frame.src || '', frame.title || '', frame.getAttribute('aria-label') || '', frame.id || '', frame.className || ''];
                try {
                  var d = frame.contentDocument;
                  if (d) parts.push(d.title || '', d.body ? d.body.innerText || d.body.textContent || '' : '');
                } catch (_) {}
                return parts.join(' ');
              };
              var activeAppFrame = function() {
                var frames = frameList();
                var active = document.activeElement;
                if (active && active.tagName === 'IFRAME' && frames.indexOf(active) >= 0) return active;
                var gameFrame = frames.find(function(frame) { return gamePattern.test(describeFrame(frame)); });
                return gameFrame || (frames.length === 1 ? frames[0] : null);
              };
              var contextText = function(sourceWin) {
                var parts = [];
                try {
                  var root = appRoot(document);
                  if (root) parts.push(root.innerText || root.textContent || '');
                } catch (_) {}
                try {
                  if (sourceWin && sourceWin !== window) {
                    parts.push(sourceWin.location.href || '', sourceWin.document.title || '');
                    if (sourceWin.document.body) parts.push(sourceWin.document.body.innerText || sourceWin.document.body.textContent || '');
                    var frame = sourceWin.frameElement;
                    if (frame) parts.push(frame.src || '', frame.title || '', frame.getAttribute('aria-label') || '');
                  }
                } catch (_) {}
                var frame = activeAppFrame();
                if (frame) parts.push(describeFrame(frame));
                return parts.join(' ');
              };
              var isGameContext = function(sourceWin) {
                return gamePattern.test(contextText(sourceWin || window));
              };
              var isTetrisContext = function(sourceWin) {
                return /(tetris|tetri|blocos)/i.test(contextText(sourceWin || window));
              };
              var isTextEntry = function(target) {
                if (!target) return false;
                var tag = (target.tagName || '').toLowerCase();
                return tag === 'input' || tag === 'textarea' || tag === 'select' ||
                  target.isContentEditable || target.closest && target.closest('[contenteditable="true"]');
              };
              var candidates = function(doc) {
                var selector = 'button,[role="button"],[role="tab"],a[href],[data-action],[data-app],[onclick],iframe[title],input,select,textarea,[tabindex]:not([tabindex="-1"])';
                var scope = doc.querySelector('.screen') || doc.body || doc;
                return Array.from(scope.querySelectorAll(selector)).filter(function(el) {
                  if (!visible(el)) return false;
                  if (el.getAttribute('tabindex') === '-1') return false;
                  if (el.getAttribute('aria-disabled') === 'true') return false;
                  return true;
                });
              };
              var focusElement = function(el) {
                if (!el) return;
                if (!el.hasAttribute('tabindex') && !/^(BUTTON|A|INPUT|SELECT|TEXTAREA|IFRAME)$/.test(el.tagName)) {
                  el.setAttribute('tabindex', '0');
                }
                el.focus({preventScroll:true});
                try { el.scrollIntoView({block:'nearest',inline:'nearest'}); } catch (_) {}
                Array.from(el.ownerDocument.querySelectorAll('.algorithomus-input-focus')).forEach(function(old){old.classList.remove('algorithomus-input-focus');});
                el.classList.add('algorithomus-input-focus');
              };
              var moveFocus = function(doc, direction) {
                var list = candidates(doc);
                if (!list.length) return;
                var current = doc.activeElement;
                if (list.indexOf(current) < 0) {
                  list.sort(function(a,b) {
                    var ar=a.getBoundingClientRect(), br=b.getBoundingClientRect();
                    return direction === 'ArrowLeft' || direction === 'ArrowUp'
                      ? (br.top-ar.top || br.left-ar.left)
                      : (ar.top-br.top || ar.left-br.left);
                  });
                  focusElement(list[0]);
                  return;
                }
                var r=current.getBoundingClientRect(), cx=r.left+r.width/2, cy=r.top+r.height/2;
                var best=null, bestScore=Infinity;
                list.forEach(function(el) {
                  if (el===current) return;
                  var q=el.getBoundingClientRect(), x=q.left+q.width/2, y=q.top+q.height/2;
                  var dx=x-cx, dy=y-cy, primary=0, secondary=0;
                  if (direction==='ArrowRight') { if(dx<=2)return; primary=dx; secondary=Math.abs(dy); }
                  if (direction==='ArrowLeft') { if(dx>=-2)return; primary=-dx; secondary=Math.abs(dy); }
                  if (direction==='ArrowDown') { if(dy<=2)return; primary=dy; secondary=Math.abs(dx); }
                  if (direction==='ArrowUp') { if(dy>=-2)return; primary=-dy; secondary=Math.abs(dx); }
                  var score=primary + secondary*1.7;
                  if(score<bestScore){bestScore=score;best=el;}
                });
                if (!best) {
                  list.sort(function(a,b) {
                    var ar=a.getBoundingClientRect(), br=b.getBoundingClientRect();
                    if(direction==='ArrowLeft') return br.right-ar.right;
                    if(direction==='ArrowRight') return ar.left-br.left;
                    if(direction==='ArrowUp') return br.bottom-ar.bottom;
                    return ar.top-br.top;
                  });
                  best=list[0];
                }
                focusElement(best);
              };
              var activate = function(doc) {
                var current=doc.activeElement;
                if (!current || current===doc.body || current===doc.documentElement) {
                  var first=candidates(doc)[0];
                  if(first){focusElement(first);first.click();}
                  return;
                }
                if (current.tagName==='IFRAME') { current.focus(); return; }
                if (typeof current.click==='function') current.click();
              };
              var goBack = function(sourceWin) {
                var docs=[];
                try { if(sourceWin && sourceWin.document) docs.push(sourceWin.document); } catch (_) {}
                if(docs.indexOf(document)<0) docs.push(document);
                var selectors = '[data-action="back"],[data-action*="close"],[aria-label*="Voltar" i],[aria-label*="Fechar" i],[title*="Voltar" i],[title*="Fechar" i]';
                for(var i=0;i<docs.length;i++){
                  var el=Array.from(docs[i].querySelectorAll(selectors)).find(visible);
                  if(el){el.click();return;}
                }
                var home=document.querySelector('[data-action="home"]');
                if(visible(home)){home.click();return;}
                if(sourceWin && sourceWin!==window){try{sourceWin.history.back();return;}catch(_){}}
                if(window.history.length>1) window.history.back();
              };
              var keyCodeFor = function(key) {
                var codes={ArrowLeft:37,ArrowUp:38,ArrowRight:39,ArrowDown:40,Enter:13,Escape:27,' ':32,Tab:9,Shift:16,PageUp:33,PageDown:34};
                return codes[key] || (key.length===1 ? key.toUpperCase().charCodeAt(0) : 0);
              };
              var sendKey = function(targetWin, key, action, repeat) {
                try {
                  var code=key===' ' ? 'Space' : key;
                  var init={key:key,code:code,bubbles:true,cancelable:true,repeat:!!repeat,keyCode:keyCodeFor(key),which:keyCodeFor(key)};
                  var ev=new targetWin.KeyboardEvent(action==='up'?'keyup':'keydown',init);
                  targetWin.document.dispatchEvent(ev);
                } catch (_) {}
              };
              var patternCursor = {row:1,col:1,drawing:false};
              var handleLockPattern = function(event, sourceWin) {
                if (sourceWin !== window || event.type !== 'keydown') return false;
                var pad=document.getElementById('lockPad');
                if(!visible(pad) || !/^Arrow(Left|Right|Up|Down)$/.test(event.key) && event.key!=='Enter') return false;
                var dots=Array.from(pad.querySelectorAll('circle')).map(function(dot) {
                  var r=dot.getBoundingClientRect();
                  return {el:dot,x:r.left+r.width/2,y:r.top+r.height/2};
                }).filter(function(dot){return dot.x>0&&dot.y>0;});
                dots.sort(function(a,b){return a.y-b.y||a.x-b.x;});
                var index=patternCursor.row*3+patternCursor.col;
                var point=dots.length>=9 ? dots[index] : null;
                var rect=pad.getBoundingClientRect();
                var x=point?point.x:rect.left+rect.width*(0.1666667+patternCursor.col*0.3333333);
                var y=point?point.y:rect.top+rect.height*(0.1666667+patternCursor.row*0.3333333);
                var sendPointer=function(type,px,py,dot) {
                  try {
                    var target=(dot && dot.el) || pad.querySelector('svg') || pad;
                    target.dispatchEvent(new PointerEvent(type,{
                      bubbles:true,cancelable:true,composed:true,pointerId:1,pointerType:'mouse',
                      isPrimary:true,button:0,buttons:type==='pointerup'?0:1,clientX:px,clientY:py
                    }));
                  } catch (_) {}
                };
                if(event.key==='Enter') {
                  event.preventDefault();event.stopImmediatePropagation();
                  if(!patternCursor.drawing) {
                    patternCursor.drawing=true;
                    sendPointer('pointerdown',x,y,point);
                  } else {
                    sendPointer('pointerup',x,y,point);
                    patternCursor.drawing=false;
                    patternCursor.row=1;patternCursor.col=1;
                  }
                  return true;
                }
                event.preventDefault();event.stopImmediatePropagation();
                if(event.key==='ArrowLeft') patternCursor.col=Math.max(0,patternCursor.col-1);
                if(event.key==='ArrowRight') patternCursor.col=Math.min(2,patternCursor.col+1);
                if(event.key==='ArrowUp') patternCursor.row=Math.max(0,patternCursor.row-1);
                if(event.key==='ArrowDown') patternCursor.row=Math.min(2,patternCursor.row+1);
                var nextIndex=patternCursor.row*3+patternCursor.col;
                var nextPoint=dots.length>=9?dots[nextIndex]:null;
                var nx=nextPoint?nextPoint.x:rect.left+rect.width*(0.1666667+patternCursor.col*0.3333333);
                var ny=nextPoint?nextPoint.y:rect.top+rect.height*(0.1666667+patternCursor.row*0.3333333);
                if(patternCursor.drawing) sendPointer('pointermove',nx,ny,nextPoint);
                return true;
              };
              var handleKey = function(event, sourceWin) {
                sourceWin=sourceWin || window;
                if (handleLockPattern(event,sourceWin)) return;
                if (event.__algorithomusHandled || isTextEntry(event.target)) return;
                var game=isGameContext(sourceWin);
                if (game) {
                  var k=(event.key||'').toLowerCase();
                  var mapped={w:'ArrowUp',a:'ArrowLeft',s:'ArrowDown',d:'ArrowRight'};
                  if(mapped[k]) {
                    event.preventDefault();
                    event.stopImmediatePropagation();
                    sendKey(sourceWin,mapped[k],event.type==='keyup'?'up':'down',event.repeat);
                  }
                  return;
                }
                if (event.type!=='keydown') return;
                if (/^Arrow(Left|Right|Up|Down)$/.test(event.key)) {
                  event.preventDefault(); event.stopImmediatePropagation();
                  moveFocus(sourceWin.document,event.key);
                } else if (event.key==='Enter' || event.key===' ') {
                  var active=sourceWin.document.activeElement;
                  if (!isTextEntry(active)) {
                    event.preventDefault(); event.stopImmediatePropagation();
                    activate(sourceWin.document);
                  }
                } else if (event.key==='Escape' || event.key==='Backspace') {
                  event.preventDefault(); event.stopImmediatePropagation();
                  goBack(sourceWin);
                }
              };
              window.__algorithomusHandleKey = handleKey;
              var installFrame = function(frame) {
                try {
                  var doc=frame.contentDocument, win=frame.contentWindow;
                  if(!doc || !win || frame.__algorithomusInputDoc===doc) return;
                  frame.__algorithomusInputDoc=doc;
                  var style=doc.createElement('style');
                  style.textContent='.algorithomus-input-focus{outline:2px solid #00e5c0!important;outline-offset:3px!important}';
                  (doc.head||doc.documentElement).appendChild(style);
                  doc.addEventListener('keydown',function(e){handleKey(e,win);},true);
                  doc.addEventListener('keyup',function(e){handleKey(e,win);},true);
                } catch (_) {}
              };
              var scanFrames = function() { frameList().forEach(installFrame); };
              var style=document.createElement('style');
              style.textContent='.algorithomus-input-focus{outline:2px solid #00e5c0!important;outline-offset:3px!important}';
              (document.head||document.documentElement).appendChild(style);
              document.addEventListener('keydown',function(e){handleKey(e,window);},true);
              document.addEventListener('keyup',function(e){handleKey(e,window);},true);
              window.__algorithomusNativeInput = function(token, action, repeat) {
                var game=isGameContext(window), tetris=isTetrisContext(window);
                var map={
                  BUTTON_A: game ? (tetris?'ArrowUp':' ') : 'Enter',
                  BUTTON_B: game ? (tetris?' ':'Escape') : 'Escape',
                  BUTTON_X: game ? (tetris?'ArrowDown':'Enter') : ' ',
                  BUTTON_Y: game ? (tetris?'Shift':'Escape') : 'Tab',
                  BUTTON_START: 'Enter',
                  BUTTON_SELECT: 'Escape',
                  BUTTON_L1: game ? 'ArrowLeft' : 'PageUp',
                  BUTTON_R1: game ? 'ArrowRight' : 'PageDown',
                  BUTTON_L2: game ? (tetris ? 'ArrowDown' : ' ') : 'PageUp',
                  BUTTON_R2: game ? ' ' : 'PageDown'
                };
                var key=map[token] || token;
                var frame=activeAppFrame();
                var target=frame ? frame.contentWindow : window;
                if(!target) target=window;
                sendKey(target,key,action,repeat);
              };
              var observer=new MutationObserver(scanFrames);
              observer.observe(document.documentElement,{childList:true,subtree:true});
              scanFrames();
              window.addEventListener('load',scanFrames,true);
            })();
        """.trimIndent()
        webView.evaluateJavascript(script, null)
    }

    private fun mapControllerKey(keyCode: Int): String? = when (keyCode) {
        KeyEvent.KEYCODE_DPAD_UP -> "ArrowUp"
        KeyEvent.KEYCODE_DPAD_DOWN -> "ArrowDown"
        KeyEvent.KEYCODE_DPAD_LEFT -> "ArrowLeft"
        KeyEvent.KEYCODE_DPAD_RIGHT -> "ArrowRight"
        KeyEvent.KEYCODE_DPAD_CENTER, KeyEvent.KEYCODE_BUTTON_A -> "BUTTON_A"
        KeyEvent.KEYCODE_BUTTON_B -> "BUTTON_B"
        KeyEvent.KEYCODE_BUTTON_X -> "BUTTON_X"
        KeyEvent.KEYCODE_BUTTON_Y -> "BUTTON_Y"
        KeyEvent.KEYCODE_BUTTON_START, KeyEvent.KEYCODE_BUTTON_MODE -> "BUTTON_START"
        KeyEvent.KEYCODE_BUTTON_SELECT -> "BUTTON_SELECT"
        KeyEvent.KEYCODE_BUTTON_L1 -> "BUTTON_L1"
        KeyEvent.KEYCODE_BUTTON_R1 -> "BUTTON_R1"
        KeyEvent.KEYCODE_BUTTON_L2 -> "BUTTON_L2"
        KeyEvent.KEYCODE_BUTTON_R2 -> "BUTTON_R2"
        KeyEvent.KEYCODE_BUTTON_C -> "BUTTON_L2"
        KeyEvent.KEYCODE_BUTTON_Z -> "BUTTON_R2"
        KeyEvent.KEYCODE_BUTTON_THUMBL -> "BUTTON_SELECT"
        KeyEvent.KEYCODE_BUTTON_THUMBR -> "BUTTON_START"
        else -> null
    }

    private fun sendControllerInput(key: String, action: Int, repeat: Boolean) {
        if (!::webView.isInitialized) return
        val actionName = if (action == KeyEvent.ACTION_UP) "up" else "down"
        webView.evaluateJavascript(
            "if(window.__algorithomusNativeInput){window.__algorithomusNativeInput('$key','$actionName',$repeat);}",
            null
        )
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        val controllerEvent = event.isFromSource(InputDevice.SOURCE_GAMEPAD) ||
            event.isFromSource(InputDevice.SOURCE_DPAD) ||
            event.isFromSource(InputDevice.SOURCE_JOYSTICK) ||
            KeyEvent.isGamepadButton(event.keyCode)
        if (controllerEvent && (event.action == KeyEvent.ACTION_DOWN || event.action == KeyEvent.ACTION_UP)) {
            val mapped = mapControllerKey(event.keyCode)
            if (mapped != null) {
                sendControllerInput(mapped, event.action, event.repeatCount > 0)
                return true
            }
        }
        return super.dispatchKeyEvent(event)
    }

    private fun axisValue(event: MotionEvent, vararg axes: Int): Float {
        var strongest = 0f
        for (axis in axes) {
            val value = event.getAxisValue(axis)
            if (abs(value) > abs(strongest)) strongest = value
        }
        return strongest
    }

    private fun updateJoystickKey(key: String, pressed: Boolean) {
        val alreadyPressed = activeJoystickKeys.contains(key)
        if (pressed && !alreadyPressed) {
            activeJoystickKeys.add(key)
            sendControllerInput(key, KeyEvent.ACTION_DOWN, false)
        } else if (!pressed && alreadyPressed) {
            activeJoystickKeys.remove(key)
            sendControllerInput(key, KeyEvent.ACTION_UP, false)
        }
    }

    override fun dispatchGenericMotionEvent(event: MotionEvent): Boolean {
        if (event.action == MotionEvent.ACTION_MOVE && event.isFromSource(InputDevice.SOURCE_JOYSTICK)) {
            // Standard Android gamepad axes cover Xbox, PlayStation and generic HID pads.
            // Accept either stick for movement and the hat axes for digital D-pads.
            val x = axisValue(event, MotionEvent.AXIS_X, MotionEvent.AXIS_RX, MotionEvent.AXIS_HAT_X)
            val y = axisValue(event, MotionEvent.AXIS_Y, MotionEvent.AXIS_RY, MotionEvent.AXIS_HAT_Y)
            updateJoystickKey("ArrowLeft", x < -0.55f)
            updateJoystickKey("ArrowRight", x > 0.55f)
            updateJoystickKey("ArrowUp", y < -0.55f)
            updateJoystickKey("ArrowDown", y > 0.55f)

            // Some controllers expose L2/R2 as analog axes instead of key codes.
            val leftTrigger = maxOf(
                event.getAxisValue(MotionEvent.AXIS_LTRIGGER),
                event.getAxisValue(MotionEvent.AXIS_BRAKE)
            )
            val rightTrigger = maxOf(
                event.getAxisValue(MotionEvent.AXIS_RTRIGGER),
                event.getAxisValue(MotionEvent.AXIS_GAS)
            )
            updateJoystickKey("BUTTON_L2", leftTrigger > 0.55f)
            updateJoystickKey("BUTTON_R2", rightTrigger > 0.55f)
            return true
        }
        // Mouse move/scroll and stylus input remain native WebView events.
        return super.dispatchGenericMotionEvent(event)
    }

    override fun onPause() {
        activeJoystickKeys.toList().forEach { updateJoystickKey(it, false) }
        super.onPause()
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
        enterImmersiveMode()
        if (::webView.isInitialized) {
            webView.post {
                applyViewportFix()
                webView.requestFocus()
            }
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
