using System;
using HarmonyLib;
using UnityEngine;

namespace Godhome;

/// <summary>四种束缚（照前作神居的 BossSequenceController.ChallengeBindings：骨钉、外壳、护符、灵魂）。</summary>
[Flags]
internal enum Binding
{
    None = 0,

    /// <summary>织针束缚（前作骨钉）：连战期间织针的升级等级压到上限（默认 2 级，伤害 13）。</summary>
    Needle = 1,

    /// <summary>面具束缚（前作外壳）：最多几格血。</summary>
    Mask = 2,

    /// <summary>工具束缚（前作护符）：所有工具（红、蓝、黄）都不算装备；丝技（白色）照前作护符束缚不管法术，照常能放。</summary>
    Tools = 4,

    /// <summary>灵丝束缚（前作灵魂）：丝上限压低。缚丝照常回血（0.10.8 起少回一格，0.12.0 改回去）。</summary>
    Silk = 8,

    All = Needle | Mask | Tools | Silk,
}

/// <summary>
/// [Godhome] 万神殿的束缚。在万神殿连战或手办屋雕像挑战期间生效（ModeController 开始时 Apply、结束或作废时 Clear）。
/// 面具、工具、灵丝不改存档数据，全部用补丁在读取的地方改结果（存档里的装备、上限都原样留着）。
/// 织针是例外（0.10.8，PR #2）：连战期间直接压低实时数据里的 nailUpgrades。存档不受影响：快照在 Apply 之前拍
/// （ModeController.StartPantheon / StartFight），战斗期间存档只写快照；Clear 时改回原来的等级。
///
/// - 织针：到 0.10.7 是补丁 PlayerData.nailDamage 的 getter（照前作 BossSequence：伤害封顶 13、不超过封顶的打八折）。
///   丝之歌里织针等级不只管 nailDamage：HealthManager.ApplyDamageScaling 按 nailUpgrades 给针击算敌人的受伤系数，
///   只改 nailDamage 的话这一层还是满级的。现在把 nailUpgrades 压到上限（PantheonCatalog.Bindings.NeedleMaxLevel），
///   伤害、受伤系数都由游戏按这个等级自己算。
///   每次拷回快照（SaveGuard.RestoreKeep）等级会变回原来的，拷回以后要马上 ReapplyNeedleLevel
///   （连战中途拷回快照的只有 ModeController.ContinueRun 一处；以后再加拷回的地方要一起加）。
///   前作留下的 GetNailDamage 动作看 BossSequenceController.BoundNail / BoundNailDamage，也一起补上（给的是当前等级的伤害）。
/// - 面具：PlayerData.CurrentMaxHealth 本来就是“BoundShell 时取 Min(maxHealth, BoundMaxHealth)”（前作的逻辑还在），
///   但 BoundShell / BoundMaxHealth 读的是前作的连战数据（丝之歌里没人设，BoundMaxHealth 直接读会空引用）。
///   补丁这两个：束缚时 BoundShell = true、BoundMaxHealth = 上限。HUD 面具上前作的 GGCheckBoundHeart 也看这两个。
/// - 工具：ToolItemManager.IsToolEquipped（两个重载，ToolItem.IsEquipped / IsEquippedHud 都走它）束缚时返回 false，
///   和游戏自己的 ToolsActiveStates.Disabled 一样的效果，但不会被场景里的 FSM 改回来。开关时发一次装备变化事件刷新缓存和 HUD。
///   丝技（ToolItemType.Skill，白色）不算：它和红色工具一样经 GetBoundAttackTool 放出来（HeroController.GetWillThrowTool / ThrowTool），
///   以前一并挡掉，套着工具束缚就放不了法术（0.10.6 实测清单第 8 条）。前作的护符束缚也不管法术。
/// - 灵丝：PlayerData.CurrentSilkMaxBasic（HUD 的丝轴按它画）和 CurrentSilkMax（回丝、缚丝判断用）都压到上限。
///   丝轴的长度只在 SilkSpool.DrawSpool 里按 CurrentSilkMaxBasic 画，游戏只在丝上限变的时候调它：套上、解开时自己调一次，
///   不然丝轴还是原来的长度，只填到 9，看不出上限（实测清单第 9 条）。
///   0.10.8（PR #2）起灵丝束缚还让缚丝少回一格血（普通 3 → 2，多重缚丝器 2 + 2 → 1 + 2，兽类、巫类纹章命中回血上限各少一格），
///   面具束缚 0.10.7 起是 5 格。0.12.0 照你的要求改回原来的：缚丝照常回血（普通 3 格），面具束缚 4 格；
///   0.12.1 面具束缚又定为 5 格（pantheons.json 的 maxMasks），回血不变。
/// </summary>
internal static class Bindings
{
    /// <summary>织针束缚压着等级的那份实时数据（没压着是 null）。只认这一份：读了别的档、换了 PlayerData 就不再碰。</summary>
    private static PlayerData? needleOwner;

