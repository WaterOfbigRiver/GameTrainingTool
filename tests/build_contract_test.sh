#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SCRIPT="${1:-$ROOT/build_web.sh}"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

fail() {
  echo "FAIL: $*" >&2
  exit 1
}

python3 - "$ROOT/Assets/link.xml" <<'PY'
import sys
import xml.etree.ElementTree as ET

root = ET.parse(sys.argv[1]).getroot()
node = root.find("./assembly[@fullname='UnityEngine.PhysicsModule']/type[@fullname='UnityEngine.SphereCollider']")
assert node is not None and node.get("preserve") == "all", "缺少 SphereCollider 裁剪保护"
PY
echo "PASS: WebGL SphereCollider 裁剪保护"

python3 - "$ROOT/Assets/Plugins/FPS_Training_WebDownload.jslib" \
  "$ROOT/Assets/FPS_Training/UI/Views/SettingsPanelView.Language.cs" \
  "$ROOT/Assets/FPS_Training/Boot/GameBootstrap.cs" \
  "$ROOT/Assets/FPS_Training/Boot/TrainingLoopController.cs" \
  "$ROOT/Assets/Plugins/FPS_Training_WebFullscreen.jslib" \
  "$ROOT/Assets/FPS_Training/Features/Export/DataExportService.cs" <<'PY'
from pathlib import Path
import sys

js = Path(sys.argv[1]).read_text(encoding="utf-8")
settings = Path(sys.argv[2]).read_text(encoding="utf-8")
bootstrap = Path(sys.argv[3]).read_text(encoding="utf-8")
loop = Path(sys.argv[4]).read_text(encoding="utf-8")
fullscreen = Path(sys.argv[5]).read_text(encoding="utf-8")
export = Path(sys.argv[6]).read_text(encoding="utf-8")
assert "WebLangPack_OpenFile" in js and 'input.type = "file"' in js
assert 'input.accept = ".json,application/json"' in js
assert 'SendMessage("GameBootstrap", "OnBrowserLangPackLoaded"' in js
assert "WebDownload_SaveAs(fileName, Localization.ExportCurrentPack())" in settings
assert "WebLangPack_OpenFile() != 0" in settings
assert "OnBrowserLangPackLoaded" in bootstrap and "HandleBrowserLangPackResult" in settings
assert "WebFullscreen_InstallShortcut" in loop and "#if !UNITY_WEBGL" in loop
assert "stopImmediatePropagation" in fullscreen and "canvas.requestFullscreen()" in fullscreen
assert "return false;" in export and "不使用玩家无法取回的虚拟文件系统替代" in export
assert export.index("return false;", export.index("WebGL 浏览器下载未成功")) < export.index("Path.Combine")
PY
node - "$ROOT/Assets/Plugins/FPS_Training_WebDownload.jslib" <<'JS'
const fs = require("fs");
const vm = require("vm");
const source = fs.readFileSync(process.argv[2], "utf8");
let opened = false;
let message = null;
const input = {
  style: {},
  files: [{ name: "fr.json" }],
  click() { opened = true; }
};
const context = {
  LibraryManager: { library: {} },
  mergeInto(target, values) { Object.assign(target, values); },
  document: {
    createElement() { return input; },
    body: { appendChild() {} }
  },
  FileReader: class {
    readAsText() { this.result = "{}"; this.onload(); }
  },
  SendMessage(objectName, method, payload) { message = { objectName, method, payload }; },
  console,
  JSON,
  String
};
vm.runInNewContext(source, context);
const bridge = context.LibraryManager.library;
if (bridge.WebLangPack_OpenFile() !== 1 || !opened) throw new Error("文件选择器未在调用时打开");
input.onchange();
if (!message || message.objectName !== "GameBootstrap" || message.method !== "OnBrowserLangPackLoaded")
  throw new Error("语言包未回传 Unity");
if (JSON.parse(message.payload).fileName !== "fr.json") throw new Error("语言包文件名丢失");
JS
echo "PASS: WebGL 语言包上传/下载桥契约"

