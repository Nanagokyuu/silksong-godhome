using System.Collections.Generic;

namespace Godhome;

/// <summary>
/// [Godhome] 万神殿连战里工具的剩余次数和药液储备（0.10.8，PR #2）。
/// 到 0.10.7 每场都回到开殿时的数量；现在和血、丝一样跨场带着走，只在休息点补（RefillAtRest），要自己省着用。
///
/// 做法和 RunGear 一样：换场前（拷回快照之前）记下，拷回以后放回去（ModeController.ContinueRun）。
/// 记的是每个已解锁工具的剩余次数（AmountLeft）和整份药液数据（ToolLiquids）；解锁、任务标记都以快照为准，不带。
/// 连战结束回大厅时不放回：工具回到开殿前的数量（和战斗里别的改动一样）。
/// </summary>
internal sealed class RunToolSupply
{
    private readonly Dictionary<string, int> amounts = new();

    /// <summary>拿的是对象本身（和 RunGear.Take 一样：拷回快照时游戏数据里换成新对象，这个旧对象不会被改）。</summary>
    private readonly ToolItemLiquidsData liquids;

    /// <summary>记下现在（这一场打完时）每个已解锁工具的剩余次数和药液数据。要在拷回快照之前建。</summary>
    internal RunToolSupply(PlayerData pd)
    {
        liquids = pd.ToolLiquids;
        foreach (var entry in pd.Tools.Enumerate())
        {
            if (entry.Value.IsUnlocked)
            {
                // 忆境场景另记当前用量；这里取战后剩余次数，直接读序列化字段可能是入场前的值。
                amounts[entry.Key] = pd.GetToolData(entry.Key).AmountLeft;
            }
        }
    }

    /// <summary>拷回快照以后把记下的剩余次数、药液数据放回去，并通知工具栏刷新。</summary>
    internal void Restore(PlayerData pd)
    {
        // RestoreKeep 已还原物品栏，只把连战用量带回去，解锁和任务标记沿用快照。
        foreach (var entry in amounts)
        {
            var data = pd.GetToolData(entry.Key);
            if (data.IsUnlocked && data.AmountLeft != entry.Value)
            {
                data.AmountLeft = entry.Value;
                pd.SetToolData(entry.Key, data);
            }
        }
        pd.ToolLiquids = liquids;
        ToolItemManager.ReportAllBoundAttackToolsUpdated();
    }

    /// <summary>
    /// 休息点长椅的补给（备用长椅房间在到场时也补，见 ModeController.OnSceneEntered、PantheonRestBench）：
    /// 会自动补充的工具（ToolItem.IsAutoReplenished）补满到携带上限，药液类工具的补充次数用游戏自己的方法重置。
    /// 长椅补全部可补充的工具；泡温泉（spring）只补红工具，药液类不补：温泉不清蓝血，药液在温泉里补的话，
    /// 喝掉、再泡、再喝可以在休息点无限叠蓝血（审查）。药液只在长椅上补，长椅照规矩清蓝血。
    /// </summary>
    internal static void RefillAtRest(PlayerData pd, bool spring = false)
    {
        foreach (ToolItem tool in ToolItemManager.GetAllTools())
        {
            if (tool == null || !tool.IsUnlocked || (spring && (tool.Type != ToolItemType.Red || tool is ToolItemStatesLiquid)))
            {
                continue;
            }
            // 建筑师临场调制还会消耗药液桶。用游戏自己的补充方法一并重置额外用量。
            if (tool is ToolItemStatesLiquid liquid)
            {
                liquid.RefillRefills(false);
            }
            if (!tool.IsAutoReplenished())
            {
                continue;
            }
            var data = pd.GetToolData(tool.name);
            int capacity = ToolItemManager.GetToolStorageAmount(tool);
            if (data.AmountLeft < capacity)
            {
                data.AmountLeft = capacity;
                pd.SetToolData(tool.name, data);
            }
        }
        ToolItemManager.ReportAllBoundAttackToolsUpdated();
    }
}
