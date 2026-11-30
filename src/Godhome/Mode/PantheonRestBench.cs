using HutongGames.PlayMaker;
using UnityEngine;

namespace Godhome;

/// <summary>
/// [Godhome] 万神殿休息点的长椅（0.10.8，PR #2）。休息点有两种：有前作时是温泉 GG_Spa 的前作长椅，没有时是本作的长椅房间
/// （PantheonCatalog.RestScene）。两种都只是歇脚：
/// - 不登记复活点、不存档（Set Respawn 关掉；本作长椅的 Save Game 状态里的 SaveGame 动作停用）。连战中的死亡、读档都回大厅。
/// - 坐稳（Bench Control 进 Resting）时补一次工具（RunToolSupply.RefillAtRest），清掉蛆水状态。
/// - 丝不在到场时回满（到 0.10.7 是到场回满）：带着上一场剩下的丝进来，坐着由风灵谣一格一格回。
///   本作长椅自己有 Eva Heal FSM；前作长椅没有，这里照它的节奏补（起效约 1.26 秒，之后每 0.26 秒一格，
///   要有 HasBoundCrestUpgrader；光效和音效见 SylphsongEffects；Eva Heal 的导出见 reference/fsm/Peak_07.txt）。
/// 血和工具在到场时就补（ModeController.OnSceneEntered），不坐也有。
/// </summary>
internal sealed class PantheonRestBench : MonoBehaviour
{
    private PlayMakerFSM bench = null!;

    /// <summary>只有前作的温泉长椅有：替它放风灵谣的光效、音效，并由这里加丝。本作长椅是 null（它自己的 Eva Heal 管）。</summary>
    private SylphsongEffects? effects;

    private bool seated;
    private float nextSilk;

    /// <summary>
    /// 把休息点的长椅改成只歇脚的（见类说明），挂上这个组件。三处调：场景刚加载（本作长椅房间，ModeController；温泉，Hk1Spa.Prepare）、
    /// FSM 醒来（FsmAwakePatch：模板 FSM 醒来时按模板重建，加载时改的会丢）。只认连战去休息点、在休息点这两个状态，重复调没关系。
    /// 本作的长椅房间也是普通存档里会坐的长椅：改的只是这次加载的实例，离开就没了。
    /// </summary>
    internal static void Configure(PlayMakerFSM pm)
    {
        var mode = ModeController.Instance;
        if (mode?.Run == null || mode.State is not (LoomState.ToRest or LoomState.Rest)
            || pm.FsmName != "Bench Control" || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance))
        {
            return;
        }
        string room = pm.gameObject.scene.name;
        bool spa = room == Hk1Lobby.Spa;
        if (!spa && room != PantheonCatalog.RestScene)
        {
            return;
        }
        // 前作长椅可能尚未启动 FSM，这时也要先关掉序列化的复活点开关。
        if (!spa && !pm.Fsm.Initialized)
        {
            return;
        }
        var respawn = pm.FsmVariables.FindFsmBool("Set Respawn");
        if (respawn != null)
        {
            respawn.Value = false;
        }
        if (!spa)
        {
            // 本作长椅自带 Eva Heal；保留原版的坐下效果，只禁用登记复活点和存档的动作。
            var save = pm.Fsm.GetState("Save Game");
            if (save != null)
            {
                foreach (FsmStateAction action in save.Actions)
                {
                    if (action is global::SaveGame)
                    {
                        action.Enabled = false;
                    }
                }
            }
        }
        if (pm.GetComponent<PantheonRestBench>() == null)
        {
            var rest = pm.gameObject.AddComponent<PantheonRestBench>();
            rest.bench = pm;
            if (spa)
            {
                rest.effects = pm.gameObject.AddComponent<SylphsongEffects>();
            }
        }
    }

    private void Update()
    {
        var mode = ModeController.Instance;
        PlayerData pd = PlayerData.instance;
        if (mode?.State != LoomState.Rest || mode.Run == null || pd == null || !pd.atBench || !bench.isActiveAndEnabled
            || !GodhomeSave.IsGodhome(pd) || bench.ActiveStateName == "Get Off")
        {
            if (seated)
            {
                effects?.End(false);
                seated = false;
            }
            return;
        }
        if (!seated)
        {
            if (bench.ActiveStateName != "Resting")
            {
                return;
            }
            seated = true;
            RunToolSupply.RefillAtRest(pd);
            var hero = HeroController.SilentInstance;
            if (hero != null && hero.cState.isMaggoted)
            {
                hero.SetIsMaggoted(false);
            }
            nextSilk = Time.time + 1.26f;
        }
        // 前作长椅没有 Eva Heal，照本作风灵谣的起效延迟、间隔和丝上限补回。
        // Unity 对象用 != null 判（is 模式不认已销毁的对象）。
        HeroController hornet = HeroController.SilentInstance;
        if (effects != null && pd.HasBoundCrestUpgrader && Time.time >= nextSilk && pd.silk < pd.CurrentSilkMax && hornet != null)
        {
            nextSilk = Time.time + 0.26f;
            hornet.AddSilk(1, false);
            effects.Pulse(hornet.transform);
            if (pd.silk >= pd.CurrentSilkMax)
            {
                effects.End(true);
            }
        }
    }
}
