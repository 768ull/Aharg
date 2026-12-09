(function () {
  "use strict";
  if (window.__algorithomusDesktopKeysInstalled) return;
  window.__algorithomusDesktopKeysInstalled = true;

  function sendHostMessage(value) {
    try {
      if (window.chrome && window.chrome.webview) {
        window.chrome.webview.postMessage(value);
        return true;
      }
    } catch (_) {}
    return false;
  }

  function hideManualSaveControls() {
    var controls = document.querySelectorAll('button,[role="button"],input[type="button"],input[type="submit"]');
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

  function isTextEntry(target) {
    if (!target || !target.tagName) return false;
    var tag = target.tagName.toLowerCase();
    return tag === "input" || tag === "textarea" || tag === "select" ||
      target.isContentEditable || target.getAttribute("role") === "textbox";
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

    if (event.key === "F5") {
      event.preventDefault();
      event.stopImmediatePropagation();
      sendHostMessage("algorithomus:reload");
      return;
    }

    if (window !== window.top) return;

    // The left/right arrows switch home pages only. When an app or game is
    // open, its own keyboard controls receive the original arrow keys.
    if (event.repeat || event.defaultPrevented || event.altKey || event.ctrlKey ||
        event.metaKey || event.shiftKey || isTextEntry(event.target)) return;

    var phone = window.Celular;
    if (!phone || !phone.nav || !phone.home || !phone.notifications) return;
    if (phone.nav.current && phone.nav.current()) return;
    if (phone.lock && phone.lock.isLocked && phone.lock.isLocked()) return;
    if (phone.device && phone.device.isUnavailable && phone.device.isUnavailable()) return;

    var screen = document.getElementById("screen");
    if (screen && screen.classList.contains("is-recents")) return;

    var notificationsOpen = !!(phone.notifications.isOpen && phone.notifications.isOpen());

    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      // Do not switch home pages while the quick-settings shade is open.
      if (notificationsOpen) return;
      var current = Number(phone.home.currentPage ? phone.home.currentPage() : 0) || 0;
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
      // The same key opens the shade when closed and closes it when open.
      phone.notifications.shade(!notificationsOpen);
    }
  }, true);
})();