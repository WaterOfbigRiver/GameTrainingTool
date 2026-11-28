#!/usr/bin/env bash
# ============================================================================
#  FPS_Training Tool —— WebGL 构建脚本（Linux 主机上出 Web 包）
#
#  前置：
#    1) 先关闭 Unity 编辑器（batchmode 需独占 Library 锁）。
#    2) Unity Hub 需为本编辑器安装 "WebGL Build Support" 模块：
#         unityhub -- --headless install-modules --version 2022.3.62f3 --module webgl
#       否则会报 "WebGL Build Support module is not installed"。
#    3) 本版本 Unity 的 CLI **没有** -buildWebGLPlayer / -buildPath 参数，Web 包只能走
#       BuildPipeline：本脚本调用 Assets/FPS_Training/Editor/CommandLineBuild.cs 的
#       FPS_Training.Editor.CommandLineBuild.BuildWebGL（失败时 exit 1）。
#    4) 切到 WebGL 平台会触发一次全量资源重导入 + 着色器编译，首次构建明显慢于桌面端。
#
#  用法：bash build_web.sh
#  产物：Build/WebGL/index.html（必须经 http(s) 打开；file:// 直开会被浏览器拦下）
#        本地预览：python3 -m http.server 8080 --directory Build/WebGL
# ============================================================================
set -e

UNITY_VERSION="2022.3.62f3"
UNITY="${UNITY:-$HOME/Unity/Hub/Editor/${UNITY_VERSION}/Editor/Unity}"
if [ ! -x "$UNITY" ]; then
  echo "错误：未找到 Unity 编辑器：$UNITY" >&2
  echo "请安装 Unity ${UNITY_VERSION}，或用 UNITY 环境变量指定编辑器路径后重试：" >&2
  echo "  UNITY=\"/path/to/Unity\" bash build_web.sh" >&2
  exit 1
fi
UNITY="$(readlink -f "$UNITY")"

PROJECT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"   # 脚本所在目录即工程根
OUT="$PROJECT/Build/WebGL"
LOG="$PROJECT/Build/build_webgl.log"

mkdir -p "$PROJECT/Build"

# ---- T1 版本注入：构建前把 git 短哈希/当天日期写进 AppVersion.cs，构建后还原源文件 ----
GIT_HASH="$(git -C "$PROJECT" rev-parse --short=12 HEAD 2>/dev/null || true)"
if [[ ! "$GIT_HASH" =~ ^[0-9a-f]{7,40}$ ]]; then
  echo "错误：无法从 Git HEAD 取得有效短哈希，拒绝生成 unknown 版本。" >&2
  echo "请在 Git 克隆中运行正式构建；源码 ZIP 仅用于阅读，不作为发布构建依据。" >&2
  exit 1
