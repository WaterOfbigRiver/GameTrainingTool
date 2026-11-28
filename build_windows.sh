#!/usr/bin/env bash
# ============================================================================
#  FPS_Training Tool —— Standalone Windows 构建脚本（在 Linux 主机上交叉出 Win 包）
#  与 build_windows.bat（Windows 真机双击用）产出一致，本脚本供 Linux 侧无人值守构建使用。
#
#  前置：
#    1) 先关闭 Unity 编辑器（batchmode 需独占 Library 锁）。
#    2) Unity Hub 需为本编辑器安装 "Windows Build Support (Mono)" 模块：
#         unityhub -- --headless install-modules --version 2022.3.62f3 --module windows-mono
#       注意：Hub 在 Linux 上不提供 Windows IL2CPP 模块，本机出的是 **Mono 包**；
#       IL2CPP 包请改用 build_windows.bat 在 Windows 真机上出（该 .bat 顶部有说明）。
#    3) 新增/删除 .cs 后 Unity 增量编译图会过期（报 CS0246），必须先清编译产物再全量重编：
#         rm -rf Library/Bee Library/ScriptAssemblies Library/PlayerScriptAssemblies
#
#  用法：bash build_windows.sh
# ============================================================================
set -e

UNITY_VERSION="2022.3.62f3"
UNITY="${UNITY:-$HOME/Unity/Hub/Editor/${UNITY_VERSION}/Editor/Unity}"
if [ ! -x "$UNITY" ]; then
  echo "错误：未找到 Unity 编辑器：$UNITY" >&2
  echo "请安装 Unity ${UNITY_VERSION}，或用 UNITY 环境变量指定编辑器路径后重试：" >&2
  echo "  UNITY=\"/path/to/Unity\" bash build_windows.sh" >&2
  exit 1
fi

PROJECT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"   # 脚本所在目录即工程根
OUT="$PROJECT/Build/Windows/FPS_Training.exe"
LOG="$PROJECT/Build/build_windows.log"

mkdir -p "$PROJECT/Build"

# 防御：清理可能残留的 WebGL 专用 csc.rsp（桌面端自动引用 UnityWebRequest 模块，该文件会让构建失败）
# 连同自动生成的 .meta 一并删除，避免遗留孤儿 meta。
rm -f "$PROJECT/Assets/csc.rsp" "$PROJECT/Assets/csc.rsp.meta"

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
trap 'mv "$APPVER_BAK" "$APPVER"' EXIT
sed -i \
  -e "s|public const string GitHash = \"[^\"]*\";|public const string GitHash = \"${GIT_HASH}\";|" \
  -e "s|public const string BuildDate = \"[^\"]*\";|public const string BuildDate = \"${BUILD_DATE}\";|" \
  "$APPVER"
