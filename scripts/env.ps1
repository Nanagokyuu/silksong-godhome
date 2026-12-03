# [Godhome] 开发环境：在脚本开头 dot-source 这个文件（. scripts\env.ps1）。
# 下面是按 Steam 默认安装位置写的默认值。本机不一样的（游戏目录、存档目录、.NET / Python 的位置、镜像源），
# 写进同目录的 env.local.ps1（不进 git），它在这里最后被 dot-source，可以直接改 $Godhome 的项、往 PATH 里加东西。
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$__home = if ($env:USERPROFILE) { $env:USERPROFILE } else { $HOME }
$__sep = [IO.Path]::PathSeparator
$env:PATH = "$(Join-Path $__home '.dotnet/tools')$__sep$env:PATH"
$__defaultGame = if ($IsMacOS) {
  Join-Path $__home 'Library/Application Support/Steam/steamapps/common/Hollow Knight Silksong'
} elseif ($IsLinux) {
  Join-Path $__home '.local/share/Steam/steamapps/common/Hollow Knight Silksong'
} else {
  'C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong'
}
$__defaultSaves = if ($IsMacOS) {
  Join-Path $__home 'Library/Application Support/unity.Team-Cherry.Silksong'
} elseif ($IsLinux) {
  Join-Path $__home '.config/unity3d/Team Cherry/Hollow Knight Silksong'
} else {
  Join-Path $__home 'AppData\LocalLow\Team Cherry\Hollow Knight Silksong'
}
$Godhome = @{
  Root        = Split-Path -Parent $PSScriptRoot
  Game        = $(if ($env:SILKSONG_DIR) { $env:SILKSONG_DIR } else { $__defaultGame })
  Saves       = $__defaultSaves
  NuGetMirror = ''
  PyPIMirror  = ''
}
$__godhomeLocal = Join-Path $PSScriptRoot 'env.local.ps1'
if (Test-Path $__godhomeLocal) {
  . $__godhomeLocal
}
Remove-Variable __home, __sep, __defaultGame, __defaultSaves, __godhomeLocal
# 由游戏目录推出来的（env.local.ps1 改了 Game 也跟着变）。
if ($IsMacOS) {
  $Godhome.Managed = Join-Path $Godhome.Game 'Hollow Knight Silksong.app/Contents/Resources/Data/Managed'
  $Godhome.Bundles = Join-Path $Godhome.Game 'Hollow Knight Silksong.app/Contents/Resources/Data/StreamingAssets/aa/StandaloneOSX'
} elseif ($IsLinux) {
  $Godhome.Managed = Join-Path $Godhome.Game 'Hollow Knight Silksong_Data/Managed'
  $Godhome.Bundles = Join-Path $Godhome.Game 'Hollow Knight Silksong_Data/StreamingAssets/aa/StandaloneLinux64'
} else {
  $Godhome.Managed = Join-Path $Godhome.Game 'Hollow Knight Silksong_Data\Managed'
  $Godhome.Bundles = Join-Path $Godhome.Game 'Hollow Knight Silksong_Data\StreamingAssets\aa\StandaloneWindows64'
}
