using HutongGames.PlayMaker;
using UnityEngine;

namespace Godhome;

/// <summary>
/// [Godhome] 万神殿休息点的长椅（0.10.8，PR #2），以及前作神居大厅里的长椅（0.12.2）。
///
/// 休息点有两种：有前作时是温泉 GG_Spa 的前作长椅，没有时是本作的长椅房间（PantheonCatalog.RestScene）。两种都只是歇脚：
/// - 不登记复活点、不存档（Set Respawn 关掉；本作长椅的 Save Game 状态里的 SaveGame 动作停用）。连战中的死亡、读档都回大厅。
/// - 坐稳（Bench Control 进 Resting）时补一次工具（RunToolSupply.RefillAtRest），清掉蛆水状态。
/// - 丝不在到场时回满（到 0.10.7 是到场回满）：带着上一场剩下的丝进来，坐着由风灵谣一格一格回。
///   本作长椅自己有 Eva Heal FSM；前作长椅没有，这里照它的节奏补（起效约 1.26 秒，之后每 0.26 秒一格，
///   要有 HasBoundCrestUpgrader；光效和音效见 SylphsongEffects；Eva Heal 的导出见 reference/fsm/Peak_07.txt）。
/// 进入前作温泉时保留连战血量和工具；备用长椅房间仍在到场时补给。
///
/// 前作神居三个房间里的长椅（0.12.2，玩家反馈“只有温泉的椅子会回复灵丝和工具，神居的不会”）：前作的 Bench Control 坐下时
/// 只在 Rest Burst 里回血（HeroController.MaxHealth），没有本作长椅的回丝（MaxRegenSilk、Eva Heal）和补工具（TryReplenishTools）。
/// 照温泉长椅补上：人在大厅（LoomState.Lobby）坐稳时补工具、清蛆水，再由风灵谣回丝。坐下、存档、起身都还是前作长椅自己的流程
/// （存档见 Hk1SaveBench），这里不改 FSM。没有前作时大厅是本作的长椅（织忆圣所），原版就会回丝、补工具（碎片由 GodhomeResources 供应），不挂这个。
/// </summary>
internal sealed class PantheonRestBench : MonoBehaviour
{
    internal const float SylphsongDelay = 1.26f;
    internal const float SylphsongInterval = 0.26f;

    private PlayMakerFSM bench = null!;

    /// <summary>前作长椅（温泉、大厅）有：替它放风灵谣的光效、音效，并由这里加丝。本作长椅是 null（它自己的 Eva Heal 管）。</summary>
    private SylphsongEffects? effects;

    /// <summary>前作神居大厅里的长椅：在大厅状态下补，不看连战。</summary>
    private bool hub;

    private bool seated;
    private float nextSilk;

    /// <summary>
    /// 把长椅接上这个组件（见类说明）。几处调：场景刚加载（本作长椅房间，ModeController；温泉，Hk1Spa.Prepare；
    /// 大厅三个房间，Hk1Lobby.Prepare）、FSM 醒来（FsmAwakePatch：模板 FSM 醒来时按模板重建，加载时改的会丢）。重复调没关系。
    /// 休息点只认连战去休息点、在休息点这两个状态；本作的长椅房间也是普通存档里会坐的长椅：改的只是这次加载的实例，离开就没了。
    /// </summary>
    internal static void Configure(PlayMakerFSM pm)
    {
        if (pm.FsmName != "Bench Control" || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance))
        {
            return;
        }
        string room = pm.gameObject.scene.name;
        if (Hk1Lobby.HasHubBench(room))
        {
            // 大厅的长椅照前作原样坐、存档，不改 FSM，只挂组件（大厅状态下才补，见 Update）。
            if (Hk1Lobby.Active)
            {
                Attach(pm, hub: true, sylphsong: true);
            }
            return;
        }
        var mode = ModeController.Instance;
        if (mode?.Run == null || mode.State is not (LoomState.ToRest or LoomState.Rest))
        {
            return;
        }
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
        Attach(pm, hub: false, sylphsong: spa);
    }

    private static void Attach(PlayMakerFSM pm, bool hub, bool sylphsong)
    {
        if (pm.GetComponent<PantheonRestBench>() != null)
        {
            return;
        }
        var rest = pm.gameObject.AddComponent<PantheonRestBench>();
        rest.bench = pm;
        rest.hub = hub;
        if (sylphsong)
        {
            rest.effects = pm.gameObject.AddComponent<SylphsongEffects>();
        }
        if (hub)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 大厅长椅接上回丝、补工具 / hub bench now refills silk and tools: {pm.gameObject.scene.name}/{pm.name}");
        }
    }

    /// <summary>这张长椅现在该补：休息点要在休息点状态、有连战；大厅的要在大厅状态、还在用前作神居。</summary>
    private bool Serving(ModeController? mode) =>
        hub ? mode?.State == LoomState.Lobby && Hk1Lobby.Active
            : mode?.State == LoomState.Rest && mode.Run != null;

    private void Update()
    {
        var mode = ModeController.Instance;
        PlayerData pd = PlayerData.instance;
        if (!Serving(mode) || pd == null || !pd.atBench || !bench.isActiveAndEnabled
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
            var hero = HeroController.SilentInstance;
            if (!hub && bench.gameObject.scene.name == Hk1Lobby.Spa && hero != null && pd.health < pd.CurrentMaxHealth)
            {
                hero.MaxHealth();
            }
            RunToolSupply.RefillAtRest(pd);
            if (hero != null && hero.cState.isMaggoted)
            {
                hero.SetIsMaggoted(false);
            }
            nextSilk = Time.time + SylphsongDelay;
            if (hub)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 坐上大厅长椅：工具补满，丝由风灵谣回 / sat on the hub bench: tools refilled, silk {pd.silk}/{pd.CurrentSilkMax} comes back by Sylphsong ({bench.gameObject.scene.name}/{bench.name})");
            }
        }
        // 前作长椅没有 Eva Heal，照本作风灵谣的起效延迟、间隔和丝上限补回。
        // Unity 对象用 != null 判（is 模式不认已销毁的对象）。
        HeroController hornet = HeroController.SilentInstance;
        if (effects != null && pd.HasBoundCrestUpgrader && Time.time >= nextSilk && pd.silk < pd.CurrentSilkMax && hornet != null)
        {
            nextSilk = Time.time + SylphsongInterval;
            hornet.AddSilk(1, false);
            effects.Pulse(hornet.transform);
            if (pd.silk >= pd.CurrentSilkMax)
            {
                effects.End(true);
            }
        }
    }
}
