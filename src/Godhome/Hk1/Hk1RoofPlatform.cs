using System.Collections;
using System.Linq;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace Godhome;

/// <summary>
/// [Godhome] 前作神居屋顶的捷径（0.10.8，PR #2）：屋顶上的拉杆 gg_roof_lever 敲了以后，藤蔓吊着的平台 GG Fall Platform 掉下来，
/// 以后从前厅上屋顶不用再绕。前作的做法丝之歌接不上的两处在这里补：
/// - 拉杆的 Switch Control 在 Idle 里用 ReceivedDamage 读武器的 damages_enemy FSM 判断是不是骨钉；丝之歌的针击走 IHitResponder，
///   那个动作永远等不到。停用它，给拉杆挂 Hk1RoofLever：针击打中就把 FSM 设到 Player Data?，后面照前作自己的流程走。
/// - 前作的 Cut Vine Plat FSM 用 SendMessage 给平台发 Cut；平台上是丝之歌的 VinePlatform（没有 Cut 方法）。这个组件挂在平台上接 Cut，
///   转给 VinePlatform.CutDown。
/// 敲过以后记在 GodhomeSaveData.RoofShortcutOpened（插件自己的记录，不写游戏存档），再进屋顶时直接摆成放下来的样子。
/// </summary>
internal sealed class Hk1RoofPlatform : MonoBehaviour
{
    private PlayMakerFSM lever = null!;
    private bool opened;

    /// <summary>屋顶刚加载完（Hk1Lobby.Prepare）：找到拉杆和它管的平台，挂上两个组件。找不到只记警告，屋顶照常能用。</summary>
    internal static void Prepare(GameObject[] roots)
    {
        GameObject? button = roots.FirstOrDefault(r => r.name == "gg_roof_lever");
        PlayMakerFSM? control = button?.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Switch Control");
        PlayMakerFSM? cut = button?.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Cut Vine Plat");
        GameObject? platform = cut?.FsmVariables.FindFsmGameObject("Vine Plat Cut")?.Value;
        if (control == null || platform == null || platform.name != "GG Fall Platform")
        {
            GodhomePlugin.Log.LogWarning("[Godhome] 屋顶拉杆找不到平台 / roof shortcut: could not bind the lever to its platform");
            return;
        }
        if (platform.GetComponent<Hk1RoofPlatform>() != null)
        {
            return;
        }
        platform.AddComponent<Hk1RoofPlatform>().lever = control;
        // 前作 Idle 从武器的 damages_enemy FSM 读 attackType；丝之歌的针击走 IHitResponder，由下方的拉杆组件接手。
        var idle = control.Fsm.GetState("Idle");
        if (idle == null)
        {
            GodhomePlugin.Log.LogWarning("[Godhome] 屋顶拉杆没有 Idle 状态 / roof lever has no Idle state");
        }
        foreach (var action in idle?.Actions.OfType<ReceivedDamage>() ?? Enumerable.Empty<ReceivedDamage>())
        {
            action.Enabled = false;
        }
        control.gameObject.AddComponent<Hk1RoofLever>().Control = control;
    }

    private IEnumerator Start()
    {
        // 等 PersistentBoolItem 在 Start 里恢复拉杆；旧档若已经击中过拉杆、平台没落下来，这里一起补上。
        yield return null;
        var activated = lever.FsmVariables.FindFsmBool("Activated");
        if (!opened && (GodhomePlugin.Instance.Records.RoofShortcutOpened || activated?.Value == true))
        {
            RestoreLanded();
            opened = true;
            GodhomePlugin.Instance.Records.RoofShortcutOpened = true;
            if (activated != null)
            {
                activated.Value = true;
            }
            lever.SetState("Activated");
        }
    }

    // 前作 Cut Vine Plat 状态机用 SendMessageV2 按名字调用这个方法。
    public void Cut()
    {
        if (opened)
        {
            return;
        }
        opened = true;
        VinePlatform vine = GetComponent<VinePlatform>();
        if (vine != null)
        {
            vine.CutDown();
        }
        else
        {
            RestoreLanded();
        }
        GodhomePlugin.Instance.Records.RoofShortcutOpened = true;
        ModeController.Instance?.SaveNow("屋顶捷径 / roof shortcut");
    }

    /// <summary>直接摆成平台已经落地的样子（不放掉落的演出）：再进屋顶时用，或者平台上没有 VinePlatform 时兜底。</summary>
    private void RestoreLanded()
    {
        // 落点已有第二块带实心碰撞体的平台，照 VinePlatform.OnStartActivated 切换即可。
        // 缺哪个子物体就跳过哪个、记一条警告（0.10.9），不让一个空引用把读档后的恢复整个打断。
        // 落地后的那块平台不在，就不动原来的平台（Codex 审查 0.10.9）：关掉它会让人没有地方站。
        if (transform.Find("Activated Plat") == null)
        {
            GodhomePlugin.Log.LogWarning("[Godhome] 屋顶平台没有 Activated Plat，平台保持原样 / roof platform has no Activated Plat; left as it is");
            return;
        }
        SetChild("Plat Sprite", false);
        SetChild("Activated Plat", true);
        Collider2D col = GetComponent<Collider2D>();
        if (col != null)
        {
            col.enabled = false;
        }
        SetChild("Landing Box", false);

        void SetChild(string name, bool on)
        {
            Transform child = transform.Find(name);
            if (child != null)
            {
                child.gameObject.SetActive(on);
            }
            else
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] 屋顶平台缺子物体 / roof platform has no child: {name}");
            }
        }
    }
}

/// <summary>
/// [Godhome] 屋顶拉杆上接丝之歌的针击（见 Hk1RoofPlatform）：第一下针击、拉杆还在 Idle、人在大厅状态时，
/// 把前作的 Switch Control 设到 Player Data?，开关的动画、声音、给平台发 Cut 都由前作的 FSM 自己做。
/// </summary>
internal sealed class Hk1RoofLever : MonoBehaviour, IHitResponder
{
    internal PlayMakerFSM Control = null!;

    public IHitResponder.HitResponse Hit(HitInstance hit)
    {
        if (!hit.IsFirstHit || !hit.IsNailDamage || Control.ActiveStateName != "Idle"
            || ModeController.Instance?.State != LoomState.Lobby)
        {
            return IHitResponder.Response.None;
        }
        Control.SetState("Player Data?");
        return IHitResponder.Response.GenericHit;
    }
}