fi
BUILD_DATE="$(date +%Y-%m-%d)"
REL_VER="$(grep -o 'SemVer = "[^"]*"' "$PROJECT/Assets/FPS_Training/Data/AppVersion.cs" | cut -d'"' -f2)"
APPVER="$PROJECT/Assets/FPS_Training/Data/AppVersion.cs"
APPVER_BAK="$(mktemp)"
cp "$APPVER" "$APPVER_BAK"
cleanup() {
  status=$?
  trap - EXIT
  if [ -f "$APPVER_BAK" ]; then
    if ! mv "$APPVER_BAK" "$APPVER"; then
      echo "错误：恢复 AppVersion.cs 失败，备份保留在 $APPVER_BAK" >&2
      status=1
    fi
  fi
  # 桌面构建不能残留 WebGL 专用模块引用。
  if ! rm -f "$PROJECT/Assets/csc.rsp" "$PROJECT/Assets/csc.rsp.meta"; then
    status=1
  fi
  exit "$status"
}
trap cleanup EXIT
sed -i \
  -e "s|public const string GitHash = \"[^\"]*\";|public const string GitHash = \"${GIT_HASH}\";|" \
  -e "s|public const string BuildDate = \"[^\"]*\";|public const string BuildDate = \"${BUILD_DATE}\";|" \
  "$APPVER"
echo "[T1] 注入版本：v$(grep -o 'SemVer = "[^"]*"' "$APPVER" | cut -d'"' -f2)+${GIT_HASH} (${BUILD_DATE})"

# ---- T0 WebGL 专用：注入 UnityWebRequest 模块引用（构建后由 cleanup 清理） ----
# 根因：WebGL 玩家包的自动引用模块集不含 UnityEngine.UnityWebRequestModule，且自定义 asmdef 的
# references 对该模块无效（rsp 不会被加入）。外部配置异步读取（WebGL/Android 必需）的 UnityWebRequest
# 实现放在默认 Assembly-CSharp（见 Assets/FPS_Training/Platform/WebStreamingReader.cs），这里通过
# csc.rsp 给所有程序集追加该模块引用。注意：必须写完整路径（写程序集名会被 Unity 当成文件路径）。
UNITY_DIR="$(dirname "$UNITY")"
WEBGL_UWR="$UNITY_DIR/Data/PlaybackEngines/WebGLSupport/Managed/UnityEngine.UnityWebRequestModule.dll"
if [ ! -f "$WEBGL_UWR" ]; then
  echo "错误：未找到 $WEBGL_UWR" >&2
  echo "请确认 Unity ${UNITY_VERSION} 已安装 WebGL Build Support 模块。" >&2
  exit 1
fi
printf -- '-r:%s\n' "$WEBGL_UWR" > "$PROJECT/Assets/csc.rsp"
echo "[T0] 注入 csc.rsp -> UnityWebRequest 模块（WebGL 必需）"
rm -rf "$OUT"

"$UNITY" -batchmode -quit \
  -projectPath "$PROJECT" \
  -executeMethod FPS_Training.Editor.CommandLineBuild.BuildWebGL \
  -outPath "$OUT" \
  -logFile "$LOG"

# Unity batchmode 即便失败也 exit 0，脚本侧再兜一层
if grep -q "error CS" "$LOG"; then
  echo "============================================"
  echo "构建失败：存在编译错误，详见 $LOG"
  grep "error CS" "$LOG" | head -30
  echo "============================================"
  exit 1
fi

if grep -aq "构建失败" "$LOG" 2>/dev/null; then
  echo "============================================"
  echo "构建失败：BuildPipeline 未成功，详见 $LOG"
  grep -a "构建失败" "$LOG" | head -10
  echo "============================================"
  exit 1
fi

if [ ! -s "$LOG" ] || ! grep -aFq "[CommandLineBuild] 构建成功：$OUT" "$LOG"; then
  echo "错误：Unity 日志未确认本次构建成功，拒绝归档，详见 $LOG" >&2
  exit 1
fi

chk_fail=0
[ -s "$OUT/index.html" ] || { echo "[自检] 缺失或为空: $OUT/index.html"; chk_fail=1; }
for pattern in '*.loader.js' '*.wasm*' '*.data*'; do
  if [ -z "$(find "$OUT/Build" -maxdepth 1 -type f -name "$pattern" -size +0c -print -quit 2>/dev/null)" ]; then
    echo "[自检] 缺失或为空: $OUT/Build/$pattern"
    chk_fail=1
  fi
done
if [ "$chk_fail" -ne 0 ]; then
  echo "错误：WebGL 产物自检失败，拒绝归档。" >&2
  exit 1
fi
echo "[自检] 通过：index.html、loader、WASM 与 Data 产物齐备"

# ---- T2 产物归档：releases/v<版本>_<日期>_<hash>/，保留最近 2 个稳定包作回滚基线 ----
REL_DIR="$PROJECT/Build/releases/v${REL_VER}_${BUILD_DATE}_${GIT_HASH}_webgl"
mkdir -p "$REL_DIR"
cat > "$REL_DIR/version.json" <<EOF
{ "version": "${REL_VER}", "gitHash": "${GIT_HASH}", "buildDate": "${BUILD_DATE}", "platform": "webgl" }
EOF
cp -r "$PROJECT/Build/WebGL/." "$REL_DIR/"
# 只保留最近 2 个版本组（同 v<版本>_<日期>_<hash> 的三平台为一组；修复原"按目录数保留 2"
# 的缺陷：三端共用 releases 池时后出包的平台会清掉先归档的平台目录）
CUR_BASE="v${REL_VER}_${BUILD_DATE}_${GIT_HASH}"
ls -1d "$PROJECT/Build/releases"/v*/ 2>/dev/null \
  | sed -E 's#.*/(v[0-9.]+_[0-9-]+_[0-9a-f]+)_[a-z0-9]+/#\1#' | sort -ru \
  | tail -n +3 | while read -r old; do
      [ "$old" != "$CUR_BASE" ] && rm -rf "$PROJECT/Build/releases/${old}"_linux "$PROJECT/Build/releases/${old}"_windows "$PROJECT/Build/releases/${old}"_webgl "$PROJECT/Build/releases/${old}"_macos
    done

echo "============================================"
echo "WebGL 构建完成：v${REL_VER}+${GIT_HASH}（${BUILD_DATE}）"
echo "$OUT/index.html"
echo "本地预览：python3 -m http.server 8080 --directory \"$OUT\""
echo "归档基线：$REL_DIR"
echo "构建日志： $LOG"
echo "============================================"
