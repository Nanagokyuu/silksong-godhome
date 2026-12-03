#!/usr/bin/env bash
# 织忆圣所 The Loom of Recollection {VERSION} — macOS 一键安装 / macOS one-click installer
#
# 在终端里运行：bash install.sh。卸载：bash install.sh --uninstall
# 做的事（只做这些）：
#   1. 找到《空洞骑士：丝之歌》的游戏文件夹（Steam 自动找；找不到会让你粘贴路径；也可以用 --game-dir 指定）。
#   2. 没装 BepInEx 5 的，从 Thunderstore 下载 BepInExPack_Silksong 装进游戏文件夹（只加 macOS 所需文件，不改游戏原文件）。
#   3. 缺前置插件 DataManager、I18N 的，从 Thunderstore 下载，放进 BepInEx/plugins。
#      本机装了《空洞骑士》（前作）的，再装 UnitySceneRepacker（含 libunityscenerepacker.dylib；不想要加 --no-repacker）。
#   4. 把这个压缩包里的 BepInEx/plugins/Godhome 复制进游戏（旧版本整个换掉），并清除新装文件的 macOS 隔离标记。
# 不碰存档，不改游戏原文件，不改配置文件。游戏开着时不装。
#
# 参数 / Options:
#   --game-dir <path>     游戏文件夹（里面有 Hollow Knight Silksong.app，或直接指到 .app）
#   --uninstall           卸载：只删 BepInEx/plugins/Godhome（前置插件和 BepInEx 留着）
#   --no-repacker         不装 UnitySceneRepacker
#   --no-download         不联网：缺什么就停下来告诉你
#   --package-dir <path>  前置插件的 zip 已经下好放在这里（文件名 作者-名字-版本.zip）
#   --yes, -y             不问，直接装（删除别处旧版 Godhome.dll 仍需手动确认）
#   --help, -h            显示帮助 / show help

set -euo pipefail

MOD_VERSION='{VERSION}'
APP_NAME='Hollow Knight Silksong.app'
PROC_NAME='Hollow Knight Silksong'
STEAM_FOLDER='Hollow Knight Silksong'

# 要装的前置（Thunderstore 上的作者、名字、版本；DLL 用来认出已经装了的）。
BEPINEX_NS='silksong_modding'
BEPINEX_NAME='BepInExPack_Silksong'
BEPINEX_VER='1.0.3'

DEP_NAMES=(
    'silksong_modding|DataManager|1.2.2|Silksong.DataManager.dll|'
    'silksong_modding|I18N|1.1.1|Silksong.I18N.dll|'
)
REPACKER_SPEC='jakobhellermann|UnitySceneRepacker|0.3.0|UnitySceneRepacker.Plugin.dll|libunityscenerepacker.dylib'

GAME_DIR_ARG=''
UNINSTALL=0
NO_REPACKER=0
NO_DOWNLOAD=0
PACKAGE_DIR=''
YES=0

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
WORK_DIR=''

cleanup() {
    if [ -n "$WORK_DIR" ] && [ -d "$WORK_DIR" ]; then
        rm -rf "$WORK_DIR"
    fi
}
trap cleanup EXIT

# 颜色（非终端时自动关闭）
if [ -t 1 ]; then
    C_RESET=$'\033[0m'
    C_CYAN=$'\033[36m'
    C_GREEN=$'\033[32m'
    C_YELLOW=$'\033[33m'
    C_RED=$'\033[31m'
    C_GRAY=$'\033[90m'
else
    C_RESET='' C_CYAN='' C_GREEN='' C_YELLOW='' C_RED='' C_GRAY=''
fi

say() {
    printf '%s\n' "$1"
    if [ "${2:-}" != "" ]; then
        printf '%s  %s%s\n' "$C_GRAY" "$2" "$C_RESET"
    fi
}
step() { printf '\n%s== %s%s\n' "$C_CYAN" "$1" "$C_RESET"; }
ok()   { printf '%s  [OK] %s%s\n' "$C_GREEN" "$1" "$C_RESET"; }
warn() { printf '%s  [!] %s%s\n' "$C_YELLOW" "$1" "$C_RESET"; }
fail() {
    printf '\n%s出错了 / failed: %s%s\n' "$C_RED" "$1" "$C_RESET" >&2
    if [ "${2:-}" != "" ]; then
        printf '%s  %s%s\n' "$C_RED" "$2" "$C_RESET" >&2
    fi
    printf '%s已经装好的部分不会造成问题；解决后重新运行就行。/ Fix the problem and run it again.%s\n' "$C_RED" "$C_RESET" >&2
    exit 1
}

