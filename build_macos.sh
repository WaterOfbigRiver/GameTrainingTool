#!/usr/bin/env bash
# ============================================================================
#  FPS_Training Tool —— Standalone macOS 构建脚本（在 Linux 主机上交叉出 macOS 包）
#  产物为 OSXUniversal 通用包（Intel + Apple Silicon），Mono 后端，未签名：
#  Gatekeeper 首次打开需右键 -> 打开（或在系统设置放行）；正式分发需在 Mac 上签名公证。
#
#  前置：
#    1) 先关闭 Unity 编辑器（batchmode 需独占 Library 锁）。
#    2) Unity Hub 需为本编辑器安装 "Mac Build Support (Mono)" 模块。
#    3) 构建 via BuildPipeline（-executeMethod），与 build_web.sh 同路；
#       CommandLineBuild.BuildMacOS 失败时 Exit(1)，脚本靠退出码 + error CS 双保险。
#
#  用法：bash build_macos.sh
# ============================================================================
set -e

UNITY_VERSION="2022.3.62f3"
UNITY="${UNITY:-$HOME/Unity/Hub/Editor/${UNITY_VERSION}/Editor/Unity}"
if [ ! -x "$UNITY" ]; then
  echo "错误：未找到 Unity 编辑器：$UNITY" >&2
  echo "请安装 Unity ${UNITY_VERSION}，或用 UNITY 环境变量指定编辑器路径后重试：" >&2
  echo "  UNITY=\"/path/to/Unity\" bash build_macos.sh" >&2
  exit 1
fi

PROJECT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OUT="$PROJECT/Build/macOS/FPS_Training.app"
LOG="$PROJECT/Build/build_macos.log"

mkdir -p "$PROJECT/Build"

# 防御：清理可能残留的 WebGL 专用 csc.rsp（桌面端自动引用 UnityWebRequest 模块，该文件会让构建失败）
# 连同自动生成的 .meta 一并删除，避免遗留孤儿 meta。
rm -f "$PROJECT/Assets/csc.rsp" "$PROJECT/Assets/csc.rsp.meta"

# ---- T1 版本注入：与 build_linux.sh / build_windows.sh 同源 ----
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
trap 'mv "$APPVER_BAK" "$APPVER"' EXIT
sed -i \
  -e "s|public const string GitHash = \"[^\"]*\";|public const string GitHash = \"${GIT_HASH}\";|" \
  -e "s|public const string BuildDate = \"[^\"]*\";|public const string BuildDate = \"${BUILD_DATE}\";|" \
  "$APPVER"
