(function () {
  "use strict";
  if (window !== window.top) return;

  if (window.__algorithomusGooglebookDesktopInstalled) {
    if (window.__algorithomusUpdateDesktopLayout) {
      window.__algorithomusUpdateDesktopLayout();
    }
    return;
  }
  window.__algorithomusGooglebookDesktopInstalled = true;

  var styleId = "algorithomus-googlebook-desktop-layout";
  var style = document.getElementById(styleId);
  if (!style) {
    style = document.createElement("style");
    style.id = styleId;
    style.textContent = [
      "html,body{width:100%!important;height:100%!important;min-height:100%!important;overflow:hidden!important;margin:0!important}",
      ".stage{position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;height:100dvh!important;min-height:100vh!important;min-height:100dvh!important;margin:0!important;padding:24px!important;display:flex!important;align-items:center!important;justify-content:center!important;overflow:hidden!important;box-sizing:border-box!important}",
      ".device{transform-origin:center center!important;rotate:0deg!important;flex:none!important}",
      "button,a,[role=button],[data-action],[data-app],.app-icon,.home__app,.dock__item{cursor:pointer}",
      ".device__key{-webkit-tap-highlight-color:transparent!important;user-select:none!important;pointer-events:auto!important}",
      ".device__key::before{content:'';position:absolute;top:-5px;bottom:-5px;left:-20px;width:42px;border-radius:12px;background:transparent;pointer-events:auto}",
      ".device__key--power::before{left:auto;right:-20px}"
    ].join(" ");
    (document.head || document.documentElement).appendChild(style);
  }

  function updateDeviceScale() {
    var device = document.getElementById("device");
    if (!device) return;
    var viewport = window.visualViewport;
    var width = Math.max(1, (viewport ? viewport.width : document.documentElement.clientWidth) - 48);
    var height = Math.max(1, (viewport ? viewport.height : document.documentElement.clientHeight) - 48);
    var naturalWidth = device.offsetWidth || 336;
    var naturalHeight = device.offsetHeight || 656;
    var scale = Math.min(2.2, width / naturalWidth, height / naturalHeight);
    if (!Number.isFinite(scale) || scale <= 0) scale = 1;
    document.documentElement.style.setProperty("--device-scale", String(scale));
  }
  window.__algorithomusUpdateDesktopLayout = updateDeviceScale;

  var scheduleLayout = function () { window.requestAnimationFrame(updateDeviceScale); };
  window.addEventListener("DOMContentLoaded", scheduleLayout, { once: true });
  window.addEventListener("load", scheduleLayout, { passive: true });
  window.addEventListener("resize", scheduleLayout, { passive: true });
  if (window.visualViewport) {
    window.visualViewport.addEventListener("resize", scheduleLayout, { passive: true });
  }
  if (window.ResizeObserver) {
    new ResizeObserver(scheduleLayout).observe(document.documentElement);
  }
  scheduleLayout();

  var hoveredAction = null;
  var actionSelector = [
    "button:not([disabled])", "a[href]", '[role="button"]',
    "[data-action]", "[data-app]", ".app-icon", ".home__app",
    ".dock__item", '[tabindex]:not([tabindex="-1"])'
  ].join(",");

  function isVisible(element) {
    if (!element || !document.documentElement.contains(element)) return false;
    var computed = window.getComputedStyle(element);
    return computed.display !== "none" && computed.visibility !== "hidden" &&
      Number(computed.opacity) !== 0 &&
      !!(element.getClientRects && element.getClientRects().length);
  }

  function isTextEntry(target) {
    if (!target || !target.tagName) return false;
    var tag = target.tagName.toLowerCase();
    return tag === "input" || tag === "textarea" || tag === "select" ||
      target.isContentEditable || target.getAttribute("role") === "textbox";
  }

  function clickAction(selector) {
    var target = document.querySelector(selector);
    if (!isVisible(target)) return false;
    target.click();
    return true;
  }

  function closestAction(element) {
    if (!element || element.nodeType !== 1 || !element.closest) return null;
    var candidate = element.closest(actionSelector);
    return candidate && isVisible(candidate) ? candidate : null;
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
    return null;
  }

  function clickKeyboardTarget(event) {
    if (isTextEntry(event.target) || isTextEntry(document.activeElement)) return false;
    var warning = document.getElementById("intro-warn-btn");
    var target = isVisible(warning) ? warning : null;
    if (!target) target = hoveredAction && isVisible(hoveredAction) ? hoveredAction : null;
    if (!target) target = closestAction(document.activeElement);
    if (!target) target = findDialogAction();
    if (!target) return false;
    event.preventDefault();
    event.stopImmediatePropagation();
    target.click();
    return true;
  }

  function isLockCodePanelOpen() {
    var panel = document.getElementById("lockCode");
    if (!panel) return false;
    var computed = window.getComputedStyle(panel);
    if (computed.display === "none" || computed.visibility === "hidden" ||
        Number(computed.opacity) < 0.05) return false;
    var rect = panel.getBoundingClientRect();
    return rect.width > 0 && rect.height > 0;
  }

  function dispatchSwipe(element, startX, startY, endY) {
    if (!element) return;
    try {
      element.dispatchEvent(new PointerEvent("pointerdown", {
        pointerId: 77, pointerType: "touch", isPrimary: true,
        clientX: startX, clientY: startY, bubbles: true, cancelable: true
      }));
      for (var i = 1; i <= 5; i++) {
        element.dispatchEvent(new PointerEvent("pointermove", {
          pointerId: 77, pointerType: "touch", isPrimary: true,
          clientX: startX, clientY: startY + (endY - startY) * i / 5,
          bubbles: true, cancelable: true
        }));
      }
      element.dispatchEvent(new PointerEvent("pointerup", {
        pointerId: 77, pointerType: "touch", isPrimary: true,
        clientX: startX, clientY: endY, bubbles: true, cancelable: true
      }));
    } catch (_) {}
  }

  function toggleLockPasscode() {
    var lock = document.getElementById("lock");
    if (!lock || !lock.classList.contains("is-locked")) return false;
    if (isLockCodePanelOpen()) {
      var rect = lock.getBoundingClientRect();
      dispatchSwipe(lock, rect.left + rect.width / 2,
        rect.top + rect.height * 0.28, rect.top + rect.height * 0.88);
      return true;
    }
    return clickAction('#lock .lock__handle[data-action="lock-passcode"]') ||
      clickAction('[data-action="lock-passcode"]');
  }

  window.__algorithomusHandleVolumeKey = function (direction) {
    var selector = direction === "up" ? '[data-action="volume-up"]' : '[data-action="volume-down"]';
    return clickAction(selector);
  };

  document.addEventListener("pointermove", function (event) {
    hoveredAction = closestAction(document.elementFromPoint(event.clientX, event.clientY));
  }, true);
  document.addEventListener("pointerleave", function () { hoveredAction = null; }, true);

  window.addEventListener("keydown", function (event) {
    if (event.defaultPrevented || event.repeat) return;
    if (isTextEntry(event.target) || isTextEntry(document.activeElement)) return;

    if (event.key === "AudioVolumeUp" || event.key === "VolumeUp" ||
        event.code === "AudioVolumeUp" || event.key === "NumpadAdd" || event.key === "+") {
      if (window.__algorithomusHandleVolumeKey("up")) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }
    if (event.key === "AudioVolumeDown" || event.key === "VolumeDown" ||
        event.code === "AudioVolumeDown" || event.key === "NumpadSubtract" || event.key === "-") {
      if (window.__algorithomusHandleVolumeKey("down")) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
      return;
    }

    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    var phone = window.Celular;
    if (!phone) return;

    if (event.key === "Enter" || event.key === " ") {
      clickKeyboardTarget(event);
      return;
    }

    if (event.key === "Backspace" || event.key === "BrowserBack" || event.key === "Escape") {
      if (clickAction('[data-action="back"]')) {
        event.preventDefault();
        event.stopImmediatePropagation();
      }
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

    if (event.key === "ArrowUp" &&
        !(phone.nav && phone.nav.current && phone.nav.current()) &&
        toggleLockPasscode()) {
      event.preventDefault();
      event.stopImmediatePropagation();
      return;
    }

    if (!phone.nav || !phone.home || !phone.notifications) return;
    if (phone.nav.current && phone.nav.current()) return;
    if (phone.lock && phone.lock.isLocked && phone.lock.isLocked()) return;
    if (phone.device && phone.device.isUnavailable && phone.device.isUnavailable()) return;

    var screen = document.getElementById("screen");
    if (screen && screen.classList.contains("is-recents")) return;
    var notificationsOpen = !!(phone.notifications.isOpen && phone.notifications.isOpen());

    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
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
      phone.notifications.shade(!notificationsOpen);
      return;
    }

    if (event.key.toLowerCase() === "p" &&
        !(phone.nav && phone.nav.current && phone.nav.current()) &&
        clickAction('[data-action="power"]')) {
      event.preventDefault();
      event.stopImmediatePropagation();
    }
  }, true);
})();