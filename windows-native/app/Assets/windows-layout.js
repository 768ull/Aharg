(function () {
  if (window.__algorithomusWindowsLayoutInstalled) return;
  window.__algorithomusWindowsLayoutInstalled = true;

  function installLayout() {
    var styleId = "algorithomus-windows-desktop-layout";
    if (!document.getElementById(styleId)) {
      var style = document.createElement("style");
      style.id = styleId;
      style.textContent = [
        "html,body{width:100%!important;height:100%!important;min-height:100%!important;overflow:hidden!important;margin:0!important}",
        ".stage{position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;min-height:100vh!important;margin:0!important;padding:24px!important;display:flex!important;align-items:center!important;justify-content:center!important;overflow:hidden!important;box-sizing:border-box!important}",
        ".device{transform-origin:center center!important;rotate:0deg!important;flex:none!important}"
      ].join(" ");
      (document.head || document.documentElement).appendChild(style);
    }

    var device = document.getElementById("device");
    if (!device) return;

    var viewport = window.visualViewport;
    var availableWidth = Math.max(1, (viewport ? viewport.width : document.documentElement.clientWidth) - 48);
    var availableHeight = Math.max(1, (viewport ? viewport.height : document.documentElement.clientHeight) - 48);
    var naturalWidth = device.offsetWidth || 336;
    var naturalHeight = device.offsetHeight || 656;
    var scale = Math.min(2.2, availableWidth / naturalWidth, availableHeight / naturalHeight);

    if (!Number.isFinite(scale) || scale <= 0) scale = 1;
    document.documentElement.style.setProperty("--device-scale", String(scale));
  }

  var schedule = function () { window.requestAnimationFrame(installLayout); };
  window.addEventListener("DOMContentLoaded", schedule, { once: true });
  window.addEventListener("load", schedule, { passive: true });
  window.addEventListener("resize", schedule, { passive: true });
  if (window.visualViewport) {
    window.visualViewport.addEventListener("resize", schedule, { passive: true });
  }
  if (window.ResizeObserver) {
    new ResizeObserver(schedule).observe(document.documentElement);
  }
  schedule();
})();