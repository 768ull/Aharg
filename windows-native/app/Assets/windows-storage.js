(function () {
  "use strict";
  var initialStorage = __ALG_STORAGE_LITERAL__;

  function currentOriginStorage() {
    if (!initialStorage || typeof initialStorage !== "object") return {};
    if (initialStorage.origins && typeof initialStorage.origins === "object") {
      return initialStorage.origins[location.origin] || {};
    }
    // Compatibility with the old single-origin snapshot format.
    return initialStorage;
  }

  function restoreOne(storage, values) {
    if (!storage || !values || typeof values !== "object") return;
    try {
      Object.keys(values).forEach(function (key) {
        var value = values[key];
        if (typeof value === "string") {
          storage.setItem(key, value);
        } else if (value && typeof value === "object") {
          Object.keys(value).forEach(function (nestedKey) {
            if (typeof value[nestedKey] === "string") {
              storage.setItem(nestedKey, value[nestedKey]);
            }
          });
        }
      });
    } catch (_) {}
  }

  var isTopLevel = window === window.top;
  var shared = initialStorage && initialStorage.shared && typeof initialStorage.shared === "object"
    ? initialStorage.shared : {};
  var saved = currentOriginStorage();

  if (isTopLevel) {
    restoreOne(window.localStorage, shared.localStorage);
    restoreOne(window.sessionStorage, shared.sessionStorage);
  }
  if (saved && typeof saved === "object") {
    restoreOne(window.localStorage, saved.localStorage || saved);
    restoreOne(window.sessionStorage, saved.sessionStorage);
  }

  var StoragePrototype = window.Storage && window.Storage.prototype;
  var saveTimer = 0;
  var lastSnapshot = "";

  function collectOne(storage) {
    var values = {};
    try {
      for (var i = 0; i < storage.length; i++) {
        var key = storage.key(i);
        if (key !== null) values[key] = storage.getItem(key);
      }
    } catch (_) {}
    return values;
  }

  function collectStorage() {
    return {
      localStorage: collectOne(window.localStorage),
      sessionStorage: collectOne(window.sessionStorage)
    };
  }

  function persistNow(force) {
    try {
      var values = collectStorage();
      var serialized = JSON.stringify(values);
      if (serialized === lastSnapshot) return;
      if (serialized.length > 12000000) return;
      lastSnapshot = serialized;
      if (!window.chrome || !window.chrome.webview) return;
      window.chrome.webview.postMessage(JSON.stringify({
        type: "algorithomus-storage",
        origin: location.origin,
        topLevel: isTopLevel,
        values: values
      }));
    } catch (_) {}
  }

  function scheduleSave() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(function () { persistNow(false); }, 250);
  }

  if (StoragePrototype && !StoragePrototype.__algorithomusPersistent) {
    try {
      var originalSetItem = StoragePrototype.setItem;
      var originalRemoveItem = StoragePrototype.removeItem;
      var originalClear = StoragePrototype.clear;

      StoragePrototype.setItem = function (key, value) {
        originalSetItem.call(this, key, value);
        if (this === window.localStorage || this === window.sessionStorage) scheduleSave();
      };
      StoragePrototype.removeItem = function (key) {
        originalRemoveItem.call(this, key);
        if (this === window.localStorage || this === window.sessionStorage) scheduleSave();
      };
      StoragePrototype.clear = function () {
        originalClear.call(this);
        if (this === window.localStorage || this === window.sessionStorage) scheduleSave();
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

  window.__algorithomusPersistNow = function () { persistNow(true); };
  // Forced periodic snapshots also detect direct Storage property assignments.
  window.setInterval(function () { persistNow(true); }, 2000);
  window.setTimeout(function () { persistNow(true); }, 800);
})();