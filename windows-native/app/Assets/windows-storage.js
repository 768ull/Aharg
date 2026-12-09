(function () {
  "use strict";
  var expectedOrigin = __ALG_ORIGIN_LITERAL__;
  if (location.origin !== expectedOrigin) return;

  var initialStorage = {};
  try {
    initialStorage = JSON.parse(__ALG_STORAGE_LITERAL__) || {};
  } catch (_) {
    initialStorage = {};
  }

  // Restore before the phone and its applications initialize.
  if (window === window.top) {
    try {
      Object.keys(initialStorage).forEach(function (key) {
        if (typeof initialStorage[key] === "string") {
          localStorage.setItem(key, initialStorage[key]);
        }
      });
    } catch (_) {}
  }

  var StoragePrototype = window.Storage && window.Storage.prototype;
  var saveTimer = 0;
  var dirty = false;

  function collectStorage() {
    var values = {};
    try {
      for (var i = 0; i < localStorage.length; i++) {
        var key = localStorage.key(i);
        if (key !== null) values[key] = localStorage.getItem(key);
      }
    } catch (_) {}
    return values;
  }

  function persistNow(force) {
    if (!force && !dirty) return;
    dirty = false;
    try {
      if (!window.chrome || !window.chrome.webview) return;
      window.chrome.webview.postMessage(
        "algorithomus:storage:" + JSON.stringify(collectStorage())
      );
    } catch (_) {}
  }

  function scheduleSave() {
    dirty = true;
    clearTimeout(saveTimer);
    saveTimer = setTimeout(function () { persistNow(false); }, 200);
  }

  // Intercept localStorage writes made by the phone and same-origin game frames.
  if (StoragePrototype && !StoragePrototype.__algorithomusPersistent) {
    try {
      var originalSetItem = StoragePrototype.setItem;
      var originalRemoveItem = StoragePrototype.removeItem;
      var originalClear = StoragePrototype.clear;

      StoragePrototype.setItem = function (key, value) {
        originalSetItem.call(this, key, value);
        if (this === window.localStorage) scheduleSave();
      };
      StoragePrototype.removeItem = function (key) {
        originalRemoveItem.call(this, key);
        if (this === window.localStorage) scheduleSave();
      };
      StoragePrototype.clear = function () {
        originalClear.call(this);
        if (this === window.localStorage) scheduleSave();
      };
      Object.defineProperty(StoragePrototype, "__algorithomusPersistent", {
        value: true,
        configurable: false
      });
    } catch (_) {}
  }

  window.addEventListener("storage", scheduleSave);
  window.addEventListener("pagehide", function () { persistNow(true); });
  window.addEventListener("beforeunload", function () { persistNow(true); });
  document.addEventListener("visibilitychange", function () {
    if (document.visibilityState === "hidden") persistNow(true);
  });

  if (window === window.top) {
    window.__algorithomusPersistNow = function () { persistNow(true); };
    window.setInterval(function () { persistNow(false); }, 3000);
    window.setTimeout(function () { persistNow(true); }, 700);
  }
})();