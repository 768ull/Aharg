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

  // Restore once, in the top-level document, before the phone's own scripts
  // initialize. App and game frames share this origin's localStorage.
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

  function persistNow() {
    try {
      if (!window.chrome || !window.chrome.webview) return;
      window.chrome.webview.postMessage(JSON.stringify(collectStorage()));
    } catch (_) {}
  }

  function scheduleSave() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(persistNow, 200);
  }

  // Capture writes made by the top-level phone and by same-origin app frames.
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

  // The parent document also receives storage events emitted by same-origin
  // game/app frames, so every change is captured even if a frame uses its own realm.
  window.addEventListener("storage", scheduleSave);
  window.addEventListener("pagehide", persistNow);
  window.addEventListener("beforeunload", persistNow);
  document.addEventListener("visibilitychange", function () {
    if (document.visibilityState === "hidden") persistNow();
  });

  if (window === window.top) {
    window.__algorithomusPersistNow = persistNow;
    window.setInterval(persistNow, 1500);
    window.setTimeout(persistNow, 700);
  }
})();