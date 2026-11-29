/**
 * W3（2026-10-21）：WebGL 成绩导出桥。
 *
 * 背景：WebGL 的 Application.persistentDataPath 是 IndexedDB 上的虚拟文件系统，
 * 写进去玩家在宿主 OS 里根本取不到文件，而 C# 侧 SaveToFile 依然返回 true —— UI 弹"已导出"
 * 却没有任何东西可下载，属于"假成功"。
 * 本桥用 Blob + <a download> 触发浏览器原生下载，把文件真正交到玩家手上。
 *
 * 说明：仅 WebGL 构建会被 Unity 链接；其它平台编译期由 C# 的 #if 分支屏蔽，不会调用到这里。
 */
mergeInto(LibraryManager.library, {
  WebDownload_SaveAs: function (fileNamePtr, contentPtr) {
    try {
      var fileName = UTF8ToString(fileNamePtr);
      var content = UTF8ToString(contentPtr);
      var mime = /\.json$/i.test(fileName) ? "application/json;charset=utf-8" : "text/plain;charset=utf-8";
      var blob = new Blob([content], { type: mime });
      var url = URL.createObjectURL(blob);
      var a = document.createElement("a");
      a.href = url;
      a.download = fileName;
      a.style.display = "none";
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      // 延迟回收：某些浏览器在 click 后立即 revoke 会导到下载被取消
      setTimeout(function () { URL.revokeObjectURL(url); }, 4000);
      return 1;
    } catch (e) {
      console.error("[WebDownload] 触发浏览器下载失败: " + (e && e.message ? e.message : e));
      return 0;
    }
  },
  WebLangPack_OpenFile: function () {
    var input = document.createElement("input");
    input.type = "file";
    input.accept = ".json,application/json";
    input.style.display = "none";
    var cleanup = function () {
      if (input.parentNode) input.parentNode.removeChild(input);
    };
    input.onchange = function () {
      var file = input.files && input.files[0];
      if (!file) { cleanup(); return; }
      var reader = new FileReader();
      reader.onload = function () {
        try {
          SendMessage("GameBootstrap", "OnBrowserLangPackLoaded", JSON.stringify({
            fileName: file.name,
            content: String(reader.result || "")
          }));
        } catch (e) {
          console.error("[WebDownload] 回传语言包失败: " + (e && e.message ? e.message : e));
        }
        cleanup();
      };
      reader.onerror = function () {
        try {
          SendMessage("GameBootstrap", "OnBrowserLangPackLoaded", JSON.stringify({
            fileName: file.name,
            error: "read failed"
          }));
        } catch (e) {
          console.error("[WebDownload] 回传语言包读取失败: " + (e && e.message ? e.message : e));
        }
        cleanup();
      };
      reader.readAsText(file);
    };
    document.body.appendChild(input);
    try {
        input.click();
        return 1;
      } catch (e) {
        cleanup();
        console.error("[WebDownload] 打开语言包文件选择器失败: " + (e && e.message ? e.message : e));
        return 0;
      }
  }
});
