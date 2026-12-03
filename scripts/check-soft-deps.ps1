# [Godhome] 构建后的检查：插件里的类型不能带 UnitySceneRepacker（软依赖：没装前作的玩家没有它）的类型。
# 编译器会把迭代器、lambda 里的变量变成生成类的字段。没装那个插件时，这些类加载不了，
# 游戏自己扫描全部类型（菜单样式 NestedFadeGroup、Json 转换器）就会出错，GameManager 初始化失败，标题菜单出不来。
# 0.10.9 及以前，没装前作的玩家都会碰上（Hk1Probe 的 lambda 里有 RepackedAssets）。
# 查的范围：字段、基类、接口、方法签名（返回值、参数），泛型参数也算在内。方法体里的局部变量不查：只在真的调用时才用到。
# 用 BepInEx 自带的 Mono.Cecil 只读元数据，不加载插件。
# 用法：powershell -File scripts\check-soft-deps.ps1 -Dll <Godhome.dll> [-Cecil <Mono.Cecil.dll>]
param(
    [Parameter(Mandatory = $true)][string]$Dll,
    [string]$Cecil = ''
)
$ErrorActionPreference = 'Stop'
if (-not $Cecil) {
    . (Join-Path $PSScriptRoot 'env.ps1')
    $Cecil = Join-Path $Godhome.Game 'BepInEx/core/Mono.Cecil.dll'
}
if (-not (Test-Path $Cecil)) { throw "[Godhome] 找不到 Mono.Cecil：$Cecil" }
Add-Type -Path $Cecil
$soft = '^UnitySceneRepacker'

function Test-SoftRef($t) {
    if ($null -eq $t) { return $false }
    if ($t -is [Mono.Cecil.GenericInstanceType]) {
        if (Test-SoftRef $t.ElementType) { return $true }
        foreach ($a in $t.GenericArguments) { if (Test-SoftRef $a) { return $true } }
        return $false
    }
    if ($t -is [Mono.Cecil.TypeSpecification]) { return Test-SoftRef $t.ElementType }
    if ($t -is [Mono.Cecil.GenericParameter]) { return $false }
    $scope = $t.Scope
    return ($scope -is [Mono.Cecil.AssemblyNameReference]) -and ($scope.Name -match $soft)
}

$mod = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path $Dll).Path)
try {
    $bad = New-Object System.Collections.Generic.List[string]
    foreach ($type in $mod.GetTypes()) {
        if (Test-SoftRef $type.BaseType) { $bad.Add("$($type.FullName) 基类 / base: $($type.BaseType.FullName)") }
        foreach ($i in $type.Interfaces) {
            if (Test-SoftRef $i.InterfaceType) { $bad.Add("$($type.FullName) 接口 / interface: $($i.InterfaceType.FullName)") }
        }
        foreach ($f in $type.Fields) {
            if (Test-SoftRef $f.FieldType) { $bad.Add("$($type.FullName) 字段 / field $($f.Name): $($f.FieldType.FullName)") }
        }
        foreach ($m in $type.Methods) {
            if (Test-SoftRef $m.ReturnType) { $bad.Add("$($type.FullName) 方法 / method $($m.Name) 返回 / returns: $($m.ReturnType.FullName)") }
            foreach ($p in $m.Parameters) {
                if (Test-SoftRef $p.ParameterType) { $bad.Add("$($type.FullName) 方法 / method $($m.Name) 参数 / parameter $($p.Name): $($p.ParameterType.FullName)") }
            }
        }
    }
    if ($bad.Count -gt 0) {
        $bad | ForEach-Object { "  $_" }
        throw "[Godhome] 有 $($bad.Count) 处带着 UnitySceneRepacker 的类型，没装前作的玩家标题菜单会出不来：改成 object，类型只放在 NoInlining 方法的方法体里（见 Hk1Assets、Hk1Probe）"
    }
    "软依赖检查通过 / soft dependency check passed: $($mod.Types.Count) 个顶层类型 / top-level types, 没有 UnitySceneRepacker 的类型 / no UnitySceneRepacker types"
}
finally {
    $mod.Dispose()
}