node - "$ROOT/Assets/Plugins/FPS_Training_WebFullscreen.jslib" <<'JS'
const fs = require("fs");
const vm = require("vm");
let handler = null;
let enterRequests = 0;
let exitRequests = 0;
const canvas = {
  requestFullscreen() {
    enterRequests++;
    document.fullscreenElement = canvas;
  }
};
const document = {
  fullscreenElement: null,
  exitFullscreen() {
    exitRequests++;
    document.fullscreenElement = null;
  },
  getElementById(id) { return id === "unity-canvas" ? canvas : null; }
};
const context = {
  LibraryManager: { library: {} },
  mergeInto(target, values) { Object.assign(target, values); },
  document,
  window: {
    addEventListener(type, callback, capture) {
      if (type === "keydown" && capture === true) handler = callback;
    }
  },
  console
};
vm.runInNewContext(fs.readFileSync(process.argv[2], "utf8"), context);
const bridge = context.LibraryManager.library;
bridge.WebFullscreen_InstallShortcut();
bridge.WebFullscreen_InstallShortcut();
if (typeof handler !== "function") throw new Error("全屏快捷键未安装");
let stopped = false;
const key = {
  key: "Enter", code: "Enter", altKey: true, repeat: false,
  preventDefault() {}, stopImmediatePropagation() { stopped = true; }
};
handler(key);
if (!stopped || enterRequests !== 1 || document.fullscreenElement !== canvas)
  throw new Error("Alt+Enter 未同步进入 Canvas 全屏");
handler(key);
if (exitRequests !== 1 || document.fullscreenElement !== null)
  throw new Error("Alt+Enter 未同步退出全屏");
JS
echo "PASS: WebGL Alt+Enter 同步全屏桥契约"

write_app_version() {
  mkdir -p "$1/Assets/FPS_Training/Data"
  cat > "$1/Assets/FPS_Training/Data/AppVersion.cs" <<'EOF'
public static class AppVersion
{
    public const string SemVer = "0.4.5";
    public const string BuildDate = "2026-11-23";
    public const string GitHash = "unknown";
}
EOF
}

make_project() {
  local project="$1" with_git="$2"
  mkdir -p "$project"
  cp "$SCRIPT" "$project/build_web.sh"
  write_app_version "$project"
  cp "$project/Assets/FPS_Training/Data/AppVersion.cs" "$project/AppVersion.expected"
  if [ "$with_git" = yes ]; then
    git -C "$project" init -q
    git -C "$project" add build_web.sh Assets/FPS_Training/Data/AppVersion.cs
    git -C "$project" -c user.name=ContractTest -c user.email=contract@example.invalid \
      commit -qm fixture
  fi
}

make_editor() {
  local editor="$1" mode="$2" with_module="${3:-yes}"
  mkdir -p "$editor"
  if [ "$with_module" = yes ]; then
    mkdir -p "$editor/Data/PlaybackEngines/WebGLSupport/Managed"
    : > "$editor/Data/PlaybackEngines/WebGLSupport/Managed/UnityEngine.UnityWebRequestModule.dll"
  fi
  cat > "$editor/Unity" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
project= log= out=
while [ "$#" -gt 0 ]; do
  case "$1" in
    -projectPath) project="$2"; shift 2 ;;
    -logFile) log="$2"; shift 2 ;;
    -outPath) out="$2"; shift 2 ;;
    *) shift ;;
  esac
done
grep -Eq 'public const string GitHash = "[0-9a-f]{7,40}";' "$project/Assets/FPS_Training/Data/AppVersion.cs"
grep -Eq 'public const string BuildDate = "[0-9]{4}-[0-9]{2}-[0-9]{2}";' "$project/Assets/FPS_Training/Data/AppVersion.cs"
test -s "$project/Assets/csc.rsp"
: > "$project/Assets/csc.rsp.meta"
case "$FAKE_UNITY_MODE" in
  success)
    mkdir -p "$out/Build"
    printf '<html></html>\n' > "$out/index.html"
    printf 'loader\n' > "$out/Build/ContractTest.loader.js"
    printf 'wasm\n' > "$out/Build/ContractTest.wasm"
    printf 'data\n' > "$out/Build/ContractTest.data"
    printf '[CommandLineBuild] 构建成功：%s（1.0 MB，耗时 1.0s）\n' "$out" > "$log"
    ;;
  nonzero)
    printf '[CommandLineBuild] 构建失败：Failed\n' > "$log"
    exit 7
    ;;
  false_success)
    printf '[CommandLineBuild] 构建失败：Failed\n' > "$log"
    ;;
  no_success_marker)
    printf 'Unity batchmode finished without a build result.\n' > "$log"
    ;;