echo "[T1] 注入版本：v$(grep -o 'SemVer = "[^"]*"' "$APPVER" | cut -d'"' -f2)+${GIT_HASH} (${BUILD_DATE})"

# 清空平台输出目录：保证可执行与 Data 同批次（自检按 mtime 批次一致性判定）
rm -rf "$(dirname "$OUT")"

"$UNITY" -batchmode -quit \
  -projectPath "$PROJECT" \
  -executeMethod FPS_Training.Editor.CommandLineBuild.BuildMacOS \
  -outPath "$OUT" \
  -logFile "$LOG"

# 双保险：退出码（set -e 已兜）+ 编译错误点名（与既有脚本同口径）
if grep -q "error CS" "$LOG"; then
  echo "============================================"
  echo "构建失败：存在编译错误，详见 $LOG"
  grep "error CS" "$LOG" | head -30
  echo "============================================"
  exit 1
fi

# ---- 产物自检：防"可执行与 Data 不同批次 / 文件缺失"（与 build_linux.sh 同源）----
BIN="$(find "$OUT/Contents/MacOS" -maxdepth 1 -type f ! -name '*.meta' 2>/dev/null | head -1)"
DATA_DIR="$OUT/Contents/Resources/Data"   # macOS .app 布局：Data 在 Resources 下（区别于 Windows/Linux 的 <exe>_Data）
# 玩家侧版本优先取 UnityPlayer.dylib，取不到再试可执行文件本体
VER_EXE="$(strings -a "$OUT/Contents/Frameworks/UnityPlayer.dylib" 2>/dev/null | grep -oE '[0-9]{4}\.[0-9]+\.[0-9]+f[0-9]+' | head -1)"
[ -n "$VER_EXE" ] || VER_EXE="$(strings -a "$BIN" 2>/dev/null | grep -oE '[0-9]{4}\.[0-9]+\.[0-9]+f[0-9]+' | head -1)"
VER_DAT="$(strings -a "$DATA_DIR/globalgamemanagers" 2>/dev/null | grep -oE '[0-9]{4}\.[0-9]+\.[0-9]+f[0-9]+' | head -1)"
chk_fail=0
for f in "$OUT/Contents/Info.plist" \
         "$BIN" \
         "$DATA_DIR/globalgamemanagers" \
         "$DATA_DIR/Managed/UnityEngine.CoreModule.dll" \
         "$DATA_DIR/StreamingAssets/config"; do
  [ -s "$f" ] || { echo "[自检] 缺失或为空: $f"; chk_fail=1; }
done
if [ -z "$VER_EXE" ] || [ "$VER_EXE" != "$VER_DAT" ]; then
  echo "[自检] 版本串不一致：可执行=${VER_EXE:-未知} data=${VER_DAT:-未知}"; chk_fail=1
fi
BIN_T="$(stat -c %Y "$BIN" 2>/dev/null || echo 0)"
DAT_T="$(stat -c %Y "$DATA_DIR/globalgamemanagers" 2>/dev/null || echo 0)"
AGE=$(( BIN_T > DAT_T ? BIN_T - DAT_T : DAT_T - BIN_T ))
if [ "$AGE" -gt 300 ]; then
  echo "[自检] 可执行与 Data 批次相差 ${AGE}s（>300s）：多半残留了上一批产物"
  chk_fail=1
fi
if [ "$chk_fail" -ne 0 ]; then
  echo "============================================"
  echo "产物自检失败：请勿分发本包（rm -rf Build/macOS 后重出）"
  echo "============================================"
  exit 1
fi
echo "[自检] 通过：UnityPlayer/Data 版本均为 ${VER_EXE}，批次相差 ${AGE}s，必需文件齐备"

# ---- T2 产物归档：releases/v<版本>_<日期>_<hash>/，保留最近 2 个稳定包作回滚基线 ----
REL_DIR="$PROJECT/Build/releases/v${REL_VER}_${BUILD_DATE}_${GIT_HASH}_macos"
mkdir -p "$REL_DIR"
cat > "$REL_DIR/version.json" <<EOF
{ "version": "${REL_VER}", "gitHash": "${GIT_HASH}", "buildDate": "${BUILD_DATE}", "platform": "macos-universal-mono" }
EOF
cp -r "$PROJECT/Build/macOS/." "$REL_DIR/"
# 只保留最近 2 个版本组（四平台共用 releases 池，清组时四平台后缀一并处理）
CUR_BASE="v${REL_VER}_${BUILD_DATE}_${GIT_HASH}"
ls -1d "$PROJECT/Build/releases"/v*/ 2>/dev/null \
  | sed -E 's#.*/(v[0-9.]+_[0-9-]+_[0-9a-f]+)_[a-z0-9]+/#\1#' | sort -ru \
  | tail -n +3 | while read -r old; do
      [ "$old" != "$CUR_BASE" ] && rm -rf "$PROJECT/Build/releases/${old}"_linux "$PROJECT/Build/releases/${old}"_windows "$PROJECT/Build/releases/${old}"_webgl "$PROJECT/Build/releases/${old}"_macos
    done

echo "============================================"
echo "macOS 构建完成：v${REL_VER}+${GIT_HASH}（${BUILD_DATE}）"
echo "$OUT"
echo "（OSXUniversal 通用包；未签名——首次打开需右键 -> 打开放行，正式分发需 Mac 签名公证）"
echo "归档基线：$REL_DIR"
echo "构建日志： $LOG"
echo "============================================"