ask() {
    if [ "$YES" -eq 1 ]; then
        return 0
    fi
    local ans=''
    read -r -p "$1 [Y/n]: " ans || true
    case "$ans" in
        [nN]*) return 1 ;;
        *) return 0 ;;
    esac
}

# 删别人的文件这种事要玩家亲口说“是”：--yes 时也不删，默认是“否”。
ask_to_delete() {
    if [ "$YES" -eq 1 ]; then
        return 1
    fi
    local ans=''
    read -r -p "$1 [y/N]: " ans || true
    case "$ans" in
        [yY]*) return 0 ;;
        *) return 1 ;;
    esac
}

usage() {
    cat <<EOF
织忆圣所 The Loom of Recollection ${MOD_VERSION} — macOS 安装脚本 / macOS installer

用法 / Usage:
  bash install.sh [选项 / options]

选项 / Options:
  --game-dir <path>     指定游戏目录（包含 ${APP_NAME}）/ game folder
  --uninstall           卸载模组（只删 BepInEx/plugins/Godhome）/ uninstall mod only
  --no-repacker         不装 UnitySceneRepacker / skip UnitySceneRepacker
  --no-download         离线模式，不联网下载 / do not download from Thunderstore
  --package-dir <path>  使用本地下载好的前置 zip 目录 / local package zip folder
  --yes, -y             自动确认安装 / non-interactive yes
  --help, -h            显示此帮助 / show this help
EOF
}

while [ $# -gt 0 ]; do
    case "$1" in
        --game-dir)
            [ $# -ge 2 ] || fail "--game-dir 需要提供路径" "--game-dir requires a path"
            GAME_DIR_ARG="$2"
            shift 2
            ;;
        --uninstall)
            UNINSTALL=1
            shift
            ;;
        --no-repacker)
            NO_REPACKER=1
            shift
            ;;
        --no-download)
            NO_DOWNLOAD=1
            shift
            ;;
        --package-dir)
            [ $# -ge 2 ] || fail "--package-dir 需要提供路径" "--package-dir requires a path"
            PACKAGE_DIR="$2"
            shift 2
            ;;
        --yes|-y)
            YES=1
            shift
            ;;
        --help|-h)
            usage
            exit 0
            ;;
        *)
            fail "不认识的参数：$1（用 --help 查看用法）" "unknown option: $1 (use --help)"
            ;;
    esac
done

# ───────────────────────────── 工具函数 ─────────────────────────────

trim_path() {
    local p="$1"
    # 去掉首尾空白、单双引号以及尾斜杠（保留根目录 /）
    p="$(printf '%s' "$p" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')"
    p="${p#\"}"
    p="${p%\"}"
    p="${p#\'}"
    p="${p%\'}"
    while [ "$p" != "/" ] && [ "${p%/}" != "$p" ]; do
        p="${p%/}"
    done
    printf '%s' "$p"
}

abs_dir() {
    (cd "$1" 2>/dev/null && pwd -P)
}

# 从 Thunderstore 的 manifest.json 提取字符串字段（去掉 UTF-8 BOM）。
json_field() {
    local file="$1"
    local key="$2"
    sed $'1s/^\xEF\xBB\xBF//' "$file" \
        | sed -nE 's/^[[:space:]]*"'"$key"'"[[:space:]]*:[[:space:]]*"([^"]*)".*/\1/p' \
        | head -n 1
}

