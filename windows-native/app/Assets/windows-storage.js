(function () {
  "use strict";
  var savedByOrigin = __ALG_STORAGE_LITERAL__;
  var origin = location.origin;
  var initialStorage = savedByOrigin && savedByOrigin[origin] ? savedByOrigin[origin] : {};

  // Restore the last native snapshot before the phone and its games initialize.
  if (window === window.top) {
    try {
      Object.keys(initialStorage).forEach(function (key) {
        if (typeof initialStorage[key] === "string") localStorage.setItem(key, initialStorage[key]);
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
      if (window !== window.top || !window.chrome || !window.chrome.webview) return;
      window.chrome.webview.postMessage(JSON.stringify({
        type: "algorithomus-storage",
        origin: location.origin,
        values: collectStorage()
      }));
    } catch (_) {}
  }

  function scheduleSave() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(persistNow, 250);
  }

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
      Object.defineProperty(StoragePrototype, "__algorithomusPersistent", { value: true });
    } catch (_) {}
  }

  window.addEventListener("storage", scheduleSave);
  window.addEventListener("pagehide", persistNow);
  window.addEventListener("beforeunload", persistNow);
  document.addEventListener("visibilitychange", function () {
    if (document.visibilityState === "hidden") persistNow();
  });

  if (window === window.top) {
    window.__algorithomusPersistNow = persistNow;
    window.setInterval(persistNow, 2000);
    window.setTimeout(persistNow, 500);
  }
})();