(function () {
  "use strict";
  if (window.__algorithomusDesktopKeysInstalled) return;
  window.__algorithomusDesktopKeysInstalled = true;

  var hoveredAction = null;
  var actionSelector = [
    "button:not([disabled])",
    "a[href]",
    '[role="button"]',
    "[data-action]",
    "[data-app]",
    ".app-icon",
    ".home__app",
    ".dock__item",
    '[tabindex]:not([tabindex="-1"])'
  ].join(",");

  function sendHostMessage(value) {
    try {
      if (window.chrome && window.chrome.webview) {
        window.chrome.webview.postMessage(value);
        return true;
      }
    } catch (_) {}
    return false;
  }

  var hostConnectivityBadge = null;

  function renderHostConnectivityStatus(state) {
    if (!state || typeof state.serverAvailable !== "boolean") return;
    if (!hostConnectivityBadge) {
      hostConnectivityBadge = document.getElementById("algorithomus-host-connectivity-status");
      if (!hostConnectivityBadge) {
        hostConnectivityBadge = document.createElement("div");
        hostConnectivityBadge.id = "algorithomus-host-connectivity-status";
        hostConnectivityBadge.setAttribute("role", "status");
        hostConnectivityBadge.setAttribute("aria-live", "polite");
        hostConnectivityBadge.style.cssText = [
          "position:fixed",
          "top:12px",
          "left:12px",
          "z-index:2147483647",
          "max-width:min(220px,calc(100vw - 24px))",
          "padding:7px 10px",
          "border-radius:9px",
          "font:600 11px/1.35 system-ui,sans-serif",
          "letter-spacing:.02em",
          "color:#fff",
          "background:rgba(12,18,28,.94)",
          "border:1px solid rgba(255,255,255,.22)",
          "box-shadow:0 4px 18px rgba(0,0,0,.35)",
          "pointer-events:none",
          "user-select:none",
          "box-sizing:border-box"
        ].join(";");
        (document.body || document.documentElement).appendChild(hostConnectivityBadge);
      }
    }

    var localMode = state.localMode === true || state.mode === "offline-local";
    var message;
    if (state.serverAvailable) {
      message = localMode
        ? "INTERNET DISPONÍVEL · CÓPIA LOCAL ATIVA"
        : "INTERNET CONECTADA · SERVIDOR ONLINE";
      hostConnectivityBadge.style.borderColor = "rgba(76,205,143,.65)";
      hostConnectivityBadge.style.background = "rgba(8,43,34,.95)";
    } else {
      message = localMode
        ? "SEM INTERNET · JOGO FUNCIONANDO OFFLINE"
        : "SEM INTERNET · MUDANDO PARA OFFLINE";
      hostConnectivityBadge.style.borderColor = "rgba(255,177,82,.75)";
      hostConnectivityBadge.style.background = "rgba(65,37,10,.96)";
    }
    hostConnectivityBadge.textContent = message;
    hostConnectivityBadge.hidden = false;
  }

  window.addEventListener("algorithomus:host-connectivity-change", function (event) {
    renderHostConnectivityStatus(event && event.detail);
  });

  function restoreHostConnectivityStatus() {
    if (window.__algorithomusHostConnectivity) {
      renderHostConnectivityStatus(window.__algorithomusHostConnectivity);
    }
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", restoreHostConnectivityStatus, { once: true });
  } else {
    restoreHostConnectivityStatus();
  }

  function isVisible(element) {
    if (!element || !document.documentElement.contains(element)) return false;
    var style = window.getComputedStyle(element);
    if (style.display === "none" || style.visibility === "hidden" ||
        Number(style.opacity) === 0) return false;
    return !!(element.getClientRects && element.getClientRects().length);
  }

  function closestAction(element) {
    if (!element || element.nodeType !== 1 || !element.closest) return null;
    var candidate = element.closest(actionSelector);
    return candidate && isVisible(candidate) ? candidate : null;
  }

  function isTextEntry(target) {
    if (!target || !target.tagName) return false;
    var tag = target.tagName.toLowerCase();
    return tag === "input" || tag === "textarea" || tag === "select" ||
      target.isContentEditable || target.getAttribute("role") === "textbox";
  }

  function findDialogAction() {
    var startupButton = document.getElementById("intro-warn-btn");
    if (isVisible(startupButton)) return startupButton;

    var dialogs = document.querySelectorAll(
      '[role="dialog"],[role="alertdialog"],.modal,.warning,.notice,.intro-warning'
    );
    for (var i = 0; i < dialogs.length; i++) {
      if (!isVisible(dialogs[i])) continue;
      var buttons = dialogs[i].querySelectorAll("button:not([disabled]),[role=\"button\"]");
      for (var j = 0; j < buttons.length; j++) {
        if (isVisible(buttons[j])) return buttons[j];
      }
    }

    // The first-run safety notice uses an acknowledgement button.
    var allButtons = document.querySelectorAll("button:not([disabled])");
    for (var k = 0; k < allButtons.length; k++) {
      if (!isVisible(allButtons[k])) continue;
      var label = (allButtons[k].innerText || allButtons[k].textContent || "")
        .replace(/\s+/g, " ").trim().toLowerCase();
      if (label === "entendi" || label === "ok") return allButtons[k];
    }
    return null;
  }

  function clickAction(selector) {
    var target = document.querySelector(selector);
    if (!isVisible(target)) return false;
    target.click();
    return true;
  }

  function isLockCodePanelOpen() {
    var panel = document.getElementById("lockCode");
    if (!panel) return false;
    var style = window.getComputedStyle(panel);
    if (style.display === "none" || style.visibility === "hidden" ||
        Number(style.opacity) < 0.05) return false;
    var rect = panel.getBoundingClientRect();
    return rect.width > 0 && rect.height > 0;
  }

  function dispatchSwipe(element, startX, startY, endY) {
    if (!element) return;
    var steps = 5;
    try {
      element.dispatchEvent(new PointerEvent("pointerdown", {
        pointerId: 7, pointerType: "touch", isPrimary: true,
        clientX: startX, clientY: startY, bubbles: true, cancelable: true
      }));
      for (var i = 1; i <= steps; i++) {
        element.dispatchEvent(new PointerEvent("pointermove", {
          pointerId: 7, pointerType: "touch", isPrimary: true,
          clientX: startX, clientY: startY + (endY - startY) * i / steps,
          bubbles: true, cancelable: true
        }));
      }
      element.dispatchEvent(new PointerEvent("pointerup", {
        pointerId: 7, pointerType: "touch", isPrimary: true,
        clientX: startX, clientY: endY, bubbles: true, cancelable: true
      }));
    } catch (_) {}

    if (!isLockCodePanelOpen() || !window.Touch || !window.TouchEvent) return;
    try {
      var points = [
        { y: startY, type: "touchstart" },
        { y: startY + (endY - startY) * 0.35, type: "touchmove" },
        { y: startY + (endY - startY) * 0.7, type: "touchmove" },
        { y: endY, type: "touchend" }
      ];
      points.forEach(function (point, index) {
        var touch = new Touch({
          identifier: 77, target: element, clientX: startX, clientY: point.y,
          pageX: startX + window.scrollX, pageY: point.y + window.scrollY,
          screenX: startX, screenY: point.y, radiusX: 2, radiusY: 2,
          rotationAngle: 0, force: index === points.length - 1 ? 0 : 0.7
        });
        var active = point.type === "touchend" ? [] : [touch];
        element.dispatchEvent(new TouchEvent(point.type, {
          touches: active, targetTouches: active, changedTouches: [touch],
          bubbles: true, cancelable: true
        }));
      });
    } catch (_) {}
  }

  function toggleLockPasscode() {
    var lock = document.getElementById("lock");
    if (!lock || !lock.classList.contains("is-locked")) return false;

    if (isLockCodePanelOpen()) {
      var rect = lock.getBoundingClientRect();
      dispatchSwipe(lock, rect.left + rect.width / 2,
        rect.top + rect.height * 0.28,
        rect.top + rect.height * 0.88);
      return true;
    }

    return clickAction('#lock .lock__handle[data-action="lock-passcode"]') ||
      clickAction('[data-action="lock-passcode"]');
  }

  window.__algorithomusHandleVolumeKey = function (direction) {
    var selector = direction === "up" ? '[data-action="volume-up"]' : '[data-action="volume-down"]';
    var target = document.querySelector(selector);
    if (!isVisible(target)) return false;
    target.click();
    return true;
  };

  window.__algorithomusActivateKeyboardTarget = function () {
    var fakeEvent = {
      target: document.activeElement,
      preventDefault: function () {},
      stopImmediatePropagation: function () {}
    };
    return clickKeyboardTarget(fakeEvent);
  };

  function clickKeyboardTarget(event) {
    if (isTextEntry(event.target)) return false;

    var active = document.activeElement;
    if (isTextEntry(active)) return false;

    var startupButton = document.getElementById("intro-warn-btn");
    var target = isVisible(startupButton) ? startupButton : null;
    if (!target) target = hoveredAction && isVisible(hoveredAction) ? hoveredAction : null;
    if (!target) target = closestAction(active);
    if (!target) target = findDialogAction();
    if (!target) return false;

    event.preventDefault();
    event.stopImmediatePropagation();
    target.click();
    return true;
  }

  // Track the actual item under the mouse. Enter/Space then activate it
  // just like clicking it, including app icons, launcher controls and dialogs.
  window.addEventListener("pointermove", function (event) {
    hoveredAction = closestAction(document.elementFromPoint(event.clientX, event.clientY));
  }, true);
  window.addEventListener("pointerleave", function () {
    hoveredAction = null;
  }, true);

  function hideManualSaveControls() {
    var controls = document.querySelectorAll(
      'button,[role="button"],input[type="button"],input[type="submit"]'
    );
    for (var i = 0; i < controls.length; i++) {
      var item = controls[i];
      if (item.getAttribute("data-algorithomus-save-hidden") === "1") continue;
      var labels = [
        item.innerText || item.textContent || "",
        item.getAttribute("aria-label") || "",
        item.getAttribute("title") || "",
        item.value || ""
      ];
      var isManualSave = labels.some(function (label) {
        label = String(label).replace(/\s+/g, " ").trim().toLowerCase();
        label = label.replace(/^💾\s*/, "");
        return /^(salvar|salvar jogo|salvar progresso|salvar manualmente|save|save game|save progress)$/.test(label);
      });
      if (isManualSave) {
        item.setAttribute("data-algorithomus-save-hidden", "1");
        item.style.setProperty("display", "none", "important");
      }
    }
  }

  function installSaveControlCleanup() {
    hideManualSaveControls();
    if (window.MutationObserver && document.documentElement) {
      var observer = new MutationObserver(hideManualSaveControls);
      observer.observe(document.documentElement, { childList: true, subtree: true });
    }
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", installSaveControlCleanup, { once: true });
  } else {
    installSaveControlCleanup();
  }

  window.addEventListener("keydown", function (event) {
    if (event.key === "Escape" || (event.key === "F4" && event.altKey)) {
      event.preventDefault();
      event.stopImmediatePropagation();
      sendHostMessage("algorithomus:exit");
      return;
    }

    if (event.key && event.key.toLowerCase() === "s" && event.ctrlKey && event.shiftKey) {
      event.preventDefault();
      event.stopImmediatePropagation();
      sendHostMessage("algorithomus:configure-server");
      return;
    }

    if (event.key === "F11") {
      event.preventDefault();
      event.stopImmediatePropagation();
      sendHostMessage("algorithomus:toggle-window-mode");
      return;
    }

    // Some keyboards deliver media keys to WebView2 before DOM keydown.
    // Keep this route as a fallback when the native host did not consume them.
    if (!isTextEntry(event.target) &&
        (event.key === "AudioVolumeUp" || event.key === "VolumeUp" ||
         event.code === "AudioVolumeUp" || event.key === "NumpadAdd" ||
         event.key === "+")) {
      if (window.__algorithomusHandleVolumeKey("up")) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }
    if (!isTextEntry(event.target) &&
        (event.key === "AudioVolumeDown" || event.key === "VolumeDown" ||
         event.code === "AudioVolumeDown" || event.key === "NumpadSubtract" ||
         event.key === "-")) {
      if (window.__algorithomusHandleVolumeKey("down")) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }

    if (window !== window.top) return;

    var phone = window.Celular;
    if (!phone) return;


    // The physical Power key is preferred. P is a convenient fallback only
    // on the launcher, so it will not steal a game's or app's P key.
    if (event.key === "Power" || event.key === "Sleep" ||
        (event.key && event.key.toLowerCase() === "p" &&
         !(phone.nav && phone.nav.current && phone.nav.current()) &&
         !isTextEntry(event.target))) {
      if (clickAction('[data-action="power"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }

    if (event.repeat || event.defaultPrevented || event.altKey || event.ctrlKey ||
        event.metaKey || event.shiftKey) return;

    // Enter or Space activates the button/app currently under the pointer.
    // Native focused controls and text fields keep their regular keyboard behavior.
    if (event.key === "Enter" || event.key === " ") {
      clickKeyboardTarget(event);
      return;
    }

    // ArrowUp toggles the lock-screen pattern/passcode panel in both directions.
    // A downward swipe closes the panel, matching the real phone gesture.
    if (event.key === "ArrowUp" &&
        !isTextEntry(event.target) &&
        !(phone.nav && phone.nav.current && phone.nav.current()) &&
        toggleLockPasscode()) {
      event.preventDefault();
      event.stopImmediatePropagation();
      return;
    }

    // The three Android navigation buttons have dedicated keyboard keys.
    if (!isTextEntry(event.target)) {
      if ((event.key === "Backspace" || event.key === "BrowserBack") &&
          clickAction('[data-action="back"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
        return;
      }
      if (event.key === "Home" && clickAction('[data-action="home"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
        return;
      }
      if (event.key === "End" && clickAction('[data-action="recents"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
        return;
      }
    }

    if (!phone.nav || !phone.home || !phone.notifications) return;
    if (phone.nav.current && phone.nav.current()) return;
    if (phone.lock && phone.lock.isLocked && phone.lock.isLocked()) return;
    if (phone.device && phone.device.isUnavailable && phone.device.isUnavailable()) return;

    var screen = document.getElementById("screen");
    if (screen && screen.classList.contains("is-recents")) return;

    var notificationsOpen = !!(
      phone.notifications.isOpen && phone.notifications.isOpen()
    );

    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      if (notificationsOpen) return;
      var current = Number(
        phone.home.currentPage ? phone.home.currentPage() : 0
      ) || 0;
      var next = current + (event.key === "ArrowRight" ? 1 : -1);
      if (next < 0 || next > 1) return;
      event.preventDefault();
      event.stopImmediatePropagation();
      phone.home.page(next);
      return;
    }

    if (event.key === "ArrowDown") {
      event.preventDefault();
      event.stopImmediatePropagation();
      phone.notifications.shade(!notificationsOpen);
    }
  }, true);
})();