    /// <summary>套织针束缚前的等级（Clear 时改回去）。</summary>
    private static int originalNeedleLevel;

    internal static Binding Active { get; private set; }

    /// <summary>织针束缚正压着现在这份实时数据的等级（前作的 BoundNail / BoundNailDamage 补丁看它）。</summary>
    internal static bool NeedleBound => needleOwner != null && ReferenceEquals(needleOwner, PlayerData.instance);

    internal static bool Has(Binding b) => (Active & b) != 0;

    /// <summary>开始挑战时（快照拍好以后）套上束缚；血和丝超出新上限的压下来。</summary>
    internal static void Apply(Binding b, PlayerData pd, string why)
    {
        RestoreNeedleLevel();
        Active = b & Binding.All;
        if (Has(Binding.Needle) && GodhomeSave.IsGodhome(pd))
        {
            needleOwner = pd;
            originalNeedleLevel = pd.nailUpgrades;
            ReapplyNeedleLevel(pd);
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 束缚 / bindings: {Describe(Active)}（{why}）");
        Refresh();
    }

    /// <summary>挑战结束、作废、回标题时解开。没套着就什么都不做。</summary>
    internal static void Clear(string why)
    {
        if (Active == Binding.None)
        {
            return;
        }
        Active = Binding.None;
        RestoreNeedleLevel();
        GodhomePlugin.Log.LogInfo($"[Godhome] 解开束缚 / bindings cleared（{why}）");
        Refresh();
    }

    internal static string Describe(Binding b)
    {
        if (b == Binding.None)
        {
            return "无 / none";
        }
        var parts = new System.Collections.Generic.List<string>();
        foreach (Binding x in new[] { Binding.Needle, Binding.Mask, Binding.Tools, Binding.Silk })
        {
            if ((b & x) != 0)
            {
                parts.Add(L.Get("BIND_" + x.ToString().ToUpperInvariant()));
            }
        }
        return string.Join("、", parts);
    }

    /// <summary>丝技（白色）：工具束缚不管它。</summary>
    internal static bool IsSkill(ToolItem? tool) => tool != null && tool.Type == ToolItemType.Skill;

    /// <summary>
    /// 织针等级压到上限（本来就不超过上限的不变）。Apply 时、每次拷回快照以后调：快照里是原来的等级，拷回来就变回去了。
    /// 只改套束缚时的那份实时数据。
    /// </summary>
    internal static void ReapplyNeedleLevel(PlayerData pd)
    {
        if (ReferenceEquals(pd, needleOwner))
        {
            pd.nailUpgrades = Math.Min(originalNeedleLevel, PantheonCatalog.Bindings.NeedleMaxLevel);
        }
    }

    /// <summary>织针等级改回套束缚前的（解开束缚、重新套之前）。没压着就什么都不做。</summary>
    private static void RestoreNeedleLevel()
    {
        if (needleOwner != null)
        {
            needleOwner.nailUpgrades = originalNeedleLevel;
            needleOwner = null;
        }
    }

    /// <summary>束缚变了：工具缓存、HUD 刷新；血、丝超出上限的压下来。</summary>
    private static void Refresh()
    {
        try
        {
            ToolItemManager.SendEquippedChangedEvent(force: true);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 刷新工具装备出错 / refreshing tool equips failed: {e.Message}");
        }
        try
        {
            PlayerData pd = PlayerData.instance;
            if (pd != null)
            {
                int maxHp = pd.CurrentMaxHealth;
                if (pd.health > maxHp)
                {
                    pd.health = maxHp;
                }
                int maxSilk = pd.CurrentSilkMax;
                if (pd.silk > maxSilk)
                {
                    pd.silk = maxSilk;
                }
            }
            HeroController hero = HeroController.SilentInstance;
            if (hero != null)
            {
                hero.RefreshSilk();
            }
            SilkSpool? spool = SilkSpool.Instance;
            if (spool != null)
            {
                spool.DrawSpool();
            }
            // HUD 的面具（前作的 GGCheckBoundHeart 在面具的 FSM 里）：前作套束缚时广播这个事件让它们重新检查。
            // 不广播 HUD IN（Boss 开场演出藏着 HUD 时会被叫出来）；血量的显示由调用方随后的回满血刷新。
            PlayMakerFSM.BroadcastEvent("CHARM EQUIP CHECK");
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 刷新血量、丝出错 / refreshing health/silk failed: {e.Message}");
        }
    }
}

/// <summary>前作的连战数据里“骨钉束缚开着”：织针束缚压着等级时为真（GetNailDamage 动作看它，再读 BoundNailDamage）。</summary>
[HarmonyPatch(typeof(BossSequenceController), nameof(BossSequenceController.BoundNail), MethodType.Getter)]
internal static class BindNeedleFlagPatch
{
    private static bool Prefix(ref bool __result)
    {
        if (Bindings.NeedleBound)
        {
            __result = true;
            return false;
        }
        return true;
    }
}

/// <summary>
/// GetNailDamage 动作取 Min(nailDamage, BoundNailDamage)：等级已经压低，nailDamage 就是束缚下的伤害，这里给同一个值
/// （原版 BoundNailDamage 读前作的连战数据，丝之歌里没人设，直接读会空引用）。
/// </summary>
[HarmonyPatch(typeof(BossSequenceController), nameof(BossSequenceController.BoundNailDamage), MethodType.Getter)]
internal static class BindNeedleValuePatch
{
    private static bool Prefix(ref int __result)
    {
        if (Bindings.NeedleBound)
        {
            __result = PlayerData.instance.nailDamage;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(BossSequenceController), nameof(BossSequenceController.BoundShell), MethodType.Getter)]
internal static class BindMaskFlagPatch
{
    private static bool Prefix(ref bool __result)
    {
        if (Bindings.Has(Binding.Mask))
        {
            __result = true;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(BossSequenceController), nameof(BossSequenceController.BoundMaxHealth), MethodType.Getter)]
internal static class BindMaskValuePatch
{
    private static bool Prefix(ref int __result)
    {
        if (Bindings.Has(Binding.Mask))
        {
            __result = PantheonCatalog.Bindings.MaxMasks;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.IsToolEquipped), new[] { typeof(ToolItem), typeof(ToolEquippedReadSource) })]
internal static class BindToolsPatch
{
    private static bool Prefix(ToolItem tool, ref bool __result)
    {
        if (Bindings.Has(Binding.Tools) && !Bindings.IsSkill(tool))
        {
            __result = false;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.IsToolEquipped), new[] { typeof(string) })]
internal static class BindToolsByNamePatch
{
    private static bool Prefix(string name, ref bool __result)
    {
        if (Bindings.Has(Binding.Tools) && !Bindings.IsSkill(ToolItemManager.GetToolByName(name)))
        {
            __result = false;
            return false;
        }
        return true;
    }
}

/// <summary>
/// 红色攻击工具不走 IsToolEquipped：扔工具（HeroController 的 GetBoundAttackTool(..., Active, out ...)）和 HUD 的工具图标
/// （ToolHudIcon，GetBoundAttackTool(..., Hud)）直接读纹章槽位和缓存（反编译 ToolItemManager.cs:768）。
/// 两个参数的重载也是调这个，所以补这一个就够了。用后缀：原方法照常跑（out 参数、缓存都更新），只把结果换成“没有”（Codex 审查 0.8.0）。
/// </summary>
[HarmonyPatch(typeof(ToolItemManager), nameof(ToolItemManager.GetBoundAttackTool),
    new[] { typeof(AttackToolBinding), typeof(ToolEquippedReadSource), typeof(AttackToolBinding) },
    new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
internal static class BindAttackToolPatch
{
    private static void Postfix(ref ToolItem __result)
    {
        if (Bindings.Has(Binding.Tools) && !Bindings.IsSkill(__result))
        {
            __result = null!;
        }
    }
}

[HarmonyPatch(typeof(PlayerData), nameof(PlayerData.CurrentSilkMaxBasic), MethodType.Getter)]
internal static class BindSilkBasicPatch
{
    private static void Postfix(ref int __result)
    {
        if (Bindings.Has(Binding.Silk))
        {
            __result = Mathf.Min(__result, PantheonCatalog.Bindings.MaxSilk);
        }
    }
}

[HarmonyPatch(typeof(PlayerData), nameof(PlayerData.CurrentSilkMax), MethodType.Getter)]
internal static class BindSilkPatch
{
    private static void Postfix(ref int __result)
    {
        if (Bindings.Has(Binding.Silk))
        {
            __result = Mathf.Min(__result, PantheonCatalog.Bindings.MaxSilk);
        }
    }
}