echo "[T1] 注入版本：v$(grep -o 'SemVer = "[^"]*"' "$APPVER" | cut -d'"' -f2)+${GIT_HASH} (${BUILD_DATE})"

# 清空平台输出目录（OUT 是可执行文件路径，须删其父目录）：
# Unity 对内容未变的文件会跳过重写保留旧 mtime，不清目录则 mtime 批次自检必误报
rm -rf "$(dirname "$OUT")"

"$UNITY" -batchmode -quit \
  -projectPath "$PROJECT" \
  -buildWindows64Player "$OUT" \
  -logFile "$LOG"

# Unity batchmode 即便失败也 exit 0（且会无条件走到脚本末尾），必须按 error CS 判定
if grep -q "error CS" "$LOG"; then
  echo "============================================"
  echo "构建失败：存在编译错误，详见 $LOG"
  grep "error CS" "$LOG" | head -30
  echo "============================================"
  exit 1
fi

# ---- 产物自检（2026-10-18 加）：防"exe 与 Data 不同批次 / 文件缺失" ----
# 背景：10-17 出过一包"exe 停在上一批(20:32)、Data 是这一批(22:22)"，构建日志却显示
# Exiting batchmode successfully；真机双击即 Failed to initialize player /
# Failed to load PlayerSettings (internal index #0)（数据文件损坏或版本不匹配）。
# 故在**归档前**做三项硬校验，任一不过即失败——不许把坏包归档成"回滚基线"。
DATA_DIR="${OUT%.exe}_Data"
VER_EXE="$(strings -a -e l "$OUT" 2>/dev/null | grep -oE '[0-9]{4}\.[0-9]+\.[0-9]+f[0-9]+' | head -1)"
VER_DAT="$(strings -a "$DATA_DIR/globalgamemanagers" 2>/dev/null | grep -oE '[0-9]{4}\.[0-9]+\.[0-9]+f[0-9]+' | head -1)"
chk_fail=0
for f in "$OUT" \
         "$PROJECT/Build/Windows/UnityPlayer.dll" \
         "$PROJECT/Build/Windows/UnityCrashHandler64.exe" \
         "$DATA_DIR/globalgamemanagers" \
         "$DATA_DIR/Managed/UnityEngine.CoreModule.dll" \
         "$DATA_DIR/StreamingAssets/config" \
         "$PROJECT/Build/Windows/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll"; do
  [ -s "$f" ] || { echo "[自检] 缺失或为空: $f"; chk_fail=1; }
done
if [ -z "$VER_EXE" ] || [ "$VER_EXE" != "$VER_DAT" ]; then
  echo "[自检] 版本串不一致：exe=${VER_EXE:-未知} data=${VER_DAT:-未知}"; chk_fail=1
fi
EXE_T="$(stat -c %Y "$OUT" 2>/dev/null || echo 0)"
DAT_T="$(stat -c %Y "$DATA_DIR/globalgamemanagers" 2>/dev/null || echo 0)"
AGE=$(( EXE_T > DAT_T ? EXE_T - DAT_T : DAT_T - EXE_T ))
if [ "$AGE" -gt 300 ]; then
  echo "[自检] exe 与 Data 批次相差 ${AGE}s（>300s）：多半残留了上一批的 exe，"
  echo "       真机会报 Failed to load PlayerSettings (internal index #0)"
  chk_fail=1
fi
if [ "$chk_fail" -ne 0 ]; then
  echo "============================================"
  echo "产物自检失败：请勿分发本包（rm -rf Build/Windows 后重出）"
  echo "============================================"
  exit 1
fi
echo "[自检] 通过：exe/Data/UnityPlayer.dll 版本均为 ${VER_EXE}，批次相差 ${AGE}s，必需文件齐备"

# ---- T2 产物归档：releases/v<版本>_<日期>_<hash>/，保留最近 2 个稳定包作回滚基线 ----
REL_DIR="$PROJECT/Build/releases/v${REL_VER}_${BUILD_DATE}_${GIT_HASH}_windows"
mkdir -p "$REL_DIR"
cat > "$REL_DIR/version.json" <<EOF
{ "version": "${REL_VER}", "gitHash": "${GIT_HASH}", "buildDate": "${BUILD_DATE}", "platform": "windows64-mono" }
EOF
cp -r "$PROJECT/Build/Windows/." "$REL_DIR/"
# 只保留最近 2 个版本组（同 v<版本>_<日期>_<hash> 的三平台为一组；修复原"按目录数保留 2"
# 的缺陷：三端共用 releases 池时后出包的平台会清掉先归档的平台目录）
CUR_BASE="v${REL_VER}_${BUILD_DATE}_${GIT_HASH}"
ls -1d "$PROJECT/Build/releases"/v*/ 2>/dev/null \
  | sed -E 's#.*/(v[0-9.]+_[0-9-]+_[0-9a-f]+)_[a-z0-9]+/#\1#' | sort -ru \
  | tail -n +3 | while read -r old; do
      [ "$old" != "$CUR_BASE" ] && rm -rf "$PROJECT/Build/releases/${old}"_linux "$PROJECT/Build/releases/${old}"_windows "$PROJECT/Build/releases/${old}"_webgl "$PROJECT/Build/releases/${old}"_macos
    done

echo "============================================"
echo "Windows 构建完成：v${REL_VER}+${GIT_HASH}（${BUILD_DATE}）"
echo "$OUT"
echo "（Mono 后端；IL2CPP 包请在 Windows 真机跑 build_windows.bat）"
echo "归档基线：$REL_DIR"
echo "构建日志： $LOG"
echo "============================================"