# 比较语义版本 $1 >= $2（Major.Minor.Patch）
ver_ge() {
    local a="$1" b="$2"
    local a1 a2 a3 b1 b2 b3
    IFS='.' read -r a1 a2 a3 <<EOF
${a%%[-+]*}
EOF
    IFS='.' read -r b1 b2 b3 <<EOF
${b%%[-+]*}
EOF
    a1="${a1:-0}"; a2="${a2:-0}"; a3="${a3:-0}"
    b1="${b1:-0}"; b2="${b2:-0}"; b3="${b3:-0}"
    case "$a1$a2$a3$b1$b2$b3" in
        *[!0-9]*) return 1 ;;
    esac
    if [ "$a1" -ne "$b1" ]; then [ "$a1" -gt "$b1" ]; return $?; fi
    if [ "$a2" -ne "$b2" ]; then [ "$a2" -gt "$b2" ]; return $?; fi
    [ "$a3" -ge "$b3" ]
}

clear_quarantine() {
    local target="$1"
    if command -v xattr >/dev/null 2>&1 && [ -e "$target" ]; then
        xattr -dr com.apple.quarantine "$target" 2>/dev/null || true
    fi
}

# ───────────────────────────── 找游戏 ─────────────────────────────

is_game_dir() {
    local d="$1"
    [ -n "$d" ] && [ -d "$d/$APP_NAME" ]
}

normalize_game_dir() {
    local p
    p="$(trim_path "$1")"
    if [ -d "$p" ] && [ "$(basename "$p")" = "$APP_NAME" ]; then
        p="$(dirname "$p")"
    fi
    if is_game_dir "$p"; then
        abs_dir "$p"
        return 0
    fi
    return 1
}

get_steam_libraries() {
    local roots=()
    if [ -n "${HOME:-}" ]; then
        roots+=("$HOME/Library/Application Support/Steam")
    fi
    local seen='|'
    local r vdf line lib
    for r in "${roots[@]}"; do
        if [ -d "$r/steamapps" ]; then
            if [ "${seen#*|$r|}" = "$seen" ]; then
                seen="${seen}${r}|"
                printf '%s\n' "$r"
            fi
            vdf="$r/steamapps/libraryfolders.vdf"
            if [ -f "$vdf" ]; then
                while IFS= read -r lib; do
                    [ -n "$lib" ] || continue
                    if [ -d "$lib/steamapps" ] && [ "${seen#*|$lib|}" = "$seen" ]; then
                        seen="${seen}${lib}|"
                        printf '%s\n' "$lib"
                    fi
                done <<EOF
$(sed -nE 's/.*"path"[[:space:]]+"([^"]+)".*/\1/p' "$vdf" | sed 's/\\\\/\\/g')
EOF
            fi
        fi
    done
}

find_game() {
    local g=''
    if [ -n "$GAME_DIR_ARG" ]; then
        if g="$(normalize_game_dir "$GAME_DIR_ARG")"; then
            printf '%s' "$g"
            return 0
        fi
        fail "--game-dir 指的文件夹里没有 ${APP_NAME}：$GAME_DIR_ARG" "--game-dir does not contain ${APP_NAME}"
    fi
    # 压缩包直接解压在游戏文件夹里的情况。
    if g="$(normalize_game_dir "$SCRIPT_DIR")"; then
        printf '%s' "$g"
        return 0
    fi
    local lib
    while IFS= read -r lib; do
        [ -n "$lib" ] || continue
        if g="$(normalize_game_dir "$lib/steamapps/common/$STEAM_FOLDER")"; then
            printf '%s' "$g"
            return 0
        fi
    done <<EOF
$(get_steam_libraries)
EOF
    if g="$(normalize_game_dir "/Applications/$STEAM_FOLDER")"; then
        printf '%s' "$g"
        return 0
    fi
    if [ "$YES" -eq 1 ]; then
        fail "没找到游戏文件夹，请用 --game-dir 指定" "game folder not found; pass --game-dir"
    fi
    say "没自动找到游戏。请把游戏文件夹拖进终端或粘贴路径（Steam 里右键游戏 → 管理 → 浏览本地文件）：" \
        "Could not find the game. Drag the game folder here or paste its path (Steam: right click → Manage → Browse local files):" >&2
    local i input
    for i in 1 2 3; do
        # 不加 -r：终端拖入路径时空格会转义成 \ ，让 bash 自动还原转义。
        read -p "游戏文件夹 / game folder: " input || true
        if g="$(normalize_game_dir "$input")"; then
            printf '%s' "$g"
            return 0
        fi
        warn "这里没有 ${APP_NAME}，再试一次 / ${APP_NAME} not found there" >&2
    done
    fail "没有可用的游戏文件夹，什么都没改。" "No game folder, nothing changed."
}

