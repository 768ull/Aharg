(function () {
  "use strict";
  if (window.__algorithomusGooglebookGamepadInstalled) return;
  window.__algorithomusGooglebookGamepadInstalled = true;

  var gamePattern = /(snake|cobrinha|tetris|tetri|jogo\s+da\s+cobrinha|blocos)/i;
  var pressedKeys = new Set();
  var keyCodes = {
    ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40,
    Enter: 13, Escape: 27, " ": 32, Shift: 16, PageUp: 33, PageDown: 34
  };

  function isGamePage() {
    var details = [window.location.href || "", document.title || ""];
    try {
      if (document.body) details.push((document.body.innerText || "").slice(0, 12000));
    } catch (_) {}
    try {
      if (window.frameElement) details.push(window.frameElement.src || "", window.frameElement.title || "");
    } catch (_) {}
    return gamePattern.test(details.join(" "));
  }

  function emitKey(key, down) {
    var code = key === " " ? "Space" : key;
    var number = keyCodes[key] || 0;
    var event = new KeyboardEvent(down ? "keydown" : "keyup", {
      key: key, code: code, bubbles: true, cancelable: true, repeat: false
    });
    try {
      Object.defineProperty(event, "keyCode", { get: function () { return number; } });
      Object.defineProperty(event, "which", { get: function () { return number; } });
    } catch (_) {}
    document.dispatchEvent(event);
    if (document.activeElement && document.activeElement !== document.body) {
      document.activeElement.dispatchEvent(new KeyboardEvent(down ? "keydown" : "keyup", {
        key: key, code: code, bubbles: true, cancelable: true
      }));
    }
  }

  function buttonPressed(button) {
    return !!(button && (button.pressed || button.value > 0.55));
  }

  function getPadKeys(pad, tetris) {
    var next = new Set();
    var axes = pad.axes || [];
    var buttons = pad.buttons || [];
    var x = axes.length > 0 ? axes[0] : 0;
    var y = axes.length > 1 ? axes[1] : 0;

    if (x < -0.55 || buttonPressed(buttons[14])) next.add("ArrowLeft");
    if (x > 0.55 || buttonPressed(buttons[15])) next.add("ArrowRight");
    if (y < -0.55 || buttonPressed(buttons[12])) next.add("ArrowUp");
    if (y > 0.55 || buttonPressed(buttons[13])) next.add("ArrowDown");
    if (buttonPressed(buttons[0])) next.add(tetris ? "ArrowUp" : " ");
    if (buttonPressed(buttons[1])) next.add(tetris ? " " : "Escape");
    if (buttonPressed(buttons[2])) next.add(tetris ? "ArrowDown" : "Enter");
    if (buttonPressed(buttons[3])) next.add("Shift");
    if (buttonPressed(buttons[4])) next.add("PageUp");
    if (buttonPressed(buttons[5])) next.add("PageDown");
    if (buttonPressed(buttons[6])) next.add(" ");
    if (buttonPressed(buttons[7])) next.add("Enter");
    if (buttonPressed(buttons[8])) next.add("Escape");
    if (buttonPressed(buttons[9])) next.add("Enter");
    return next;
  }

  function releaseAll() {
    pressedKeys.forEach(function (key) { emitKey(key, false); });
    pressedKeys.clear();
  }

  function pollGamepads() {
    if (isGamePage() && navigator.getGamepads) {
      var pads = navigator.getGamepads();
      var nextKeys = new Set();
      var tetris = /(tetris|tetri|blocos)/i.test(window.location.href + " " + document.title);
      for (var i = 0; i < pads.length; i++) {
        var pad = pads[i];
        if (!pad || !pad.connected) continue;
        getPadKeys(pad, tetris).forEach(function (key) { nextKeys.add(key); });
      }
      nextKeys.forEach(function (key) {
        if (!pressedKeys.has(key)) emitKey(key, true);
      });
      pressedKeys.forEach(function (key) {
        if (!nextKeys.has(key)) emitKey(key, false);
      });
      pressedKeys = nextKeys;
    } else if (pressedKeys.size) {
      releaseAll();
    }
    window.requestAnimationFrame(pollGamepads);
  }

  window.addEventListener("blur", releaseAll);
  window.addEventListener("gamepaddisconnected", releaseAll);
  window.requestAnimationFrame(pollGamepads);
})();