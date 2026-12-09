(function () {
  "use strict";
  var initialStorage = __ALG_STORAGE_LITERAL__;

  function restoreStorage() {
    if (window !== window.top || !initialStorage || typeof initialStorage !== "object") return;
    try {
      Object.keys(initialStorage).forEach(function (key) {
        var value = initialStorage[key];
        // Accept an older per-origin backup as well as the new shared snapshot.
        if (typeof value === "string") {
          localStorage.setItem(key, value);
        } else if (value && typeof value === "object") {
          Object.keys(value).forEach(function (nestedKey) {
            if (typeof value[nestedKey] === "string") {
              localStorage.setItem(nestedKey, value[nestedKey]);
            }
          });
        }
      });
    } catch (_) {}
  }

  restoreStorage();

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
      window.chrome.webview.postMessage(JSON.stringify({
        type: "algorithomus-storage",
        origin: location.origin,
        values: collectStorage()
      }));
    } catch (_) {}
  }

  function scheduleSave() {
    dirty = true;
    clearTimeout(saveTimer);
    saveTimer = setTimeout(function () { persistNow(false); }, 200);
  }

  // Save localStorage changes from the phone and its embedded same-origin apps.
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
    window.setInterval(function () { persistNow(false); }, 2500);
    window.setTimeout(function () { persistNow(true); }, 700);
  }
})();