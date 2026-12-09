(function () {
  "use strict";
  var savedByOrigin = __ALG_STORAGE_LITERAL__;
  var origin = location.origin;
  var initialStorage = savedByOrigin && savedByOrigin[origin] ? savedByOrigin[origin] : {};

  if (window === window.top) {
    try {
      Object.keys(initialStorage).forEach(function (key) {
        if (typeof initialStorage[key] === "string") localStorage.setItem(key, initialStorage[key]);
      });
    } catch (_) {}
  }

  var prototype = window.Storage && window.Storage.prototype;
  var saveTimer = 0;
  var dirty = false;

  function snapshot() {
    var values = {};
    try {
      for (var i = 0; i < localStorage.length; i++) {
        var key = localStorage.key(i);
        if (key !== null) values[key] = localStorage.getItem(key);
      }
    } catch (_) {}
    return values;
  }

  function persist(force) {
    if (!force && !dirty) return;
    dirty = false;
    try {
      if (window !== window.top || !window.chrome || !window.chrome.webview) return;
      window.chrome.webview.postMessage(JSON.stringify({
        type: "algorithomus-storage",
        origin: origin,
        values: snapshot()
      }));
    } catch (_) {}
  }

  function schedule() {
    dirty = true;
    clearTimeout(saveTimer);
    saveTimer = setTimeout(function () { persist(false); }, 250);
  }

  if (prototype && !prototype.__algorithomusPersistent) {
    try {
      var setItem = prototype.setItem;
      var removeItem = prototype.removeItem;
      var clear = prototype.clear;
      prototype.setItem = function (key, value) {
        setItem.call(this, key, value);
        if (this === window.localStorage) schedule();
      };
      prototype.removeItem = function (key) {
        removeItem.call(this, key);
        if (this === window.localStorage) schedule();
      };
      prototype.clear = function () {
        clear.call(this);
        if (this === window.localStorage) schedule();
      };
      Object.defineProperty(prototype, "__algorithomusPersistent", { value: true });
    } catch (_) {}
  }

  window.addEventListener("storage", schedule);
  window.addEventListener("pagehide", function () { persist(true); });
  window.addEventListener("beforeunload", function () { persist(true); });
  document.addEventListener("visibilitychange", function () {
    if (document.visibilityState === "hidden") persist(true);
  });

  if (window === window.top) {
    window.__algorithomusPersistNow = function () { persist(true); };
    window.setInterval(function () { persist(false); }, 2000);
    window.setTimeout(function () { persist(true); }, 500);
  }
})();