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

    // The phone's arrow-key shortcuts belong only to its home screen.
    // They must never steal directional controls from Snake or Tetris,
    // or from any other app running inside the phone.
    if (window !== window.top || event.repeat || event.defaultPrevented ||
        event.altKey || event.ctrlKey || event.metaKey || event.shiftKey ||
        isTextEntry(event.target)) return;

    var phone = window.Celular;
    if (!phone || !phone.nav || !phone.home || !phone.notifications) return;
    if (phone.nav.current && phone.nav.current()) return;
    if (phone.lock && phone.lock.isLocked && phone.lock.isLocked()) return;
    if (phone.device && phone.device.isUnavailable && phone.device.isUnavailable()) return;
    if (phone.notifications.isOpen && phone.notifications.isOpen()) return;

    var screen = document.getElementById("screen");
    if (screen && screen.classList.contains("is-recents")) return;

    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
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
      phone.notifications.shade(true);
    }
  }, true);
})();