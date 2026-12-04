using HarmonyLib;

namespace Godhome;

/// <summary>
/// [Godhome] 难度档也管“特殊伤害”。
/// 前作的难度只在 HeroController.TakeDamage 里算（BossSceneController.BossLevel：1 伤害 ×2，2 改成 9999），本作原代码照搬了这一处。
/// 本作有些 Boss 招式不走 TakeDamage：FSM 直接调 TakeQuickDamage（失落的蕾丝抓住连砍、十字斩，魅影没格挡住的刺穿等）、
/// TakeChompDamage、TakeFrostDamage，还有伤害标记（ApplyTagDamage）。它们都进 DoSpecialDamage 直接扣血，原代码不看 BossLevel，
/// 所以重织、断丝下这些招还是只扣原来的血。这里照 TakeDamage 的同一条规则补上，位置也一样（在荆棘工具等加成之前）。
/// 只在有场地控制器时生效（IsBossScene；本作自己的场景里没有 BossSceneController，只有 Godhome 的战场、温泉建）。
/// </summary>
[HarmonyPatch(typeof(HeroController), "DoSpecialDamage")]
internal static class TierSpecialDamagePatch
{
    private static void Prefix(ref int damageAmount)
    {
        if (damageAmount <= 0 || !BossSceneController.IsBossScene)
        {
            return;
        }
        switch (BossSceneController.Instance.BossLevel)
        {
            case 1:
                damageAmount *= 2;
                break;
            case 2:
                damageAmount = 9999;
                break;
        }
    }
}
