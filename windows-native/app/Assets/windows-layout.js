(function () {
  // The phone layout belongs only to the outer simulator document. Child app
  // iframes keep their own original CSS and viewport without desktop overrides.
  if (window !== window.top) return;
  if (window.__algorithomusWindowsLayoutInstalled) return;
  window.__algorithomusWindowsLayoutInstalled = true;

  // Keep the game's own accessibility warning as the first screen.
  // Never create a second, native imitation of its "Entendi" dialog.
  var originalWarningDismissed = false;
  var originalWarningObserver = null;
  var warningAcknowledgementKey = "algorithomus.windows.originalWarningDismissed";

  function restoreOriginalWarningState() {
    if (originalWarningDismissed) return;
    try {
      originalWarningDismissed =
        window.localStorage.getItem(warningAcknowledgementKey) === "1" ||
        window.sessionStorage.getItem(warningAcknowledgementKey) === "1";
    } catch (_) {}

    if (originalWarningDismissed) {
      var restoredRoot = document.documentElement;
      if (restoredRoot) {
        restoredRoot.classList.remove("algorithomus-windows-force-original-warning");
        restoredRoot.dataset.algorithomusWarningDismissed = "1";
      }
      if (originalWarningObserver) {
        originalWarningObserver.disconnect();
        originalWarningObserver = null;
      }
    }
  }

  function installOriginalWarningFlow() {
    restoreOriginalWarningState();
    var root = document.documentElement;
    if (root && !originalWarningDismissed &&
        !root.classList.contains("algorithomus-windows-force-original-warning")) {
      root.classList.add("algorithomus-windows-force-original-warning");
    }
    if (!document.__algorithomusOriginalWarningListener) {
      document.__algorithomusOriginalWarningListener = true;
      document.addEventListener("click", function (event) {
        var target = event.target;
        if (target && target.closest && target.closest("#intro-warn-btn")) {
          originalWarningDismissed = true;
          try {
            window.localStorage.setItem(warningAcknowledgementKey, "1");
            window.sessionStorage.setItem(warningAcknowledgementKey, "1");
            if (window.__algorithomusPersistNow) window.__algorithomusPersistNow(true);
          } catch (_) {}
          var currentRoot = document.documentElement;
          if (currentRoot) {
            currentRoot.classList.remove("algorithomus-windows-force-original-warning");
            currentRoot.dataset.algorithomusWarningDismissed = "1";
          }
          if (originalWarningObserver) {
            originalWarningObserver.disconnect();
            originalWarningObserver = null;
          }
          try {
            if (window.chrome && window.chrome.webview) {
              window.chrome.webview.postMessage("algorithomus:original-warning-dismissed");
            }
          } catch (_) {}
        }
      }, true);
    }
    if (root && window.MutationObserver && !originalWarningObserver) {
      originalWarningObserver = new MutationObserver(function () {
        if (!originalWarningDismissed) installOriginalWarningFlow();
      });
      originalWarningObserver.observe(root, {
        attributes: true,
        attributeFilter: ["class"]
      });
    }
  }

  function installLayout() {
    installOriginalWarningFlow();
    var styleId = "algorithomus-windows-desktop-layout";
    if (!document.getElementById(styleId)) {
      var style = document.createElement("style");
      style.id = styleId;
      style.textContent = [
        "html,body{width:100%!important;height:100%!important;min-height:100%!important;overflow:hidden!important;margin:0!important}",
        ".stage{position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;min-height:100vh!important;margin:0!important;padding:24px!important;display:flex!important;align-items:center!important;justify-content:center!important;overflow:hidden!important;box-sizing:border-box!important}",
        ".device{transform-origin:center center!important;rotate:0deg!important;flex:none!important}",
        "html.algorithomus-windows-force-original-warning #intro-warn{display:flex!important;position:fixed!important;inset:0!important;align-items:center!important;justify-content:center!important;visibility:visible!important;opacity:1!important;pointer-events:auto!important;z-index:2147483646!important;}",
        "#intro-warn{z-index:2147483646!important;}"
      ].join(" ");
      (document.documentElement || document.head).appendChild(style);
    }

    var device = document.getElementById("device");
    if (!device) return;

    var viewport = window.visualViewport;
    var availableWidth = Math.max(1, (viewport ? viewport.width : document.documentElement.clientWidth) - 48);
    var availableHeight = Math.max(1, (viewport ? viewport.height : document.documentElement.clientHeight) - 48);
    var naturalWidth = device.offsetWidth || 336;
    var naturalHeight = device.offsetHeight || 656;
    var scale = Math.min(2.2, availableWidth / naturalWidth, availableHeight / naturalHeight);

    if (!Number.isFinite(scale) || scale <= 0) scale = 1;
    document.documentElement.style.setProperty("--device-scale", String(scale));
  }

  // Install the warning/style immediately when WebView2 creates the document,
  // then run again after layout information and the device element are available.
  installLayout();

  var schedule = function () { window.requestAnimationFrame(installLayout); };
  window.addEventListener("DOMContentLoaded", schedule, { once: true });
  window.addEventListener("load", schedule, { passive: true });
  window.addEventListener("resize", schedule, { passive: true });
  if (window.visualViewport) {
    window.visualViewport.addEventListener("resize", schedule, { passive: true });
  }
  if (window.ResizeObserver) {
    new ResizeObserver(schedule).observe(document.documentElement);
  }
  schedule();
})();