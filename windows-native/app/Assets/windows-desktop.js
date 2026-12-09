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

  function clickKeyboardTarget(event) {
    if (isTextEntry(event.target)) return false;

    var active = document.activeElement;
    if (isTextEntry(active)) return false;

    var target = hoveredAction && isVisible(hoveredAction) ? hoveredAction : null;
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

    if (event.key === "F5") {
      event.preventDefault();
      event.stopImmediatePropagation();
      sendHostMessage("algorithomus:reload");
      return;
    }

    if (window !== window.top) return;

    var phone = window.Celular;
    if (!phone) return;

    // Dedicated multimedia keys call the phone's existing side-button actions.
    if (event.key === "AudioVolumeUp" || event.key === "VolumeUp" ||
        event.code === "AudioVolumeUp" || event.key === "NumpadAdd" ||
        event.key === "+") {
      if (!isTextEntry(event.target) &&
          clickAction('[data-action="volume-up"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }

    if (event.key === "AudioVolumeDown" || event.key === "VolumeDown" ||
        event.code === "AudioVolumeDown" || event.key === "NumpadSubtract" ||
        event.key === "-") {
      if (!isTextEntry(event.target) &&
          clickAction('[data-action="volume-down"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }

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

    // The arrow-up key opens the lock-screen pattern/passcode panel when
    // the phone is locked. It does nothing while an app/game is active.
    if (event.key === "ArrowUp" &&
        !isTextEntry(event.target) &&
        !(phone.nav && phone.nav.current && phone.nav.current()) &&
        clickAction('[data-action="lock-passcode"]')) {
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
