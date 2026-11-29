// Fullscreen requests must run inside the key event; Unity's next-frame call can lose user activation.
mergeInto(LibraryManager.library, {
  WebFullscreen_InstallShortcut: function () {
    var canvas = document.getElementById("unity-canvas");
    if (!canvas || canvas._fpsFullscreenShortcutInstalled) return;
    canvas._fpsFullscreenShortcutInstalled = true;
    window.addEventListener("keydown", function (event) {
      if ((event.key !== "Enter" && event.code !== "Enter") || !event.altKey || event.repeat) return;
      event.preventDefault();
      event.stopImmediatePropagation();
      try {
        var request = document.fullscreenElement
          ? document.exitFullscreen()
          : canvas.requestFullscreen();
        if (request && request.catch) {
          request.catch(function (error) {
            console.error("[WebFullscreen] 切换全屏失败: " + (error && error.message ? error.message : error));
          });
        }
      } catch (error) {
        console.error("[WebFullscreen] 切换全屏失败: " + (error && error.message ? error.message : error));
      }
    }, true);
  }
});