esac
EOF
  chmod +x "$editor/Unity"
}

assert_clean() {
  local project="$1"
  cmp -s "$project/AppVersion.expected" "$project/Assets/FPS_Training/Data/AppVersion.cs" \
    || fail "AppVersion.cs 未恢复：$project"
  [ ! -e "$project/Assets/csc.rsp" ] || fail "csc.rsp 未清理：$project"
  [ ! -e "$project/Assets/csc.rsp.meta" ] || fail "csc.rsp.meta 未清理：$project"
}

run_script() {
  local project="$1" editor="$2" mode="$3" script="${4:-build_web.sh}"
  (cd "$project" && UNITY="$editor/Unity" FAKE_UNITY_MODE="$mode" bash "$script")
}

project="$TMP/success"
editor="$TMP/editor-success"
make_project "$project" yes
make_editor "$editor" success
run_script "$project" "$editor" success > "$TMP/success.out" 2>&1 \
  || fail "真实 Git 成功路径应通过：$(cat "$TMP/success.out")"
assert_clean "$project"
python3 - "$project/Build/releases" <<'PY'
import json
import pathlib
import sys
versions = list(pathlib.Path(sys.argv[1]).glob("*/version.json"))
assert len(versions) == 1, versions
record = json.loads(versions[0].read_text())
assert record["platform"] == "webgl", record
assert record["gitHash"] != "unknown", record
PY
echo "PASS: Git 成功路径注入、归档并恢复"

for mode in nonzero false_success no_success_marker; do
  project="$TMP/$mode"
  editor="$TMP/editor-$mode"
  make_project "$project" yes
  make_editor "$editor" "$mode"
  if [ "$mode" = no_success_marker ]; then
    mkdir -p "$project/Build/WebGL"
    printf 'stale\n' > "$project/Build/WebGL/index.html"
  fi
  if run_script "$project" "$editor" "$mode" > "$TMP/$mode.out" 2>&1; then
    fail "$mode 路径应失败：$(cat "$TMP/$mode.out")"
  fi
  assert_clean "$project"
  if [ "$mode" = no_success_marker ]; then
    [ ! -e "$project/Build/WebGL/index.html" ] || fail "失败路径保留了旧 WebGL 产物"
  fi
  echo "PASS: $mode 路径失败并恢复"
done

project="$TMP/missing-module"
editor="$TMP/editor-missing-module"
make_project "$project" yes
make_editor "$editor" unused no
if run_script "$project" "$editor" unused > "$TMP/missing-module.out" 2>&1; then
  fail "缺少 WebGL 模块时应失败"
fi
assert_clean "$project"
echo "PASS: 缺少 WebGL 模块时失败并恢复"

project="$TMP/not-git"
editor="$TMP/editor-not-git"
make_project "$project" no
make_editor "$editor" success
if run_script "$project" "$editor" success > "$TMP/not-git.out" 2>&1; then
  fail "非 Git 工作区不得生成 unknown 版本"
fi
assert_clean "$project"
echo "PASS: 非 Git 工作区在注入前失败"

for script in build_linux.sh build_windows.sh build_macos.sh; do
  project="$TMP/not-git-$script"
  editor="$TMP/editor-not-git-$script"
  make_project "$project" no
  cp "$ROOT/$script" "$project/$script"
  make_editor "$editor" success
  if run_script "$project" "$editor" success "$script" > "$TMP/not-git-$script.out" 2>&1; then
    fail "$script 在非 Git 工作区应失败"
  fi
  grep -Fq "无法从 Git HEAD" "$TMP/not-git-$script.out" || fail "$script 未给出 Git 哈希错误"
  assert_clean "$project"
  echo "PASS: $script 非 Git 工作区在注入前失败"
done

echo "Build contract tests passed."