has_hk1_data() {
    local d="$1"
    [ -n "$d" ] && [ -d "$d" ] || return 1
    if [ -f "$d/hollow_knight.app/Contents/Resources/Data/globalgamemanagers" ] \
        || [ -f "$d/hollow_knight_Data/globalgamemanagers" ]; then
        return 0
    fi
    local base
    base="$(basename "$d" | tr '[:upper:]' '[:lower:]')"
    if [ "$base" = "hollow_knight.app" ] && [ -f "$d/Contents/Resources/Data/globalgamemanagers" ]; then
        return 0
    fi
    return 1
}

find_hk1() {
    local game="$1"
    local common
    common="$(dirname "$game")"
    if has_hk1_data "$common/Hollow Knight"; then
        printf '%s' "$common/Hollow Knight"
        return 0
    fi
    local lib
    while IFS= read -r lib; do
        [ -n "$lib" ] || continue
        if has_hk1_data "$lib/steamapps/common/Hollow Knight"; then
            printf '%s' "$lib/steamapps/common/Hollow Knight"
            return 0
        fi
    done <<EOF
$(get_steam_libraries)
EOF
    local cand
    for cand in "/Applications/Hollow Knight" "/Applications/hollow_knight.app"; do
        if has_hk1_data "$cand"; then
            printf '%s' "$cand"
            return 0
        fi
    done
    return 1
}

# ───────────────────────────── 下载和解包 ─────────────────────────────

ensure_work_dir() {
    if [ -z "$WORK_DIR" ]; then
        WORK_DIR="$(mktemp -d "${TMPDIR:-/tmp}/godhome-install.XXXXXX")"
    fi
}

get_package_zip() {
    local ns="$1" name="$2" ver="$3"
    local file="${ns}-${name}-${ver}.zip"
    if [ -n "$PACKAGE_DIR" ]; then
        local local_zip="${PACKAGE_DIR%/}/${file}"
        if [ -f "$local_zip" ]; then
            ok "用本地的 / using local ${file}" >&2
            printf '%s' "$local_zip"
            return 0
        fi
    fi
    local url="https://thunderstore.io/package/download/${ns}/${name}/${ver}/"
    if [ "$NO_DOWNLOAD" -eq 1 ]; then
        fail "缺 ${file}（加了 --no-download，不联网）。去 ${url} 下载，放进 --package-dir 指的文件夹。" \
             "missing ${file} (--no-download)"
    fi
    ensure_work_dir
    local out="${WORK_DIR}/${file}"
    printf '  下载 / downloading %s\n' "$url" >&2
    local attempt
    for attempt in 1 2 3; do
        if curl -fsSL --connect-timeout 30 --max-time 600 -o "$out" "$url"; then
            printf '%s' "$out"
            return 0
        fi
        warn "第 ${attempt} 次下载失败 / download attempt ${attempt} failed" >&2
        sleep $((2 * attempt))
    done
    fail "下载失败：${url}。可以手动下载后用 --package-dir 指定文件夹。" "download failed"
}

expand_package() {
    local name="$1" ver="$2" zip="$3"
    ensure_work_dir
    local dir
    dir="$(mktemp -d "${WORK_DIR}/${name}.XXXXXX")"
    # 解压前先查路径穿越（Zip-Slip）。
    local entry
    while IFS= read -r entry; do
        [ -n "$entry" ] || continue
        case "$entry" in
            /*|*\\*|..|../*|*/..|*/../*)
                fail "压缩包里有不安全的路径：${entry}" "unsafe path in zip: ${entry}"
                ;;
        esac
    done <<EOF
$(unzip -Z1 "$zip")
EOF
    unzip -qo "$zip" -d "$dir"
    local mf="$dir/manifest.json"
    if [ ! -f "$mf" ]; then
        fail "${zip} 里没有 manifest.json，不像 Thunderstore 的包" "no manifest.json in the package"
    fi
    local got_name got_ver
    got_name="$(json_field "$mf" 'name')"
    got_ver="$(json_field "$mf" 'version_number')"
    if [ "$got_name" != "$name" ] || [ "$got_ver" != "$ver" ]; then
        fail "下载到的包不对：要 ${name} ${ver}，拿到 ${got_name} ${got_ver}" "unexpected package"
    fi
    printf '%s' "$dir"
}

# 把 $1 里的文件复制到 $2（保持子目录）。
# $3 = 1 时不覆盖已有文件，把跳过的相对路径写到 stdout。
# $4 = 以 | 分隔要跳过的顶层文件名（如 |winhttp.dll|libdoorstop.so|）。
copy_tree() {
    local src="$1" dst="$2" no_overwrite="${3:-0}" skip_names="${4:-}"
    local base
    base="$(abs_dir "$src")"
    local f rel target name
    while IFS= read -r -d '' f; do
        rel="${f#"$base"/}"
        name="$(basename "$rel")"
        if [ -n "$skip_names" ] && [ "${skip_names#*|$name|}" != "$skip_names" ]; then
            continue
        fi
        target="$dst/$rel"
        if [ "$no_overwrite" -eq 1 ] && [ -e "$target" ]; then
            printf '%s\n' "$rel"
            continue
        fi
        mkdir -p "$(dirname "$target")"
        cp -f "$f" "$target"
    done < <(find "$base" -type f -print0)
}

# ───────────────────────────── 已经装了什么 ─────────────────────────────

find_installed() {
    local plugins="$1" dll="$2"
    [ -d "$plugins" ] || return 0
    find "$plugins" -type f -name "$dll" 2>/dev/null | sort
}

get_installed_version() {
    local dll_path="$1"
    local mf
    mf="$(dirname "$dll_path")/manifest.json"
    if [ -f "$mf" ]; then
        json_field "$mf" 'version_number'
    fi
}

# ───────────────────────────── 安装 / 卸载 ─────────────────────────────

install_bepinex() {
    local game="$1"
    step 'BepInEx 5'
    local core="$game/BepInEx/core/BepInEx.dll"
    local core6="$game/BepInEx/core/BepInEx.Core.dll"
    local loader="$game/libdoorstop.dylib"
    local runner="$game/run_bepinex.sh"

    if [ -f "$core6" ] && [ ! -f "$core" ]; then
        fail "游戏里装的是 BepInEx 6，这个模组要 BepInEx 5。" "BepInEx 6 found; this mod requires BepInEx 5."
    fi
    if [ -f "$core" ] && [ -f "$loader" ] && [ -f "$runner" ]; then
        chmod +x "$runner" 2>/dev/null || true
        ok "已经装了 / already installed (BepInEx 5 + libdoorstop.dylib)"
        return 0
    fi

    local zip dir src
    zip="$(get_package_zip "$BEPINEX_NS" "$BEPINEX_NAME" "$BEPINEX_VER")"
    dir="$(expand_package "$BEPINEX_NAME" "$BEPINEX_VER" "$zip")"
    src="$(find "$dir" -type f -name 'run_bepinex.sh' | head -n 1)"
    if [ -n "$src" ]; then
        src="$(dirname "$src")"
    fi
    if [ -z "$src" ] || [ ! -d "$src/BepInEx" ] || [ ! -f "$src/libdoorstop.dylib" ]; then
        fail "BepInExPack 的结构和预想的不一样，没装。" "unexpected BepInExPack layout, nothing installed"
    fi

    # 只装 macOS 所需文件；跳过 Windows / Linux 的启动器。不覆盖已有文件。
    local skipped
    while IFS= read -r skipped; do
        [ -n "$skipped" ] || continue
        warn "已经有了，没覆盖 / kept existing: ${skipped}"
    done <<EOF
$(copy_tree "$src" "$game" 1 '|winhttp.dll|libdoorstop.so|')
EOF

    [ -f "$core" ] && [ -f "$loader" ] && [ -f "$runner" ] \
        || fail "BepInEx 没装上（缺少 BepInEx/core/BepInEx.dll、libdoorstop.dylib 或 run_bepinex.sh）。" "BepInEx install failed"

    chmod +x "$runner"
    clear_quarantine "$loader"
    clear_quarantine "$runner"
    clear_quarantine "$game/BepInEx"
    ok "装好了 / installed ${BEPINEX_NAME} ${BEPINEX_VER}（第一次启动游戏会慢一点 / the first launch takes longer）"
}

install_plugin() {
    local game="$1" spec="$2"
    local ns name ver dll native_lib
    IFS='|' read -r ns name ver dll native_lib <<EOF
$spec
EOF
    step "${name} ${ver}"
    local plugins="$game/BepInEx/plugins"
    local mine="$plugins/${ns}-${name}"

    local f v rel
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        v="$(get_installed_version "$f")"
        rel="${f#"$game"/}"
        if [ -n "$v" ] && ver_ge "$v" "$ver"; then
            # 如果需要原生 dylib（UnitySceneRepacker），同时确认它也在旁边。
            if [ -z "$native_lib" ] || [ -f "$(dirname "$f")/$native_lib" ]; then
                ok "已经装了 / already installed: ${rel} (${v})"
                return 0
            fi
            if [ "$(dirname "$f")" != "$mine" ]; then
                fail "${rel}（${v}）旁边缺少 macOS 原生库 ${native_lib}。请先删掉它所在的文件夹（或补放 ${native_lib}），再运行安装。" \
                     "${rel} (${v}) is missing the macOS native library ${native_lib}; remove that folder or add ${native_lib} first"
            fi
        elif [ "$(dirname "$f")" != "$mine" ]; then
            if [ -n "$v" ]; then
                fail "${rel} 是旧版本（${v}），要 ${ver}。请先删掉它所在的文件夹（或用模组管理器更新），再运行安装。" \
                     "${rel} is too old (${v}), need ${ver}; remove it first"
            else
                fail "${rel} 已存在但缺少 manifest.json，无法核对版本（需要 ${ver}）。请先删掉它所在的文件夹，再运行安装。" \
                     "${rel} has no manifest.json to verify version ${ver}; remove it first"
            fi
        fi
    done <<EOF
$(find_installed "$plugins" "$dll")
EOF

    local zip dir
    zip="$(get_package_zip "$ns" "$name" "$ver")"
    dir="$(expand_package "$name" "$ver" "$zip")"

    rm -rf "$mine"
    mkdir -p "$mine"

    local copied=0
    if [ -d "$dir/BepInEx/plugins" ]; then
        copy_tree "$dir/BepInEx/plugins" "$mine" 0 '' >/dev/null
        copied=1
    fi
    if [ -d "$dir/BepInEx/patchers" ]; then
        copy_tree "$dir/BepInEx/patchers" "$game/BepInEx/patchers/${ns}-${name}" 0 '' >/dev/null
        copied=1
    fi
    if [ -d "$dir/plugins" ]; then
        copy_tree "$dir/plugins" "$mine" 0 '' >/dev/null
        copied=1
    fi
    if [ -d "$dir/patchers" ]; then
        copy_tree "$dir/patchers" "$game/BepInEx/patchers/${ns}-${name}" 0 '' >/dev/null
        copied=1
    fi
    # 根目录的 *.dll 与 *.dylib 都要复制：DataManager 的 dll 在根目录，UnitySceneRepacker 的 libunityscenerepacker.dylib 也在根目录。
    local root_f
    for root_f in "$dir"/*.dll "$dir"/*.dylib; do
        if [ -f "$root_f" ]; then
            cp -f "$root_f" "$mine/"
            copied=1
        fi
    done
    [ "$copied" -eq 1 ] || fail "${name} 的包里没找到插件文件。" "no plugin files in the package"

    cp -f "$dir/manifest.json" "$mine/manifest.json"
    clear_quarantine "$mine"

    [ -n "$(find_installed "$plugins" "$dll")" ] \
        || fail "${name} 没装上（找不到 ${dll}）。" "install failed (${dll} missing)"
    if [ -n "$native_lib" ] && [ ! -f "$mine/$native_lib" ]; then
        fail "${name} 缺少 macOS 原生库 ${native_lib}。" "missing macOS native library ${native_lib}"
    fi
    ok "装好了 / installed: BepInEx/plugins/${ns}-${name}"
}

install_godhome() {
    local game="$1"
    step "织忆圣所 / The Loom of Recollection ${MOD_VERSION}"
    local src="$SCRIPT_DIR/BepInEx/plugins/Godhome"
    local plugins="$game/BepInEx/plugins"
    local dst="$plugins/Godhome"
    mkdir -p "$plugins"

    # 别的地方还有一份 Godhome.dll（以前手动装在别的文件夹、模组管理器装的）会和这份冲突。
    local o odir rel
    while IFS= read -r o; do
        [ -n "$o" ] || continue
        odir="$(dirname "$o")"
        if [ "$odir" = "$dst" ]; then
            continue
        fi
        rel="${odir#"$game"/}"
        warn "别处还有一份织忆圣所 / another copy: ${rel}"
        if ask_to_delete "  删掉这份旧的（${rel}）？两份同时在会冲突 / delete it?"; then
            rm -rf "$odir"
            ok "删掉了 / removed ${rel}"
        else
            warn "留着了；两份同时在会冲突，请自己删掉旧的那份 / kept; please remove the old copy yourself"
        fi
    done <<EOF
$(find_installed "$plugins" 'Godhome.dll')
EOF

    local src_abs dst_abs=''
    src_abs="$(abs_dir "$src")"
    if [ -d "$dst" ]; then
        dst_abs="$(abs_dir "$dst")"
    fi
    if [ -n "$dst_abs" ] && [ "$src_abs" = "$dst_abs" ]; then
        clear_quarantine "$dst"
        ok "已经在游戏文件夹里了 / already in place: BepInEx/plugins/Godhome"
        return 0
    fi

    rm -rf "$dst"
    mkdir -p "$dst"
    copy_tree "$src" "$dst" 0 '' >/dev/null
    clear_quarantine "$dst"

    local hash_src hash_dst
    hash_src="$(shasum -a 256 "$src/Godhome.dll" | awk '{print $1}')"
    hash_dst="$(shasum -a 256 "$dst/Godhome.dll" | awk '{print $1}')"
    if [ "$hash_src" != "$hash_dst" ]; then
        fail "Godhome.dll 复制以后不一样，安装失败。" "copy verification failed"
    fi
    ok "装好了 / installed: BepInEx/plugins/Godhome"
}

print_macos_launch_notes() {
    local game="$1"
    printf '\n'
    say "macOS 启动说明（非常重要）：" "macOS launch notes (important):"
    say "  1. 用 Steam 启动时，右键游戏 → 属性 → 通用 → 启动选项，填：" \
        "  1. In Steam: right click the game → Properties → General → Launch Options, set:"
    if [ "$(uname -m)" = "arm64" ] && ! file "$game/libdoorstop.dylib" 2>/dev/null | grep -q 'arm64'; then
        printf '     %sarch -x86_64 ./run_bepinex.sh %%command%%%s\n' "$C_CYAN" "$C_RESET"
        warn "检测到 Apple Silicon (arm64)，但当前 libdoorstop.dylib 仅支持 x86_64："
        say "     需要通过 Rosetta 2 运行（上面命令里的 arch -x86_64，或在 Finder 对 ${APP_NAME} 勾选“使用 Rosetta 打开”）。" \
            "     Apple Silicon detected with x86_64-only libdoorstop.dylib: run under Rosetta 2 (via 'arch -x86_64' above, or check 'Open using Rosetta' in Finder Get Info for ${APP_NAME})."
    else
        printf '     %s./run_bepinex.sh %%command%%%s\n' "$C_CYAN" "$C_RESET"
    fi
    say "  2. 也可以在游戏目录的终端里直接运行 ./run_bepinex.sh（Apple Silicon 加 arch -x86_64）。" \
        "  2. Or launch directly from Terminal in the game folder with ./run_bepinex.sh (prefix with 'arch -x86_64' on Apple Silicon)."
}

# ───────────────────────────── 主流程 ─────────────────────────────

if [ "$UNINSTALL" -eq 1 ]; then
    printf '%s织忆圣所 The Loom of Recollection %s — 卸载 / uninstall%s\n' "$C_CYAN" "$MOD_VERSION" "$C_RESET"
else
    printf '%s织忆圣所 The Loom of Recollection %s — macOS 一键安装 / macOS installer%s\n' "$C_CYAN" "$MOD_VERSION" "$C_RESET"
fi

if [ "$UNINSTALL" -eq 0 ] && [ ! -f "$SCRIPT_DIR/BepInEx/plugins/Godhome/Godhome.dll" ]; then
    fail "这个文件夹里没有 BepInEx/plugins/Godhome/Godhome.dll。请先把整个压缩包解压出来，再运行 install.sh。" \
         "BepInEx/plugins/Godhome/Godhome.dll is missing next to this script. Extract the whole zip first."
fi

GAME_DIR="$(find_game)"
say "游戏文件夹 / game folder: ${GAME_DIR}"

if pgrep -x "$PROC_NAME" >/dev/null 2>&1; then
    fail "游戏正开着，先关掉游戏再运行。" "The game is running. Close it first."
fi

if [ "$UNINSTALL" -eq 1 ]; then
    DST="$GAME_DIR/BepInEx/plugins/Godhome"
    if [ ! -d "$DST" ]; then
        say "没装织忆圣所，不用卸载。" "Not installed."
    elif ask "删掉 ${DST} ？存档不受影响 / delete it? saves are not touched"; then
        rm -rf "$DST"
        ok "卸载了 / uninstalled"
        say "前置插件（DataManager、I18N、UnitySceneRepacker）和 BepInEx 留着了，别的模组可能也在用；不要了可以删 BepInEx/plugins 里对应的文件夹。神居存档还在原来的槽里，不要了在游戏里删。" \
            "Dependencies and BepInEx were kept. The Godhome save stays in its slot; delete it in game if you like."
    else
        say "取消了，什么都没改。" "Cancelled, nothing changed."
    fi
    exit 0
fi

HK1_DIR=''
if [ "$NO_REPACKER" -eq 0 ]; then
    HK1_DIR="$(find_hk1 "$GAME_DIR" || true)"
fi

say "要装 / will install:"
printf '  - BepInEx 5（没装的话 / if missing）\n'
printf '  - DataManager 1.2.2、I18N 1.1.1（缺的话 / if missing）\n'
if [ -n "$HK1_DIR" ]; then
    printf '  - UnitySceneRepacker 0.3.0（找到前作 / Hollow Knight found: %s）\n' "$HK1_DIR"
fi
printf '  - 织忆圣所 / The Loom of Recollection %s\n' "$MOD_VERSION"
if [ "$NO_REPACKER" -eq 0 ] && [ -z "$HK1_DIR" ]; then
    say "  （没找到前作《空洞骑士》，不装 UnitySceneRepacker；圣所用丝之歌的素材。）" \
        "  (Hollow Knight not found: the sanctum uses Silksong assets.)"
fi

if ! ask "开始安装？/ install now?"; then
    say "取消了，什么都没改。" "Cancelled, nothing changed."
    exit 0
fi

# 在主进程里提前建立临时目录，让子 shell 继承 WORK_DIR，退出时 trap cleanup 才能彻底清理。
ensure_work_dir

install_bepinex "$GAME_DIR"
for spec in "${DEP_NAMES[@]}"; do
    install_plugin "$GAME_DIR" "$spec"
done
if [ -n "$HK1_DIR" ]; then
    install_plugin "$GAME_DIR" "$REPACKER_SPEC"
fi
install_godhome "$GAME_DIR"

printf '\n%s全部装好了。/ All done.%s\n' "$C_GREEN" "$C_RESET"
print_macos_launch_notes "$GAME_DIR"
printf '\n'
say "启动游戏 → 主菜单选一个空的存档槽 → “模式选择”里选「织忆圣所」。" \
    "Start the game → pick an empty save slot → choose \"The Loom of Recollection\"."
