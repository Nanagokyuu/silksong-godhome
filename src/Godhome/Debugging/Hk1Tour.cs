using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Godhome;

/// <summary>
/// [Godhome] 调试：前作神居巡视（配置 Debug.Hk1Tour，分支 hk1-godhome）。自动读档后：
/// 1. 核对进了前作的前厅、站在死亡复活点，存档里的复活点还是织忆圣所的长椅；
/// 2. 五扇门（前厅四扇）：锁和开的样子对不对，门前截图；
/// 3. 第一扇门：照玩家的按法（给门的 npc_control 发 UP PRESSED）打开前作的挑战界面截图，按“开始”，
///    等前作的开门动画放完进第一场，放弃回来，核对从这扇门的回程门进来；
/// 4. 走前作的门去手办屋，核对雕像都换成了本作的石像，沿着两层截图；
/// 5. 敲一次拉杆（多版本的雕像），核对换了版本；
/// 6. 在一尊雕像前打开前作的挑战面板截图，按面板上的重织按钮开战，核对难度档、普通和特殊伤害都翻倍，秒杀，回来核对站在这尊雕像前；
/// 7. 走回前厅，再走去屋顶看第五扇门。
/// 结果写进日志和 BepInEx\Godhome\hk1tour-*.md，截图在 shots\hk1-*。
/// </summary>
internal static class Hk1Tour
{
    internal static bool Running { get; private set; }

    private static readonly System.Reflection.MethodInfo LeverHit = AccessTools.Method(typeof(BossStatueLever), "OnTriggerEnter2D");

    /// <summary>主角挥一刀（HeroController.Attack，私有）：照玩家敲前厅顶上的拉杆。</summary>
    private static readonly System.Reflection.MethodInfo HeroAttack = AccessTools.Method(typeof(HeroController), "Attack", new[] { typeof(AttackDirection) });

    internal static IEnumerator Run(DebugTools host)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string dir = Path.Combine(Paths.BepInExRootPath, "Godhome", "shots", "hk1-" + stamp);
        Directory.CreateDirectory(dir);
        var lines = new List<string> { $"# 前作神居巡视 / hk1 godhome tour {stamp}", "", $"- 版本 / version: {GodhomePlugin.Version}" };
        // 每一步都马上写进报告（协程里抛了异常 finally 不会跑，报告也要留得下来）。
        string report = Path.Combine(Paths.BepInExRootPath, "Godhome", $"hk1tour-{stamp}.md");
        File.WriteAllText(report, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
        // 建目录、写报告都成了再打开这两个开关（0.10.9）：以前开关先开，写报告出错时巡视没开始，第五扇门却一直当开着。
        Running = true;
        // 0.10.6：玩家一到四门都通关后从前厅顶上跳上去不切场景。巡视期间当第五扇门开着（之后重新加载的前厅里 top2 才在），
        // 走玩家那条路。锁着时的样子以前各次巡视都查过（hk1tour-20261127_030830 等）。
        Hk1Doors.DebugFinalOpen = true;
        int fails = 0;
        bool completed = false;
        GameManager gm0 = GameManager.instance;
        int slot = gm0 != null ? gm0.profileID : -1;
        PlayerData? pd0 = PlayerData.instance;
        bool Same() => GameManager.instance != null && GameManager.instance.profileID == slot && ReferenceEquals(PlayerData.instance, pd0)
            && GodhomeConfig.DebugMode.Value && GodhomeConfig.IsSlotEnabled(slot) && ModeController.Instance != null;
        void Log(string s)
        {
            lines.Add("- " + s);
            GodhomePlugin.Log.LogInfo("[Godhome] 前作巡视 / hk1 tour: " + s);
            try
            {
                File.AppendAllText(report, "- " + s + "\n", new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // 写不进去就只留日志。
            }
        }
        // 调游戏的东西（发 FSM 事件、按界面按钮）出了异常：记下来接着走，不让异常把巡视带走。
        bool Try(string what, Action a)
        {
            try
            {
                a();
                return true;
            }
            catch (Exception e)
            {
                Check(false, $"{what} 出错 / threw: {e.GetBaseException().GetType().Name}: {e.GetBaseException().Message}");
                return false;
            }
        }
        void Check(bool ok, string what)
        {
            if (!ok)
            {
                fails++;
            }
            Log((ok ? "✓ " : "✗ ") + what);
        }
        ModeController mc = ModeController.Instance!;
        int k = 0;
        HeroController Hero() => HeroController.instance;
        string Scene() => GameManager.instance.GetSceneNameString();
        string Where()
        {
            Vector3 p = Hero().transform.position;
            return $"{Scene()} 大黄蜂 / hero ({p.x:0.0}, {p.y:0.0})";
        }
        IEnumerator Shot(string name, bool ui = false)
        {
            Log($"{name}: {Where()}");
            string file = Path.Combine(dir, $"{++k:00}-{name}.jpg");
            yield return ui ? Shots.CaptureWithUi(file) : Shots.CaptureWorld(file);
        }
        IEnumerator Until(Func<bool> ok, float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until && !ok())
            {
                yield return null;
                // 时钟一帧跳了一大截（这台测试机上会一次补回加载场景时少走的时间）：超出 1 秒的那段不算在等（见 ModeController.ClockJumpCap）。
                until += Mathf.Max(0f, Time.unscaledDeltaTime - 1f);
            }
        }
        // 站到 x（往下找地面；找不到就站在 yHint）。
        IEnumerator Go(float x, float yHint, float settle = 1.2f)
        {
            RaycastHit2D hit = Physics2D.Raycast(new Vector2(x, yHint + 3f), Vector2.down, 25f, 1 << 8);
            float floor = hit.collider != null ? hit.point.y : yHint;
            Sanctum.StandAt(Hero(), x, floor);
            yield return new WaitForSecondsRealtime(settle);
        }
        bool HubReady() => mc.State == LoomState.Lobby && Lobby.Ready && LoomUI.Instance != null && LoomUI.Instance.CoverAlpha < 0.02f
            && Hero() != null && Hero().acceptingInput && !Hero().controlReqlinquished && !GameManager.instance.IsInSceneTransition;
        // 照玩家的按法：npc_control 进了“In Range”后发 UP PRESSED（FSM 里 ListenForUp 收到上键发的就是它）。
        IEnumerator PressUp(GameObject inspect, string what)
        {
            PlayMakerFSM? fsm = inspect.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "npc_control");
            if (fsm == null)
            {
                Check(false, $"{what}: 找不到 npc_control / no npc_control on {FsmDump.PathOf(inspect.transform)}");
                yield break;
            }
            yield return Until(() => fsm.ActiveStateName == "In Range", 4f);
            Log($"{what}: npc_control 状态 / state {fsm.ActiveStateName}，提示 / prompt {(InteractManager.IsPromptVisible ? "shown" : "-")}");
            Try(what + " UP PRESSED", () => fsm.SendEvent("UP PRESSED"));
            yield return new WaitForSecondsRealtime(0.3f);
            Log($"{what}: 按上以后 / after UP {fsm.ActiveStateName}");
        }
        string Mat(Renderer r) => r.sharedMaterial != null ? $"{r.sharedMaterial.name}/{(r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "-")}" : "-";
        // 精灵的像素存成 PNG（图集贴图不可读：先用 GPU 拷进临时图，再读回这张精灵占的那块，和雕石像的读法一样）。
        void DumpSprite(Sprite sp, string path)
        {
            RenderTexture? rt = null;
            Texture2D? tex = null;
            RenderTexture? prev = RenderTexture.active;
            try
            {
                Texture t = sp.texture;
                Rect rc = sp.rect;
                try
                {
                    rc = sp.textureRect;
                }
                catch
                {
                }
                rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                tex = new Texture2D(Mathf.Max(1, (int)rc.width), Mathf.Max(1, (int)rc.height), TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(rc.x, rc.y, tex.width, tex.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            catch (Exception e)
            {
                Log($"导出失败 / dump failed {Path.GetFileName(path)}: {e.Message}");
            }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null)
                {
                    RenderTexture.ReleaseTemporary(rt);
                }
                if (tex != null)
                {
                    Object.Destroy(tex);
                }
            }
        }
        // 前作的雕像怎么做的：同一尊前作原图和我们的石像各截一张，导出原图、材质、灯（雕刻参考）。
        IEnumerator CompareStatue(Hk1Hall.Slot s)
        {
            string tag = s.Name.Replace("GG_Statue_", "");
            GameObject? disp = s.Statue.statueDisplay;
            if (disp == null)
            {
                yield break;
            }
            List<SpriteRenderer> orig = disp.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r != null && r.sprite != null && r.name != "Godhome Statue").ToList();
            yield return Go(s.Statue.transform.position.x - 3f, s.Statue.transform.position.y);
            yield return Shot("cmp-" + tag + "-ours");
            foreach (SpriteRenderer r in orig)
            {
                r.enabled = true;
            }
            if (s.MainArt != null)
            {
                s.MainArt.enabled = false;
            }
            yield return null;
            yield return Shot("cmp-" + tag + "-hk1");
            foreach (SpriteRenderer r in orig)
            {
                r.enabled = false;
            }
            if (s.MainArt != null)
            {
                s.MainArt.enabled = true;
            }
            foreach (SpriteRenderer r in orig)
            {
                Log($"前作雕像 / hk1 statue {tag}/{r.name}: sprite {r.sprite.name} {r.sprite.rect.size} ppu {r.sprite.pixelsPerUnit} mat {Mat(r)} color {r.color} layer {r.sortingLayerName}/{r.sortingOrder} scale {r.transform.lossyScale} pos {r.transform.position}");
                DumpSprite(r.sprite, Path.Combine(dir, $"hk1-{tag}-{r.name}.png"));
            }
            if (s.MainArt != null && s.MainArt.sprite != null)
            {
                Log($"我们的石像 / our statue {tag}: {s.MainArt.sprite.rect.size} ppu {s.MainArt.sprite.pixelsPerUnit} mat {Mat(s.MainArt)} scale {s.MainArt.transform.lossyScale} pos {s.MainArt.transform.position}");
                DumpSprite(s.MainArt.sprite, Path.Combine(dir, $"ours-{tag}.png"));
            }
            foreach (Light l in s.Statue.GetComponentsInChildren<Light>(true))
            {
                Log($"雕像的灯 / statue light {tag}/{l.name}: {l.type} color {l.color} intensity {l.intensity} range {l.range} pos {l.transform.position} on {l.isActiveAndEnabled}");
            }
            foreach (SpriteRenderer r in s.Statue.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r.sprite != null && r.transform.parent != null && r.transform.parent.name.Contains("Spotlight")))
            {
                Log($"雕像的光柱 / statue beam {tag}/{r.name}: mat {Mat(r)} color {r.color}");
            }
        }
        // HUD 丝轴上现在画着几块丝（SilkSpool 私有的 silkChunks）。
        int SpoolChunks()
        {
            try
            {
                return SilkSpool.Instance != null ? Traverse.Create(SilkSpool.Instance).Field("silkChunks").Property("Count").GetValue<int>() : -1;
            }
            catch (Exception)
            {
                return -2;
            }
        }
        // 0.12.5 排查第 3 项：照模板复制的 7 个展位（Godhome_ 开头）走近出本作的提示、字和模板那尊一样，走开收起，
        // 不留前作的提示框（前作的提示物体缺丝之歌要的淡入淡出组，显示、收起都出错，只剩空框）。
        // cancelOne：第一尊照玩家打开挑战面板再取消，之后走开提示也要收起。
        IEnumerator ClonePrompts(string label, bool cancelOne)
        {
            string ours = Hk1Lobby.PromptPrefab()?.name ?? "-";
            // 前作的提示物体：缺丝之歌要的淡入淡出组（和 FixFsm 同一个判断）。不能按名字分：两边的预制件都叫 Arrow Prompt New（实测）。
            string[] Foreign() => Object.FindObjectsByType<PromptMarker>(FindObjectsSortMode.None)
                .Where(m => m != null && m.gameObject.activeInHierarchy && Hk1Lobby.NeedsOurPrompt(m.gameObject)).Select(m => m.name).ToArray();
            List<PromptMarker> Shown() => Object.FindObjectsByType<PromptMarker>(FindObjectsSortMode.None).Where(m => m != null && m.isActiveAndEnabled && m.IsVisible).ToList();
            string Text(PromptMarker m) => m.GetComponentInChildren<TMProOld.TMP_Text>(true)?.text ?? "-";
            GameObject? OwnerOf(PromptMarker m) => Traverse.Create(m).Field("owner").GetValue<GameObject>();
            PlayMakerFSM? Npc(Hk1Hall.Slot? s)
            {
                Transform? t = s != null && s.Statue != null ? s.Statue.transform.Find("Inspect") : null;
                return t != null ? t.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "npc_control") : null;
            }
            // 前作的雕像和门在 FSM 里写的都是 Challenge（读前作场景文件核对过），要显示丝之歌 Prompts 表里的“挑战”。
            // 不取运行中模板那尊的值：模板和复制品一起错了也会对上（Codex 审查）。
            string want = TeamCherry.Localization.Language.Get("CHALLENGE", "Prompts");
            List<Hk1Hall.Slot> clones = Hk1Hall.Slots.Where(s => s.Name.Contains("Godhome_"))
                .OrderBy(s => s.Statue.transform.position.y).ThenBy(s => s.Statue.transform.position.x).ToList();
            Check(clones.Count == 7, $"复制的展位 / cloned stations（{label}）：{clones.Count}/7，要显示 / want \"{want}\"，本作提示 / our prompt {ours}");
            bool cancel = cancelOne;
            foreach (Hk1Hall.Slot s in clones)
            {
                if (!Same() || !HubReady())
                {
                    Check(false, $"复制展位的提示没查完 / clone prompt check stopped（{label}）：{Where()} state={mc.State}");
                    yield break;
                }
                string tag = s.Name.Replace("GG_Statue_", "");
                PlayMakerFSM? npc = Npc(s);
                Vector3 sp = s.Statue.transform.position;
                yield return Go(sp.x - 1f, sp.y);
                yield return Until(() => npc != null && npc.ActiveStateName == "In Range", 4f);
                yield return new WaitForSecondsRealtime(0.8f);
                // 这尊交互 FSM 里还留着前作的动作（没换成我们的）：要换的 ShowPromptMarker（照 FixFsm 的判断）、调 HeroController.CanTalk 的 CallMethodProper。
                // 走到跟前、FSM 已经醒了再看（关着的子物体醒来时才改，Codex 审查）。
                var stale = new List<string>();
                if (npc != null && npc.Fsm?.States != null)
                {
                    foreach (HutongGames.PlayMaker.FsmState st in npc.Fsm.States)
                    {
                        if (st.Actions != null && st.Actions.Any(a => (a is global::ShowPromptMarker spm && (spm.prefab?.Value == null || Hk1Lobby.NeedsOurPrompt(spm.prefab.Value)))
                            || (a != null && a.GetType().Name == "CallMethodProper" && Traverse.Create(a).Field("methodName").GetValue() is HutongGames.PlayMaker.FsmString m && m.Value == "CanTalk")))
                        {
                            stale.Add(st.Name);
                        }
                    }
                }
                List<PromptMarker> near = Shown();
                string[] foreignNear = Foreign();
                // 看得见的提示正好一个，是这尊的交互 FSM 放的（Hk1ShowPrompt 里 SetOwner），字是“挑战”。
                bool mine = near.Count == 1 && npc != null && OwnerOf(near[0]) == npc.gameObject;
                Check(npc != null && npc.ActiveStateName == "In Range" && stale.Count == 0 && mine && Text(near[0]) == want && foreignNear.Length == 0,
                    $"走近复制的展位 / near cloned station {tag}（{label}）：显示 / shows \"{string.Join("|", near.Select(Text))}\"，要 / want \"{want}\"，是这尊的 / owned by this station {mine}，"
                    + $"npc {npc?.ActiveStateName ?? "-"}，前作提示框 / hk1 prompt objects {foreignNear.Length}，没换的动作 / stale actions {(stale.Count == 0 ? "0" : string.Join(",", stale))}");
                if (cancel && npc != null)
                {
                    cancel = false;
                    yield return PressUp(npc.gameObject, "复制的展位 / cloned station " + tag);
                    BossChallengeUI? ui = null;
                    yield return Until(() => (ui = Object.FindObjectsByType<BossChallengeUI>(FindObjectsSortMode.None).FirstOrDefault(u => u.isActiveAndEnabled)) != null, 6f);
                    Check(ui != null && ui.bossNameText != null && ui.bossNameText.text == s.Shown.DisplayName,
                        $"复制展位的挑战面板 / cloned station panel {tag}：{(ui != null ? ui.bossNameText?.text ?? "-" : "没打开 / not opened")}，要 / want {s.Shown.DisplayName}");
                    if (ui != null)
                    {
                        yield return new WaitForSecondsRealtime(1.2f);
                        yield return Shot("clone-panel-" + tag, ui: true);
                        BossChallengeUI open = ui;
                        Try("取消挑战面板 / cancel the panel", () => open.Hide());
                    }
                    yield return Until(HubReady, 8f);
                    yield return new WaitForSecondsRealtime(1f);
                    Log($"取消以后 / after cancelling {tag}：npc {npc.ActiveStateName}，显示 / shows \"{string.Join("|", Shown().Select(Text))}\"，能动 / ready {HubReady()}");
                }
                // 走到和左边那尊之间的正中（展位间隔 8.25）。这尊放的提示要收起，也不能有前作的提示框。
                yield return Go(sp.x - 4.1f, sp.y);
                yield return new WaitForSecondsRealtime(1.2f);
                List<PromptMarker> far = Shown();
                string[] foreignFar = Foreign();
                bool left = npc != null && far.Any(m => OwnerOf(m) == npc.gameObject);
                Check(!left && foreignFar.Length == 0,
                    $"走开以后提示收起 / prompt gone after leaving {tag}（{label}）：这尊的还看得见 / this station's still shown {left}，看得见的 / visible \"{string.Join("|", far.Select(Text))}\"，"
                    + $"前作提示框 / hk1 prompt objects {foreignFar.Length}，npc {npc?.ActiveStateName ?? "-"}");
            }
        }
        // 画面为什么黑：屏幕淡入淡出的颜色、镜头淡入的 FSM、我们的黑幕、大黄蜂显不显示、镜头和人的位置。
        void LogView(string what)
        {
            GameCameras? gc = GameCameras.SilentInstance;
            Camera? cam = gc != null ? gc.mainCamera : null;
            HeroController? hh = HeroController.SilentInstance;
            Renderer? hr = hh != null ? hh.GetComponent<Renderer>() : null;
            Color fader = Color.clear;
            try { fader = ScreenFaderUtils.GetColour(); } catch { }
            Log($"{what} 画面 / view: fader {fader}，camera fade {(gc != null && gc.cameraFadeFSM != null ? gc.cameraFadeFSM.ActiveStateName : "-")}，"
                + $"黑幕 / cover {(LoomUI.Instance != null ? LoomUI.Instance.CoverAlpha : -1f):0.00}，人 / hero {(hh != null ? hh.transform.position.ToString() : "-")} 显示 / shown {(hr != null && hr.enabled)}，"
                + $"镜头 / camera {(cam != null ? cam.transform.position.ToString() : "-")}，场景 / scene {Scene()}");
            Log($"{what} 暗处 / darkness: {ViewInfo.Darkness()}");
            Log($"{what} 挡在前面的 / in front: {ViewInfo.Covering()}");
        }
        // 房间遮罩（Remasker：玩家进了它的触发区才淡出）和全黑罩（MaskerBlackout）：哪块盖着、人在不在它的触发区里。
        void LogMasks(string what)
        {
            HeroController? hh = HeroController.SilentInstance;
            Vector2 hp = hh != null ? (Vector2)hh.transform.position : Vector2.zero;
            Collider2D? hcol = hh != null ? hh.GetComponent<Collider2D>() : null;
            int n = 0;
            foreach (MaskerBase m in Object.FindObjectsByType<MaskerBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (m == null || m.gameObject.scene.name != Scene())
                {
                    continue;
                }
                n++;
                Traverse t = Traverse.Create(m);
                string st = m is Remasker
                    ? $"covered {t.Field("isCovered").GetValue()} inside {t.Field("isInside").GetValue()} frozen {t.Field("isFrozen").GetValue()} blackout {t.Field("blackoutMask").GetValue()} inverse {t.Field("inverse").GetValue()} uncoveredOnce {t.Field("hasBeenUncovered").GetValue()} force {((Remasker)m).ForceUncovered}"
                    : "";
                object? alpha = null;
                try
                {
                    alpha = t.Property("AlphaSelf").GetValue();
                }
                catch
                {
                }
                string cols = string.Join("; ", m.GetComponents<Collider2D>().Select(c =>
                    $"{c.GetType().Name} {(c.enabled ? "on" : "off")} {c.bounds.min.x:0.0},{c.bounds.min.y:0.0}~{c.bounds.max.x:0.0},{c.bounds.max.y:0.0} 人 / hero {(c.OverlapPoint(hp) ? "IN" : "out")}"
                    + (hcol != null && hcol.enabled && c.enabled && c.IsTouching(hcol) ? " touching" : "")));
                Log($"{what} 遮罩 / mask {FsmDump.PathOf(m.transform)} [{m.GetType().Name}] active {m.isActiveAndEnabled} alpha {alpha} {st} 触发区 / colliders {(cols.Length > 0 ? cols : "-")}");
            }
            foreach (MaskerBlackout b in Object.FindObjectsByType<MaskerBlackout>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SpriteRenderer? sr = Traverse.Create(b).Field("spriteRenderer").GetValue<SpriteRenderer>();
                Log($"{what} 全黑罩 / blackout {FsmDump.PathOf(b.transform)} active {b.isActiveAndEnabled} color {(sr != null ? sr.color.ToString() : "-")}");
            }
            Log($"{what} 遮罩 / masks {n}，大黄蜂碰撞体 / hero collider {(hcol != null ? $"{hcol.GetType().Name} enabled {hcol.enabled} {hcol.bounds.min.x:0.0},{hcol.bounds.min.y:0.0}~{hcol.bounds.max.x:0.0},{hcol.bounds.max.y:0.0}" : "-")}"
                + $" 触发暂停 / trigger paused {(hh != null && hh.cState.isTriggerEventsPaused)} tag {(hh != null ? hh.tag : "-")}");
        }
        string Texts(Component ui) =>string.Join(" | ", ui.GetComponentsInChildren<Text>(false).Where(t => !string.IsNullOrWhiteSpace(t.text)).Select(t => t.text.Replace("\n", " ")));

        try
        {
            // 0. 到了前厅。
            yield return Until(HubReady, 60f);
            Check(Hk1Lobby.Active, $"用前作的神居 / hk1 godhome active（{Hk1Assets.GameDir ?? "-"}{(Hk1Assets.Failed ? "，失败 / failed: " + Hk1Assets.Failure : "")}）");
            if (!Hk1Lobby.Active)
            {
                yield break;
            }
            Check(HubReady() && Scene() == Hk1Lobby.Atrium, $"到了前厅 / in the atrium: state={mc.State} scene={Scene()} ready={Lobby.Ready} cover={LoomUI.Instance?.CoverAlpha:0.00} input={Hero().acceptingInput}");
            GameObject? marker = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == Hk1Lobby.ArriveMarker);
            if (marker != null)
            {
                float d = Vector2.Distance(marker.transform.position, Hero().transform.position);
                Check(d < 3f, $"站在死亡复活点 / at the death respawn marker（距离 / distance {d:0.0}）");
            }
            PlayerData pd = PlayerData.instance;
            Check(!Hk1Lobby.IsHub(pd.respawnScene) && !Hk1Lobby.IsHub(pd.nonLethalRespawnScene),
                $"复活点还是本作场景 / respawn stays in Silksong: {pd.respawnScene}@{pd.respawnMarkerName}，non-lethal {pd.nonLethalRespawnScene}@{pd.nonLethalRespawnMarker}");
            Check(!pd.disablePause, "能暂停 / pause allowed");
            BlurPlane? bp = Object.FindObjectsByType<BlurPlane>(FindObjectsSortMode.None).FirstOrDefault(b => b.gameObject.scene.name == Scene());
            MeshRenderer? bpr = bp != null ? bp.GetComponent<MeshRenderer>() : null;
            Check(bpr == null || bpr.sortingOrder == short.MinValue, $"模糊背景板排在最底下 / blur plane sorted to the bottom: {(bpr != null ? bpr.sortingOrder.ToString() : "-")}");
            yield return Shot("atrium-arrive");

            // 1. 门。
            List<BossSequenceDoor> doors = Object.FindObjectsByType<BossSequenceDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(d => Hk1Doors.DefOf(d) != null).OrderBy(d => d.transform.position.x).ToList();
            Check(doors.Count == 4, $"前厅接上的门 / mapped doors in the atrium: {doors.Count}（{string.Join("，", doors.Select(d => d.name + "→" + Hk1Doors.DefOf(d)!.Id))}）");
            foreach (BossSequenceDoor d in doors)
            {
                PantheonDef p = Hk1Doors.DefOf(d)!;
                bool open = ModeController.PantheonUnlocked(p);
                bool lockShown = d.lockSet != null && d.lockSet.activeSelf;
                bool openShown = d.unlockedSet != null && d.unlockedSet.activeSelf;
                Check(open == openShown && open != lockShown, $"{d.name}（{p.Id}）{(open ? "开着 / open" : "锁着 / locked")}：锁 / lock set {lockShown}，门 / unlocked set {openShown}");
                yield return Go(d.transform.position.x - 1.5f, d.transform.position.y - 1f);
                yield return Shot("door-" + p.Id);
            }

            // 2. 第一扇门：前作的挑战界面 → 开始 → 第一场 → 放弃回来。
            BossSequenceDoor? first = doors.FirstOrDefault(d => Hk1Doors.DefOf(d)!.Id == "p1");
            if (first != null && Same())
            {
                PantheonDef p1 = Hk1Doors.DefOf(first)!;
                // 打完回来前厅重新加载过，这扇门是新的物体：先记下名字和位置。
                string doorName = first.name;
                float doorX = first.transform.position.x;
                yield return Go(first.transform.position.x, first.transform.position.y - 1f);
                Transform? inspect = first.unlockedSet != null ? first.unlockedSet.transform.Find("Inspect") : null;
                if (inspect == null)
                {
                    Check(false, "门的 Inspect 找不到 / door Inspect not found");
                }
                else
                {
                    yield return PressUp(inspect.gameObject, "门 / door p1");
                    BossDoorChallengeUI? ui = null;
                    yield return Until(() => (ui = Object.FindObjectsByType<BossDoorChallengeUI>(FindObjectsSortMode.None).FirstOrDefault(u => u.isActiveAndEnabled)) != null, 6f);
                    Check(ui != null, "前作门前的挑战界面打开了 / hk1 door challenge UI opened");
                    if (ui != null)
                    {
                        yield return new WaitForSecondsRealtime(1.5f);
                        Log("界面上的字 / UI texts: " + Texts(ui));
                        Check(ui.titleTextMain != null && ui.titleTextMain.text == p1.DisplayName, $"标题是本作的名字 / title is ours: {ui.titleTextMain?.text}");
                        Log("门的界面打开时的画布 / canvases with the door UI open: " + ViewInfo.Canvases()); Log("门的界面打开时 / with the door UI open: " + ViewInfo.UiVisible());
                        yield return Shot("door-p1-ui", ui: true);
                        yield return new WaitForSecondsRealtime(1.5f);
                        Log("门的界面 3 秒 / door UI at 3 s: " + ViewInfo.UiVisible()); yield return Shot("door-p1-ui-3s", ui: true);
                        BossDoorChallengeUI begin = ui;
                        Try("开始 / Begin", () => begin.Begin());
                        yield return Until(() => mc.State is LoomState.ToFight or LoomState.Fight, 20f);
                        Check(mc.State is LoomState.ToFight or LoomState.Fight && mc.Run?.Def == p1, $"开门动画后开始万神殿 / pantheon started after the door animation: state={mc.State} run={mc.Run}");
                        // 巡视打的不记战绩（关着调试无敌时也一样；Codex 审查）。
                        mc.MarkAssisted("hk1 tour / 前作巡视");
                        yield return Until(() => mc.State == LoomState.Fight, 60f);
                        Check(mc.State == LoomState.Fight && mc.CurrentBoss == p1.Bosses[0], $"进了第一场 / first fight entered: {mc.CurrentBoss?.Id}（{Scene()}）");
                        // 0.10.6 玩家报：每个万神殿的第一场落地后动不了一小段。前作挑战门的 Change Scene 转场前设了“进场不接输入”
                        // （等前作 GG_Boss_Door_Entrance 的演出交还），改道进本作战场后没人交还；Hk1Lobby.ReleaseHero 清掉。量淡入到能操作。
                        yield return Until(() => Hero() is HeroController hc0 && hc0.acceptingInput && !hc0.controlReqlinquished
                            && hc0.transitionState == HeroTransitionState.WAITING_TO_TRANSITION, 10f);
                        float sinceFade = FadeSceneInTrace.Last >= 0f ? Time.unscaledTime - FadeSceneInTrace.Last : -1f;
                        Check(sinceFade >= 0f && sinceFade < 2f, $"第一场淡入后能操作 / control after the first fight fades in: {sinceFade:0.00} 秒 / s（要小于 2 秒 / under 2 s）");
                        yield return new WaitForSecondsRealtime(2f);
                        LogView("pantheon-first-fight");
                        yield return Shot("pantheon-first-fight");
                        // 你看到苔藓之母是黑屏：再等几秒各截一张（连界面），看是没淡入完还是一直黑。
                        yield return new WaitForSecondsRealtime(3f);
                        LogView("pantheon-first-fight-5s");
                        LogMasks("pantheon-first-fight-5s");
                        yield return Shot("pantheon-first-fight-5s", ui: true);
                        // （以前这里试过强行揭开房间遮罩查苔藓之母黑屏；黑屏已经由场地表修好，试验去掉：巡视不改游戏里的东西，Codex 审查。）
                        if (mc.State == LoomState.Fight && Same())
                        {
                            mc.ReturnToLobby("hk1 tour / 前作巡视");
                        }
                        yield return Until(HubReady, 90f);
                        string want = Hk1Lobby.ReturnGatePrefix + doorName;
                        string got = Hero().GetEntryGateName() ?? "";
                        float off = Hero().transform.position.x - doorX;
                        Check(HubReady() && Scene() == Hk1Lobby.Atrium && got == want && Mathf.Abs(off) < 4f && !PlayerData.instance.disablePause,
                            $"放弃后回到门前 / back at the door: state={mc.State} scene={Scene()} 进门 / entry {got}（预期 / expected {want}） 离门 / from door {off:+0.0;-0.0} 暂停 / disablePause={PlayerData.instance.disablePause}");
                        yield return new WaitForSecondsRealtime(1f);
                        Log($"回到门前的画面 / view back at the door: {ViewInfo.HudOpaque()}"); yield return Shot("back-at-door-p1", ui: true);
                    }
                }
            }

            // 3. 走去手办屋（前作自己的门 Door_Workshop）。
            if (Same() && HubReady())
            {
                TransitionPoint? tp = Object.FindObjectsByType<TransitionPoint>(FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Door_Workshop");
                Check(tp != null, "前厅去手办屋的门 / Door_Workshop found");
                if (tp != null)
                {
                    Sanctum.StandAt(Hero(), tp.transform.position.x, tp.transform.position.y - 1f);
                    yield return new WaitForSecondsRealtime(1f);
                    // 前作的门型出口（isADoor）：丝之歌里是交互物，玩家按交互键进门。
                    Log($"Door_Workshop: 门型 / door type {tp.isADoor}，提示 / prompt {(InteractManager.IsPromptVisible ? "shown" : "-")}");
                    if (tp.isADoor)
                    {
                        TransitionPoint door = tp;
                        Try("进门 / enter door", () => door.Interact());
                    }
                    yield return Until(() => Scene() == Hk1Lobby.Workshop && HubReady(), 60f);
                    Check(Scene() == Hk1Lobby.Workshop && HubReady(), $"走到手办屋 / walked into the workshop: scene={Scene()} state={mc.State} ready={Lobby.Ready} carving={Hk1Hall.Carving}");
                }
            }
            if (Scene() == Hk1Lobby.Workshop)
            {
                yield return Until(() => !Hk1Hall.Carving, 60f);
                List<Hk1Hall.Slot> all = Hk1Hall.Slots.OrderBy(s => s.Statue.transform.position.y).ThenBy(s => s.Statue.transform.position.x).ToList();
                Log("手办屋 / hall: " + Hk1Hall.Note);
                // 36 个原展位加 7 个复制展位，全部搬进两层展廊。
                Check(all.Count == 43, $"雕像 / statues: {all.Count}（要 / want 43）");
                int painted = all.Count(s => s.MainArt != null && s.MainArt.sprite != null);
                Check(painted == all.Count, $"换成本作石像 / painted with our statues: {painted}/{all.Count}");
                Check(all.Where(s => s.Def.Variants.Count > 1).All(s => s.AltArt != null && s.AltArt.sprite != null),
                    "每个拉杆都有备用石像 / all lever stations have alternate artwork");
                // 0.10.8 巡视截图里看到的两处（当时的检查都是通过）：单形态的雕像带着前作梦境版的红色符文粒子；
                // 上层有两个展位被前景的黑色石柱挡住。都是展位重排带出来的，这里盯住。
                List<string> dreamBits = all.Where(s => s.Def.Variants.Count == 1)
                    .Where(s => s.Statue.GetComponentsInChildren<ParticleSystem>(false).Any(p => p.transform.parent != null && p.transform.parent.name == "dream_version_switch"))
                    .Select(s => s.Name.Replace("GG_Statue_", "")).ToList();
                Check(dreamBits.Count == 0, $"单形态的雕像没有梦境版的粒子 / single-form statues show no dream-version particles: {(dreamBits.Count == 0 ? "0" : string.Join(", ", dreamBits))}");
                List<string> covered = all.Where(s => UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
                        .SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>(false))
                        .Any(r => r.enabled && r.sprite != null && r.transform.position.z <= -1f && r.color.a >= 0.5f
                            && Mathf.Max(r.color.r, Mathf.Max(r.color.g, r.color.b)) <= 0.1f && r.GetComponentInParent<BossStatue>() == null
                            && r.bounds.min.x < s.Statue.transform.position.x + 1.2f && r.bounds.max.x > s.Statue.transform.position.x - 1.2f
                            && r.bounds.min.y < s.Statue.transform.position.y + 13f && r.bounds.max.y > s.Statue.transform.position.y - 2f))
                    .Select(s => s.Name.Replace("GG_Statue_", "")).ToList();
                Check(covered.Count == 0, $"展位正前面没有黑色前景挡着 / no black foreground in front of a station: {(covered.Count == 0 ? "0" : string.Join(", ", covered))}");
                Log("雕像 / statues: " + string.Join("，", all.Select(s => $"{s.Name.Replace("GG_Statue_", "")}={s.Shown.Id}{(s.Def.Variants.Count > 1 ? $"({s.Def.Variants.Count})" : "")}")));
                yield return Shot("workshop-arrive");
                yield return ClonePrompts("走进手办屋 / walked in", cancelOne: false);
                // 0.10.6 实测清单：推杆只切同一个 Boss 的形态，手办屋要再放 7 尊。量两层地面哪里平（每 1 格往下打一条射线），
                // 列出现有雕像的位置和底座宽，在右边空着的地方截几张图（不改场景）。
                {
                    string Floor(float from)
                    {
                        var runs = new List<string>();
                        float start = float.NaN, level = float.NaN;
                        void Close(float end)
                        {
                            if (!float.IsNaN(start) && end - start >= 3f)
                            {
                                runs.Add($"{start:0}–{end:0}@{level:0.0}");
                            }
                            start = float.NaN;
                        }
                        for (float x = -10f; x <= 272f; x += 1f)
                        {
                            var o = new Vector2(x, from);
                            RaycastHit2D g = Physics2D.OverlapPoint(o, 1 << 8) == null ? Physics2D.Raycast(o, Vector2.down, 26f, 1 << 8) : default;
                            float y = g.collider != null ? Mathf.Round(g.point.y * 2f) / 2f : float.NaN;
                            if (float.IsNaN(y) || float.IsNaN(start) || Mathf.Abs(y - level) > 0.6f)
                            {
                                Close(x - 1f);
                                if (!float.IsNaN(y))
                                {
                                    start = x;
                                    level = y;
                                }
                            }
                        }
                        Close(272f);
                        return string.Join("，", runs);
                    }
                    Log($"手办屋地面 / hall floor：下层 / lower（从 y 12 往下）{Floor(12f)} ‖ 上层 / upper（从 y 42 往下）{Floor(42f)}");
                    Log("现有雕像 / statues now: " + string.Join("，", Object.FindObjectsByType<BossStatue>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                        .OrderBy(s => s.transform.position.y).ThenBy(s => s.transform.position.x)
                        .Select(s =>
                        {
                            Transform plinthTransform = s.transform.Find("Base/Godhome Plinth") ?? s.transform.Find("Base/GG_statues_0001_plinth_02");
                            SpriteRenderer? plinth = plinthTransform?.GetComponent<SpriteRenderer>();
                            return $"{s.name.Replace("GG_Statue_", "")}({s.transform.position.x:0.0},{s.transform.position.y:0.0}"
                                + $"{(plinth != null ? $" 宽 / w {plinth.bounds.size.x:0.0}" : "")}{(s.gameObject.activeInHierarchy ? "" : " off")})";
                        })));
                    // 0.10.7：复制的 6 尊、骑士雕像、有几个形态的雕像（查实测清单第 2 条“缺推杆”、第 4 条红光、第 5 条大小）逐尊截图。
                    foreach (Hk1Hall.Slot s in all.Where(s => s.Name.Contains("Godhome_") || s.Name.EndsWith("_Knight") || s.Def.Variants.Count > 1))
                    {
                        Vector3 sp = s.Statue.transform.position;
                        BossStatueLever? lv = s.Statue.GetComponentsInChildren<BossStatueLever>(true).FirstOrDefault();
                        Log($"雕像 / statue {s.Name}：{string.Join("/", s.Def.Variants.Select(v => v.Id))}，露出 / shown {s.Shown.Id}，拉杆 / lever {(lv == null ? "-" : lv.gameObject.activeInHierarchy ? "在 / shown" : "关 / off")}，"
                            + $"红光 / glow {(s.Glow == null ? "-" : s.Glow.activeInHierarchy ? "亮 / on" : "灭 / off")}，石像 / art {(s.MainArt != null && s.MainArt.sprite != null ? $"{s.MainArt.bounds.size.x:0.0}×{s.MainArt.bounds.size.y:0.0}" : "-")}");
                        yield return Go(sp.x - 2.5f, sp.y);
                        yield return Shot("statue-" + s.Name.Replace("GG_Statue_", ""));
                    }
                }
                // 门口的总览板：每个本作 Boss 一行，名字是我们的。
                {
                    int want = all.Sum(s => s.Def.Variants.Count);
                    Check(SummaryBoardPatch.Rows == want, $"总览板的行数 / summary board rows: {SummaryBoardPatch.Rows}/{want}");
                    BossSummaryUI? sui = Object.FindObjectsByType<BossSummaryUI>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                    if (sui != null && sui.listItemTemplate != null)
                    {
                        Transform list = sui.listItemTemplate.transform.parent;
                        IEnumerable<string> rows = Enumerable.Range(0, list.childCount).Select(i => list.GetChild(i))
                            .Where(c => c.gameObject != sui.listItemTemplate)
                            .Select(c => c.GetComponentInChildren<Text>(true)?.text ?? "-");
                        Log("总览板 / summary board: " + string.Join("，", rows.Take(10)));
                    }
                    BossSummaryBoard? board = Object.FindObjectsByType<BossSummaryBoard>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                    Transform? inspect = board != null ? board.transform.Find("Inspect") : null;
                    if (board != null && inspect != null)
                    {
                        // 照玩家的按法：站到板前按上（前作的 Inspect FSM：镜头锁过去、打开总览，取消键关上）。
                        yield return Go(board.transform.position.x + 1.5f, board.transform.position.y);
                        yield return PressUp(inspect.gameObject, "总览板 / summary board");
                        yield return new WaitForSecondsRealtime(2.5f);
                        BossSummaryUI? open = Object.FindObjectsByType<BossSummaryUI>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                        if (open != null)
                        {
                            Canvas? cv = open.GetComponentInParent<Canvas>(true);
                            CanvasGroup? cg = open.GetComponent<CanvasGroup>();
                            Log($"总览板界面 / summary ui: active {open.gameObject.activeInHierarchy}，canvas {(cv != null ? $"{cv.renderMode} cam={(cv.worldCamera != null ? cv.worldCamera.name : "-")} sort={cv.sortingLayerName}/{cv.sortingOrder}" : "-")}，alpha {(cg != null ? cg.alpha : -1f):0.00}，pos {open.transform.position}");
                            Check(open.gameObject.activeInHierarchy, "总览板打开了 / summary board opened");
                        }
                        // 总览板画在界面镜头上（前作的世界空间画布，排序层 HUD）：连界面一起截。
                        yield return Shot("summary-board", ui: true);
                        PlayMakerFSM? uiFsm = inspect.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "UI");
                        Log($"总览板的 UI FSM / summary ui fsm: {uiFsm?.ActiveStateName ?? "-"}");
                        Try("关上总览板 / close summary", () => uiFsm?.SendEvent("CANCEL"));
                        yield return Until(() => HubReady(), 8f);
                        Check(HubReady(), $"关上总览板后能动 / control back after closing the board（UI FSM {uiFsm?.ActiveStateName ?? "-"}）");
                    }
                }
                // 沿着两层每隔几尊截一张。
                for (int i = 0; i < all.Count; i += 5)
                {
                    Hk1Hall.Slot s = all[i];
                    yield return Go(s.Statue.transform.position.x - 2f, s.Statue.transform.position.y);
                    yield return Shot("statue-" + s.Name.Replace("GG_Statue_", ""));
                }

                // 4b. 前作的雕像怎么做的：几尊对比、导出原图（雕刻参考）。
                foreach (Hk1Hall.Slot s in all.Where(s => s.Name is "GG_Statue_Gruz" or "GG_Statue_MantisLords" or "GG_Statue_HollowKnight" or "GG_Statue_Uumuu" or "GG_Statue_Zote").ToList())
                {
                    yield return CompareStatue(s);
                }

                // 5. 拉杆。
                Hk1Hall.Slot? multi = all.FirstOrDefault(s => s.Def.Variants.Count > 1 && s.Statue.GetComponentInChildren<BossStatueLever>(false) != null);
                Check(multi != null, $"有拉杆的多版本雕像 / a statue with a lever: {multi?.Name ?? "-"}");
                if (multi != null && Same())
                {
                    BossStatueLever lever = multi.Statue.GetComponentInChildren<BossStatueLever>(false);
                    yield return Go(lever.transform.position.x - 1.5f, multi.Statue.transform.position.y);
                    string before = multi.Shown.Id;
                    SpriteRenderer? oldArt = multi.UsingAlt ? multi.AltArt : multi.MainArt;
                    SpriteRenderer? newArt = multi.UsingAlt ? multi.MainArt : multi.AltArt;
                    var strike = new GameObject("Godhome Tour Strike");
                    BoxCollider2D col = strike.AddComponent<BoxCollider2D>();
                    col.isTrigger = true;
                    try
                    {
                        strike.tag = "Nail Attack";
                        LeverHit.Invoke(lever, new object[] { col });
                    }
                    catch (Exception e)
                    {
                        Check(false, "敲拉杆出错 / lever strike failed: " + e.GetBaseException().Message);
                    }
                    Object.Destroy(strike);
                    // 0.10.8：石像改成直接挂在展示物体下面（Hk1Hall.Dress）。换形的 4 秒里每帧量两张石像的高度：
                    // 旧的要先沉下去再关掉，新的要从下面升上来（实测清单第 6 条：跟着前作的升降动画走，不偏、不瞬移）。
                    // oldArt / newArt 是敲之前取的（敲中的那一刻 UsingAlt 就翻过去了）。
                    float oldStart = oldArt != null ? oldArt.transform.position.y : 0f, oldLow = oldStart, newLow = float.MaxValue, drift = 0f;
                    for (float until = Time.unscaledTime + 4f; Time.unscaledTime < until;)
                    {
                        yield return null;
                        if (oldArt != null && oldArt.gameObject.activeInHierarchy)
                        {
                            oldLow = Mathf.Min(oldLow, oldArt.transform.position.y);
                            drift = Mathf.Max(drift, Mathf.Abs(oldArt.transform.position.x - multi.Statue.transform.position.x));
                        }
                        if (newArt != null && newArt.gameObject.activeInHierarchy)
                        {
                            newLow = Mathf.Min(newLow, newArt.transform.position.y);
                            drift = Mathf.Max(drift, Mathf.Abs(newArt.transform.position.x - multi.Statue.transform.position.x));
                        }
                    }
                    Check(multi.Shown.Id != before && GodhomePlugin.Instance.Records.StatueVariant.TryGetValue(multi.Def.Id, out string? recorded) && recorded == multi.Shown.Id,
                        $"拉杆换了版本 / the lever switched the version: {before} → {multi.Shown.Id}");
                    float newEnd = newArt != null ? newArt.transform.position.y : 0f;
                    Check(oldArt != null && newArt != null && oldStart - oldLow > 2f && newEnd - newLow > 2f && drift < 3f,
                        $"换形时石像跟着升降 / statues sink and rise with the swap: 旧的沉下 / old sank {oldStart - oldLow:0.0}，新的升起 / new rose {newEnd - newLow:0.0}，离雕像最远 / max x offset {drift:0.0}");
                    SpriteRenderer? shown = multi.UsingAlt ? multi.AltArt : multi.MainArt;
                    SpriteRenderer? hidden = multi.UsingAlt ? multi.MainArt : multi.AltArt;
                    Check(shown != null && shown.enabled && shown.gameObject.activeInHierarchy && shown.sprite != null
                        && shown.sprite == Sanctum.CarvedStatue(multi.Shown) && hidden != null && !hidden.gameObject.activeInHierarchy,
                        $"换形后的石像可见 / switched artwork active: {multi.Shown.Id}");
                    yield return Shot("lever-" + multi.Name.Replace("GG_Statue_", ""));
                }

                // 6. 雕像开战（照玩家的按法打开前作的挑战面板，选重织）→ 秒杀 → 回到雕像前。
                Hk1Hall.Slot? target = all.FirstOrDefault(s => s.Shown.Id == "moss_mother") ?? all.FirstOrDefault(s => s.Shown.ArenaReady);
                if (target != null && Same())
                {
                    Transform? inspect = target.Statue.transform.Find("Inspect");
                    yield return Go(target.Statue.transform.position.x - 1f, target.Statue.transform.position.y);
                    if (inspect == null)
                    {
                        Check(false, "雕像的 Inspect 找不到 / statue Inspect not found");
                    }
                    else
                    {
                        yield return PressUp(inspect.gameObject, "雕像 / statue " + target.Name);
                        BossChallengeUI? ui = null;
                        yield return Until(() => (ui = Object.FindObjectsByType<BossChallengeUI>(FindObjectsSortMode.None).FirstOrDefault(u => u.isActiveAndEnabled)) != null, 6f);
                        Check(ui != null, "前作雕像的挑战面板打开了 / hk1 statue challenge panel opened");
                        if (ui != null)
                        {
                            yield return new WaitForSecondsRealtime(1.5f);
                            Log("面板上的字 / panel texts: " + Texts(ui));
                            Check(ui.bossNameText != null && ui.bossNameText.text == target.Shown.DisplayName, $"名字是本作的 / name is ours: {ui.bossNameText?.text}");
                            yield return Shot("statue-ui", ui: true);
                            BossDef boss = target.Shown;
                            // 回来手办屋重新加载过，雕像是新的物体：先记下名字和位置。
                            string statueName = target.Name;
                            float statueX = target.Statue.transform.position.x;
                            BossChallengeUI load = ui;
                            MenuSelectable? t2 = load.tier2Button?.button;
                            Check(t2 != null && t2.interactable, $"重织按钮能按 / tier 2 button usable: {(t2 != null ? t2.name : "-")} interactable={t2 != null && t2.interactable}");
                            // 0.12.5 排查第 2 项：这一场带上灵丝束缚（手办屋的束缚台选的，开战时套上），回来要按解开后的上限重画丝轴。
                            mc.WorkshopBindings = Binding.Silk;
                            // 照玩家的按法按面板上的重织按钮（选中、按确认），不直接调 LoadBoss：
                            // EventSystem 把 Submit 发给按钮上所有的处理器（本作 MenuButton，前作按钮上的 EventTrigger → LoadBoss(1)）。
                            Try("按重织按钮 / submit the tier 2 button", () =>
                            {
                                EventSystem es = EventSystem.current;
                                es.SetSelectedGameObject(t2!.gameObject);
                                ExecuteEvents.Execute(t2.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
                            });
                            yield return Until(() => mc.State is LoomState.ToFight or LoomState.Fight, 10f);
                            mc.MarkAssisted("hk1 tour / 前作巡视");
                            yield return Until(() => mc.State == LoomState.Fight, 60f);
                            Check(mc.State == LoomState.Fight && mc.CurrentBoss == boss && mc.CurrentTier == 1, $"开战 / fight: {mc.CurrentBoss?.Id} 难度 / tier {mc.CurrentTier}（{Scene()}）");
                            bool bossScene = BossSceneController.IsBossScene;
                            Check(bossScene && BossSceneController.Instance == Arena.Controller && BossSceneController.Instance.BossLevel == 1,
                                $"场地控制器的难度档 / arena BossLevel: IsBossScene={bossScene} 是我们的 / ours={bossScene && BossSceneController.Instance == Arena.Controller} BossLevel={(bossScene ? BossSceneController.Instance.BossLevel : -1)}");
                            if (mc.State == LoomState.Fight)
                            {
                                yield return TierDamage("重织 / tier 2");
                                // 0.12.5 排查第 1、2 项：战斗里沾上蛆水、用掉丝（只剩 2 格以下，蛆水还会接着吃丝），回到雕像前要没有蛆水、丝轴和丝的数值对得上。
                                PlayerData pdFight = PlayerData.instance;
                                Check(Bindings.Has(Binding.Silk) && pdFight.CurrentSilkMax <= PantheonCatalog.Bindings.MaxSilk,
                                    $"雕像战带着灵丝束缚 / statue fight with the silk binding：Active={Bindings.Describe(Bindings.Active)}，丝上限 / silk max {pdFight.CurrentSilkMax}");
                                Try("沾上蛆水 / get maggoted", () => Hero().SetIsMaggoted(true));
                                int spend = Mathf.Max(0, pdFight.silk - 2);
                                if (spend > 0)
                                {
                                    Try("用掉丝 / spend silk", () => Hero().TakeSilk(spend));
                                }
                                yield return null;
                                yield return null;
                                int fightChunks = SpoolChunks();
                                Check(Hero().cState.isMaggoted && pdFight.silk <= 2 && fightChunks == pdFight.silk,
                                    $"战斗里沾上蛆水、丝用掉了、丝轴跟着 / maggoted in the fight, silk spent, spool follows：蛆水 / maggoted {Hero().cState.isMaggoted}，"
                                    + $"丝 / silk {pdFight.silk}/{pdFight.CurrentSilkMax}，丝轴 / spool chunks {fightChunks}");
                            }
                            yield return new WaitForSecondsRealtime(3f);
                            LogView("statue-fight");
                            yield return Shot("statue-fight");
                            yield return new WaitForSecondsRealtime(4f);
                            LogView("statue-fight-7s");
                            yield return Shot("statue-fight-7s", ui: true);
                            float until = Time.unscaledTime + 40f;
                            while (Time.unscaledTime < until && mc.State == LoomState.Fight)
                            {
                                DebugTools.KillBoss(mc, false, out _);
                                yield return new WaitForSecondsRealtime(1f);
                            }
                            Check(mc.LastResult == FightResult.Won || mc.State == LoomState.Won, $"赢了 / won: state={mc.State} result={mc.LastResult}");
                            yield return Until(HubReady, 90f);
                            string want = Hk1Lobby.ReturnGatePrefix + statueName;
                            string got = Hero().GetEntryGateName() ?? "";
                            float off = Hero().transform.position.x - statueX;
                            Check(HubReady() && Scene() == Hk1Lobby.Workshop && got == want && Mathf.Abs(off) < 4f && !PlayerData.instance.disablePause,
                                $"回到雕像前 / back at the statue: scene={Scene()} 进门 / entry {got}（预期 / expected {want}） 离雕像 / from statue {off:+0.0;-0.0} 暂停 / disablePause={PlayerData.instance.disablePause}");
                            Log($"回到雕像前的画面 / view back at the statue: {ViewInfo.HudOpaque()} {ViewInfo.GateFsms(want)}");
                            yield return new WaitForSecondsRealtime(2f);
                            yield return Shot("back-at-statue", ui: true);
                            yield return new WaitForSecondsRealtime(5f);
                            Log($"回到雕像前 7 秒 / view back at the statue +7s: {ViewInfo.HudOpaque()}");
                            yield return Shot("back-at-statue-7s", ui: true);
                            yield return new WaitForSecondsRealtime(6f);
                            Hk1Hall.Slot? again = Hk1Hall.SlotNamed(statueName);
                            Transform? inspect2 = again != null && again.Statue != null ? again.Statue.transform.Find("Inspect") : null;
                            Check(inspect2 != null && inspect2.gameObject.activeInHierarchy, $"雕像又能交互了 / the statue can be inspected again（{(again != null ? again.Shown.Id : "-")}）");
                            mc.WorkshopBindings = Binding.None;
                            PlayerData pdBack = PlayerData.instance;
                            Check(!Hero().cState.isMaggoted, $"回来没有蛆水 / no maggots after coming back：{Hero().cState.isMaggoted}");
                            // HUD 收着时丝轴对齐会推迟到它出来：先等 HUD（最多 8 秒），出来以后再等一下让推迟的那次画上。
                            yield return Until(() => GameCameras.SilentInstance != null && GameCameras.SilentInstance.IsHudVisible, 8f);
                            bool hud = GameCameras.SilentInstance != null && GameCameras.SilentInstance.IsHudVisible;
                            Check(hud, $"回来 HUD 出来了 / HUD shown after coming back：{hud}");
                            yield return new WaitForSecondsRealtime(0.5f);
                            int chunks = SpoolChunks();
                            Check(Bindings.Active == Binding.None && chunks == pdBack.silk && pdBack.silk == pdBack.CurrentSilkMax,
                                $"回来丝轴和丝对得上 / spool matches silk after coming back：丝轴 / chunks {chunks}，丝 / silk {pdBack.silk}/{pdBack.CurrentSilkMax}，束缚 / bindings {Bindings.Describe(Bindings.Active)}");
                            if (SilkSpool.Instance != null)
                            {
                                (float capHave, float capWant) = ModeController.SpoolCap(SilkSpool.Instance, pdBack);
                                Check(Mathf.Abs(capHave - capWant) < 0.001f, $"回来丝轴长度按解开束缚后的上限 / spool length matches the unbound capacity：右端 / cap x {capHave:0.000}，应为 / want {capWant:0.000}（上限 / max {pdBack.CurrentSilkMaxBasic}）");
                            }
                            yield return ClonePrompts("打完雕像回来 / after a statue fight", cancelOne: true);
                        }
                    }
                }

                // 7. 走回前厅，再去屋顶。
                if (Same() && HubReady())
                {
                    TransitionPoint? back = Object.FindObjectsByType<TransitionPoint>(FindObjectsSortMode.None).FirstOrDefault(t => t.targetScene == Hk1Lobby.Atrium);
                    Check(back != null, $"手办屋回前厅的门 / workshop door to the atrium: {back?.name ?? "-"}");
                    if (back != null)
                    {
                        // 本作的左右出口只在朝着出口走时才切场景（TransitionPoint.TryDoTransition 看 localScale.x），
                        // 回来时大黄蜂朝右，先转向出口再站过去。
                        HeroController? hc = HeroController.instance;
                        if (hc != null)
                        {
                            if (back.GetGatePosition() == GlobalEnums.GatePosition.left) hc.FaceLeft();
                            else if (back.GetGatePosition() == GlobalEnums.GatePosition.right) hc.FaceRight();
                        }
                        Sanctum.StandAt(Hero(), back.transform.position.x, back.transform.position.y - 1f);
                        yield return Until(() => Scene() == Hk1Lobby.Atrium && HubReady(), 60f);
                        Check(Scene() == Hk1Lobby.Atrium && HubReady(), $"走回前厅 / walked back to the atrium: {Where()}");
                    }
                }
            }
            // 0.10.6 实测清单第 7 条：在神居地图掉出边界后复活了却动不了，按一次 Esc 才好。照玩家：把人放到前厅最底下以外，
            // 看是谁让人复活（危险复活、转场还是没人管）、复活后能不能操作。没人管就把人放回原处接着巡视。
            if (Same() && HubReady() && Scene() == Hk1Lobby.Atrium)
            {
                HeroController h = Hero();
                Vector3 back = h.transform.position;
                string Flags() => $"input={h.acceptingInput} relinquished={h.controlReqlinquished} enterWithoutInput={h.enterWithoutInput} "
                    + $"hazardDeath={h.cState.hazardDeath} hazardRespawning={h.cState.hazardRespawning} transitioning={h.cState.transitioning} "
                    + $"blocked={h.IsInputBlocked()} 游戏状态 / game state {GameManager.instance.GameState} timeScale {Time.timeScale:0.##}";
                Log($"掉出边界前 / before falling out: {Where()}，场景大小 / scene size {GameManager.instance.sceneWidth:0}×{GameManager.instance.sceneHeight:0}，{Flags()}");
                h.transform.position = new Vector3(back.x, -20f, back.z);
                Physics2D.SyncTransforms();
                float t0 = Time.unscaledTime;
                bool hazard = false;
                string firstSeen = "";
                while (Time.unscaledTime - t0 < 15f && Same() && Scene() == Hk1Lobby.Atrium)
                {
                    if (!hazard && (h.cState.hazardDeath || h.cState.hazardRespawning))
                    {
                        hazard = true;
                        firstSeen = $"{Time.unscaledTime - t0:0.0}s {Where()}";
                    }
                    if (!h.cState.hazardDeath && !h.cState.hazardRespawning && !h.cState.transitioning && !GameManager.instance.IsInSceneTransition
                        && h.transform.position.y > 0f && Time.unscaledTime - t0 > 1f)
                    {
                        break;
                    }
                    yield return null;
                }
                Log($"掉出边界 / fell out: 危险复活 / hazard respawn {hazard}（{(firstSeen.Length > 0 ? firstSeen : "-")}），现在 / now {Where()}，{Flags()}");
                // 0.10.7 巡视：掉出去以后游戏把人从前厅入口重新送进前厅（不是危险复活），进来一直不接输入。看门狗（Hk1Lobby.InputWatch）2 秒接上。
                bool back2 = h.transform.position.y > 0f;
                if ((hazard || back2) && Scene() == Hk1Lobby.Atrium)
                {
                    yield return Until(() => h.acceptingInput && !h.controlReqlinquished, 4f);
                    Check(h.acceptingInput && !h.controlReqlinquished, $"掉出边界回来后能操作 / control after coming back from out of bounds: {Where()}，{Flags()}");
                    yield return Shot("fell-out-back");
                }
                else if (Scene() == Hk1Lobby.Atrium)
                {
                    Log("掉出边界没人管，放回原处 / nothing respawned the hero; putting her back");
                    Sanctum.StandAt(h, back.x, back.y - 1f);
                    yield return new WaitForSecondsRealtime(1.5f);
                }
            }
            if (Same() && HubReady() && Scene() == Hk1Lobby.Atrium)
            {
                // 去屋顶的出口（top2）照前作要第五扇门开了才在：按我们的开门条件（p5 要先完成 p1～p4）。
                // 巡视期间 Hk1Doors.DebugFinalOpen 当它开着（玩家一到四门都通关后的样子）；屋顶那扇门的样子仍按真实记录。
                bool finalOpen = Hk1Doors.Unlocked(Hk1Doors.FinalDoor);
                PantheonDef? p5 = PantheonCatalog.Find("p5");
                bool p5Open = p5 != null && ModeController.PantheonUnlocked(p5);
                TransitionPoint? up = Object.FindObjectsByType<TransitionPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "top2");
                Check(up != null && up.gameObject.activeInHierarchy == finalOpen,
                    $"去屋顶的出口 / roof exit top2: {(up != null ? (up.gameObject.activeInHierarchy ? "开着 / open" : "关着 / closed") : "-")}（第五扇门 / final door {(finalOpen ? "开 / unlocked" : "锁 / locked")}）");
                Log("去屋顶的出口 / roof exits: " + RoofExits());
                yield return new WaitForSecondsRealtime(1f);
                if (up != null && up.gameObject.activeInHierarchy)
                {
                    // 0.10.6 玩家报：一到四门都通关后在前厅顶上往上跳，画面上去了却不切场景。以前这里直接把人放进 top2 的触发区，玩家那条路没走过。
                    // 照玩家：先站到出口正下方能站的地方截图；再从出口下沿往上跳进去（真实物理，走 TransitionPoint 的 OnTriggerEnter2D → TryDoTransition）。
                    yield return RoofLever();
                    yield return JumpInto(up);
                    if (Scene() != Hk1Lobby.Roof && !GameManager.instance.IsInSceneTransition && Same())
                    {
                        Log("往上跳进出口没有切场景，直接转场去屋顶接着看 / jumping into top2 did not change scene; transitioning to the roof to go on");
                        Try("去屋顶 / to the roof", () => GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo
                        {
                            SceneName = Hk1Lobby.Roof,
                            EntryGateName = "bot2",
                            PreventCameraFadeOut = false,
                            WaitForSceneTransitionCameraFade = true,
                            Visualization = GameManager.SceneLoadVisualizations.Default,
                        }));
                    }
                }
                else
                {
                    // 没开：直接转场过去看看屋顶（调试，玩家走不到）。
                    Log("第五扇门没开，直接转场去屋顶看 / final door locked; transitioning straight to the roof to look");
                    Try("去屋顶 / to the roof", () => GameManager.instance.BeginSceneTransition(new GameManager.SceneLoadInfo
                    {
                        SceneName = Hk1Lobby.Roof,
                        EntryGateName = "bot2",
                        PreventCameraFadeOut = false,
                        WaitForSceneTransitionCameraFade = true,
                        Visualization = GameManager.SceneLoadVisualizations.Default,
                    }));
                }
                yield return Until(() => Scene() == Hk1Lobby.Roof && HubReady(), 60f);
                Check(Scene() == Hk1Lobby.Roof && HubReady(), $"到了屋顶 / on the roof: {Where()} state={mc.State}");
                if (Scene() == Hk1Lobby.Roof)
                {
                    yield return Shot("roof-arrive");
                    BossSequenceDoor? fifth = Object.FindObjectsByType<BossSequenceDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(d => Hk1Doors.DefOf(d) != null);
                    Check(fifth != null && Hk1Doors.DefOf(fifth)!.Id == "p5", $"第五扇门 / fifth door: {fifth?.name ?? "-"}");
                    if (fifth != null)
                    {
                        bool lockShown = fifth.lockSet != null && fifth.lockSet.activeSelf;
                        Check(lockShown != p5Open, $"第五扇门的样子 / fifth door state: 锁 / lock set {lockShown}（记录里 / recorded {(p5Open ? "开 / unlocked" : "锁 / locked")}）");
                        yield return Go(fifth.transform.position.x - 2f, fifth.transform.position.y - 1f);
                        yield return Shot("door-p5");
                    }
                }
            }

            // 前厅去屋顶的两个出口（top1、top2）：开没开、碰撞体、目的地、正下方的地面、出口到地面之间挡着的地形，父物体的开关。
            string RoofExits()
            {
                var sb = new StringBuilder();
                sb.Append($"转场被挡 / IsTransitionBlocked={TransitionPoint.IsTransitionBlocked}，游戏状态 / game state {GameManager.instance.GameState}；");
                foreach (TransitionPoint t in Object.FindObjectsByType<TransitionPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(t => t.gameObject.scene.name == Hk1Lobby.Atrium && t.name.StartsWith("top", StringComparison.Ordinal)))
                {
                    Vector3 p = t.transform.position;
                    Collider2D? c = t.GetComponent<Collider2D>();
                    sb.Append($" ‖ {t.name}：开着 / active {t.gameObject.activeInHierarchy}（自己 / self {t.gameObject.activeSelf}，组件 / enabled {t.enabled}）pos ({p.x:0.0}, {p.y:0.0}) → {t.targetScene}@{t.entryPoint}，方向 / gate {t.GetGatePosition()}，门 / door {t.isADoor}，layer {t.gameObject.layer}；");
                    string chain = "";
                    for (Transform? x = t.transform.parent; x != null; x = x.parent)
                    {
                        chain += (chain.Length > 0 ? " < " : "") + x.name + (x.gameObject.activeSelf ? "" : "(off)");
                    }
                    sb.Append($"父物体 / parents {(chain.Length > 0 ? chain : "-")}；");
                    if (c == null)
                    {
                        sb.Append("没有碰撞体 / no collider");
                        continue;
                    }
                    Bounds bb = c.bounds;
                    sb.Append($"{c.GetType().Name} enabled={c.enabled} trigger={c.isTrigger} 范围 / bounds ({bb.min.x:0.0}, {bb.min.y:0.0})~({bb.max.x:0.0}, {bb.max.y:0.0})；");
                    RaycastHit2D down = Physics2D.Raycast(new Vector2(bb.center.x, bb.min.y - 0.1f), Vector2.down, 80f, 1 << 8);
                    if (down.collider == null)
                    {
                        sb.Append("正下方 80 格内没有地面 / no ground within 80 below");
                        continue;
                    }
                    sb.Append($"正下方的地面 / ground below {down.collider.name} y {down.point.y:0.0}（离出口下沿 / gap to the exit {down.distance:0.0}）；");
                    Collider2D[] between = Physics2D.OverlapAreaAll(new Vector2(bb.min.x - 4f, down.point.y + 0.5f), new Vector2(bb.max.x + 4f, bb.min.y), 1 << 8);
                    sb.Append($"中间的地形 / terrain in between {between.Length}：" + string.Join("，", between.Take(12).Select(o =>
                        $"{o.name}{(o.isTrigger ? "(trigger)" : "")}{(o.usedByEffector ? "(effector)" : "")} ({o.bounds.min.x:0.0}, {o.bounds.min.y:0.0})~({o.bounds.max.x:0.0}, {o.bounds.max.y:0.0})")));
                }
                return sb.ToString();
            }

            // 0.10.6：第五扇门开了以后，前厅顶上还有一片叶子（gg_atrium_hidden_path/top_leaves_closed，带 Roof 碰撞体，x 122～171、y 73～98）
            // 挡着 top2（第一次跳 top2 没切场景就是撞在它上面）。前作的开法（离线读 level424）：门顶动画 Unlocked 只让拉杆 gg_roof_lever 出来，
            // 要用骨钉敲它（Switch Control：ReceivedDamage → NAIL HIT → Check If Nail 读攻击者的 damages_enemy → In Range → Hit → Open），
            // 再给隐藏通道发 OPEN（Roar → Smash → Open，关掉叶子）。照玩家：站到拉杆左边、朝它真的挥一刀，看叶子关没关。FSM 写到 roof-fsm.txt。
            IEnumerator RoofLever()
            {
                Scene atrium = SceneManager.GetSceneByName(Hk1Lobby.Atrium);
                GameObject? Root(string n) => atrium.IsValid() ? atrium.GetRootGameObjects().FirstOrDefault(r => r.name == n) : null;
                Transform? lever = Root("gg_roof_door_pieces")?.transform.Find("GG_door_caps/gg_roof_lever");
                Transform? hidden = Root("gg_atrium_hidden_path")?.transform;
                Transform? leaves = hidden != null ? hidden.Find("top_leaves_closed") : null;
                string FsmsOf(Transform? t) => t == null ? "-" : string.Join(",", t.GetComponents<PlayMakerFSM>().Select(f => $"{f.FsmName}@{f.ActiveStateName}"));
                string State() => $"拉杆 / lever {(lever == null ? "-" : lever.gameObject.activeInHierarchy ? "在 / shown" : "不在 / hidden")} {FsmsOf(lever)}，"
                    + $"通道 / path {FsmsOf(hidden)}，叶子 / leaves {(leaves == null ? "-" : leaves.gameObject.activeInHierarchy ? "关着 / closed" : "开了 / open")}";
                Log("屋顶机关 / roof mechanism: " + State());
                var sb = new StringBuilder();
                foreach (Transform t in new[] { lever, hidden }.Where(t => t != null).Cast<Transform>())
                {
                    foreach (PlayMakerFSM f in t.GetComponentsInChildren<PlayMakerFSM>(true))
                    {
                        FsmDump.Write(f, sb);
                    }
                }
                File.WriteAllText(Path.Combine(dir, "roof-fsm.txt"), sb.ToString());
                if (lever == null || leaves == null || !lever.gameObject.activeInHierarchy || !leaves.gameObject.activeInHierarchy)
                {
                    Check(leaves == null || !leaves.gameObject.activeInHierarchy, "第五扇门开了，拉杆出来了 / the roof lever shows when the fifth door is open: " + State());
                    yield break;
                }
                yield return Go(lever.position.x - 1.5f, lever.position.y);
                HeroController h = Hero();
                h.FaceRight();
                yield return Shot("roof-lever");
                for (int n = 0; n < 3 && leaves.gameObject.activeInHierarchy; n++)
                {
                    Try("挥刀 / slash", () => HeroAttack.Invoke(h, new object[] { AttackDirection.normal }));
                    yield return new WaitForSecondsRealtime(0.8f);
                    Log($"挥刀 / slash {n + 1}：{Where()}，{State()}");
                }
                yield return Until(() => !leaves.gameObject.activeInHierarchy, 8f);
                Check(!leaves.gameObject.activeInHierarchy, "敲拉杆打开去屋顶的路 / striking the roof lever opens the way up: " + State());
                yield return Shot("roof-lever-after");
            }

            // 照玩家进出口：站到 top2 正下方的地面截图；再放到出口下沿往下 1.5 格、给往上的速度，看触发区收没收到、切没切场景。
            IEnumerator JumpInto(TransitionPoint up)
            {
                Collider2D? c = up.GetComponent<Collider2D>();
                HeroController h = Hero();
                if (c == null || h == null)
                {
                    Check(false, "top2 没有碰撞体 / top2 has no collider");
                    yield break;
                }
                Bounds bb = c.bounds;
                RaycastHit2D down = Physics2D.Raycast(new Vector2(bb.center.x, bb.min.y - 0.1f), Vector2.down, 80f, 1 << 8);
                if (down.collider != null)
                {
                    Sanctum.StandAt(h, bb.center.x, down.point.y);
                    yield return new WaitForSecondsRealtime(1.5f);
                    yield return Shot("roof-exit-below");
                }
                Collider2D? heroCol = h.GetComponent<Collider2D>();
                float half = heroCol != null ? heroCol.bounds.extents.y : 1f;
                Sanctum.StandAt(h, bb.center.x, bb.min.y - 1.5f - 2f * half);
                if (h.Body != null)
                {
                    h.Body.linearVelocity = new Vector2(0f, 20f);
                }
                Log($"从出口下沿往上跳 / jumping up into top2 from below: {Where()}，能操作 / input {h.acceptingInput}，过场移动 / cutscene movement {h.cState.isInCutsceneMovement}，后坐 / recoiling {h.cState.recoiling}，缚丝 / binding {h.cState.isBinding}"
                    + $"；主角碰撞体 / hero collider {(heroCol != null ? $"{heroCol.name} layer {heroCol.gameObject.layer}，和出口那层碰不碰 / collides with layer {up.gameObject.layer} {!Physics2D.GetIgnoreLayerCollision(heroCol.gameObject.layer, up.gameObject.layer)}" : "-")}"
                    + $"；出口 / gate gm {(Traverse.Create(up).Field("gm").GetValue() != null ? "有 / set" : "没有 / null")}，activated {Traverse.Create(up).Field("activated").GetValue()}");
                float t0 = Time.unscaledTime;
                float highest = h.transform.position.y;
                float top = heroCol != null ? heroCol.bounds.max.y : highest;
                bool touched = false;
                TopGateTrace.Calls = 0;
                while (Time.unscaledTime - t0 < 3f && Scene() == Hk1Lobby.Atrium && !GameManager.instance.IsInSceneTransition)
                {
                    highest = Mathf.Max(highest, Hero().transform.position.y);
                    if (heroCol != null)
                    {
                        top = Mathf.Max(top, heroCol.bounds.max.y);
                        // 只比 x、y（Bounds.Intersects 连 z 也比，2D 碰撞体 z 不同就总是 false）。
                        Bounds gb = c.bounds, hb = heroCol.bounds;
                        touched |= c.IsTouching(heroCol) || (hb.min.x <= gb.max.x && hb.max.x >= gb.min.x && hb.min.y <= gb.max.y && hb.max.y >= gb.min.y);
                    }
                    yield return null;
                }
                bool went = GameManager.instance.IsInSceneTransition || Scene() == Hk1Lobby.Roof;
                Check(went, $"往上跳进 top2 切场景 / jumping into top2 starts the scene change: 切了 / transitioning {went}，最高 / highest y {highest:0.0}，碰撞体顶 / collider top {top:0.0}（出口下沿 / exit bottom {bb.min.y:0.0}），"
                    + $"碰到出口 / overlapped the gate {touched}，出口收到的调用 / gate trigger calls {TopGateTrace.Calls}，{Where()}");
                if (!went)
                {
                    yield return Shot("roof-exit-stuck");
                }
            }

            // 重织下挨打翻倍（前作 HeroController.TakeDamage，特殊伤害靠 TierSpecialDamagePatch）：关掉自检的调试无敌、回满血，
            // 打一下 1 点普通伤害、一下 1 点特殊伤害（TakeQuickDamage，失落的蕾丝、魅影等的招走这条），各应少 2 血。
            IEnumerator TierDamage(string label)
            {
                HeroController h = Hero();
                PlayerData pd = PlayerData.instance;
                DebugTools.AllowHeroDamage = true;
                try
                {
                    yield return Until(() => CheatManager.Invincibility == CheatManager.InvincibilityStates.Off && h.CanTakeDamage(), 8f);
                    h.MaxHealth();
                    int before = pd.health + pd.healthBlue;
                    var dummy = new GameObject("Godhome Tour Hit");
                    dummy.transform.position = h.transform.position + Vector3.right;
                    Try($"{label}：打 1 点 / hit for 1", () => h.TakeDamage(dummy, CollisionSide.other, 1, HazardType.ENEMY));
                    Object.Destroy(dummy);
                    int after = pd.health + pd.healthBlue;
                    Check(before - after == 2, $"{label} 伤害翻倍 / double damage: 血 / health {before} → {after}（预期少 2 / expected to lose 2）invincibility={CheatManager.Invincibility}");
                    h.MaxHealth();
                    before = pd.health + pd.healthBlue;
                    Try($"{label}：特殊伤害 1 点 / TakeQuickDamage(1)", () => h.TakeQuickDamage(1, true));
                    after = pd.health + pd.healthBlue;
                    Check(before - after == 2, $"{label} 特殊伤害翻倍 / double special damage: 血 / health {before} → {after}（预期少 2 / expected to lose 2）");
                    h.MaxHealth();
                }
                finally
                {
                    DebugTools.AllowHeroDamage = false;
                }
            }

            // 7b. 0.12.6 玩家反馈“原罪者打回来白屏”：原初罪者、黑寡妇倒下以后的演出用 Custom Fade 把整屏盖上（本来接着去记忆场景）。
            //     雕像开的战回到手办屋，回程门自己淡入，以前只认黑幕（Scene Fade Out），白幕一直盖着（Hk1FadeSceneIn.Covered）。
            //     打完回到雕像前，看到场那一刻盖没盖着、3 秒后 Screen Fader 掀开了没有、人能不能动。
            foreach (string coverId in new[] { "first_sinner", "widow" })
            {
                BossDef? coverBoss = BossCatalog.Find(coverId);
                string? coverStatue = coverBoss != null ? Hk1Hall.StatueOf(coverBoss) : null;
                if (!Same() || !HubReady() || coverBoss == null || coverStatue == null)
                {
                    Check(false, $"雕像战（看回来的白幕）开不了 / cannot start the statue fight for the cover check: {coverId} same={Same()} hub={HubReady()} statue={coverStatue ?? "-"}");
                    continue;
                }
                Hk1FadeSceneIn.Last = null;
                Try($"雕像开战 / StartFight({coverId}, statue)", () => mc.StartFight(coverBoss, 0, coverStatue));
                mc.MarkAssisted("hk1 tour / 前作巡视");
                yield return Until(() => mc.State == LoomState.Fight, 60f);
                Check(mc.State == LoomState.Fight && mc.CurrentBoss == coverBoss, $"雕像开战（看回来的白幕）/ statue fight for the cover check: {mc.CurrentBoss?.Id}（{Scene()}）");
                if (mc.State != LoomState.Fight)
                {
                    continue;
                }
                yield return new WaitForSecondsRealtime(2f);
                float coverUntil = Time.unscaledTime + 40f;
                while (Time.unscaledTime < coverUntil && mc.State == LoomState.Fight)
                {
                    DebugTools.KillBoss(mc, false, out _);
                    yield return new WaitForSecondsRealtime(1f);
                }
                Check(mc.LastResult == FightResult.Won || mc.State == LoomState.Won, $"{coverId} 赢了 / won: state={mc.State} result={mc.LastResult}");
                if (coverId == "first_sinner")
                {
                    // 原初罪者倒下后换成尸体（Corpse First Weaver），尸体的 Death FSM 在 Blow 用 ScreenFader 把整屏淡白，本来接着去记忆场景。
                    // 这一下落在加载途中（转场的黑幕之后）就是玩家说的白屏；尸体的 FSM 有时在加载完之前又淡回透明，所以时有时无
                    // （第三次实测追踪到：Corpse First Weaver(Clone)|Death[Blow]，黑幕后 0.66 秒）。
                    // 为了每次都复现：转场的黑幕开始以后照它的 Blow 淡白一次（同样的白色、0.05 秒），看加载途中白幕真的盖上了。
                    string arena = Scene();
                    bool forced = false;
                    bool sawWhite = false;
                    bool seenFadeOut = false;
                    int refades = 0;
                    float whiteUntil = Time.unscaledTime + 30f;
                    while (Time.unscaledTime < whiteUntil && Scene() == arena && Same())
                    {
                        PlayMakerFSM? sf = GameManager.instance != null ? GameManager.instance.screenFader_fsm : null;
                        if (mc.State == LoomState.ToLobby && sf != null && sf.ActiveStateName == "Scene Fade Out")
                        {
                            seenFadeOut = true;
                            if (!forced)
                            {
                                forced = true;
                                Log("转场的黑幕开始了，照原初罪者尸体的 Blow 淡白 / transition fade-out started; doing the corpse's Blow white fade");
                                Try("照原初罪者尸体的 Blow 淡白 / the corpse's white fade", () => ScreenFaderUtils.Fade(new Color(1f, 1f, 1f, 0f), Color.white, 0.05f));
                            }
                        }
                        HutongGames.PlayMaker.FsmColor? endColour = sf != null ? sf.FsmVariables.FindFsmColor("End Colour") : null;
                        // 前两次实测到场时目标已经是透明（加载完之前有人又淡回去了）：离开战场之前白幕被淡掉就再淡白，
                        // 照最坏的情况（白幕一直留到加载完）复现，每次都一样。
                        if (forced && refades < 20 && sf != null && sf.ActiveStateName == "Custom Fade" && endColour != null && endColour.Value.a < 0.99f)
                        {
                            if (++refades <= 3)
                            {
                                Log($"白幕被淡掉了（目标 / target {endColour.Value}），再淡白 / the white was faded out; fading to white again");
                            }
                            Try("再淡白 / white fade again", () => ScreenFaderUtils.Fade(ScreenFaderUtils.GetColour(), Color.white, 0.05f));
                        }
                        // 只算转场的黑幕之后来的白幕（先白后黑的话到场停在 Scene Fade Out，以前也会淡入）。
                        if (seenFadeOut && sf != null && sf.ActiveStateName == "Custom Fade" && endColour != null && endColour.Value.a > 0.99f && endColour.Value.r > 0.9f)
                        {
                            sawWhite = true;
                        }
                        yield return null;
                    }
                    Check(sawWhite, $"转场黑幕之后白幕盖上了 / white fade came after the transition fade-out：照尸体淡白 / forced {forced}，看到黑幕 / saw fade-out {seenFadeOut}，再淡白 / re-faded {refades}");
                }
                yield return Until(() => HubReady() && Scene() == Hk1Lobby.Workshop, 90f);
                string coverGate = Hk1Lobby.ReturnGatePrefix + coverStatue;
                Check(HubReady() && Scene() == Hk1Lobby.Workshop && Hero().GetEntryGateName() == coverGate,
                    $"{coverId} 打完回到雕像前 / back at the statue: {Where()} 进门 / entry {Hero().GetEntryGateName()}（预期 / expected {coverGate}）");
                // 回程门淡入那一刻（Hk1FadeSceneIn.FadeInIfDark）的淡入淡出状态：原初罪者要停在白幕上（复现了玩家的情况）。
                (string Who, string Fader, bool FadedIn)? gateFade = Hk1FadeSceneIn.Last;
                string gateFadeText = gateFade is { } gf ? $"{gf.Who}：{gf.Fader}，补了淡入 / faded in {gf.FadedIn}" : "-";
                if (coverId == "first_sinner")
                {
                    Check(gateFade is { } g1 && g1.Who.Contains(coverGate) && g1.Fader.StartsWith("Custom Fade", StringComparison.Ordinal) && g1.Fader.EndsWith("a=1.00", StringComparison.Ordinal),
                        $"{coverId} 到场那一刻整屏是白幕（复现了玩家的情况）/ screen white when arriving (reproduced)：{gateFadeText}");
                }
                else
                {
                    Log($"{coverId} 回程门淡入时 / at the return gate fade-in：{gateFadeText}");
                }
                // 回程门的淡入、到场的兜底（0.3 秒起）都过了再看。
                yield return new WaitForSecondsRealtime(3f);
                GameManager? gmCover = GameManager.instance;
                string coverFader = "-";
                bool covered = gmCover != null && Hk1FadeSceneIn.Covered(gmCover, out coverFader);
                float coverAlpha = -1f;
                try { coverAlpha = ScreenFaderUtils.GetColour().a; } catch { }
                Log($"{coverId} 回来的画面 / view back at the statue: {ViewInfo.HudOpaque()}");
                Check(!covered && coverAlpha >= 0f && coverAlpha < 0.05f && Hero().acceptingInput && !Hero().controlReqlinquished && !PlayerData.instance.disablePause,
                    $"{coverId} 回来整屏没被盖着、能动 / screen uncovered and hero free after coming back：淡入淡出 / fader {coverFader}，"
                    + $"Screen Fader 不透明度 / alpha {coverAlpha:0.00}，input={Hero().acceptingInput} relinquished={Hero().controlReqlinquished} disablePause={PlayerData.instance.disablePause}");
                yield return Shot("cover-back-" + coverId, ui: true);
            }

            // 8. 战斗中死亡，照前作：雕像的战斗里死了回到雕像前，万神殿里死了回到门前。
            //    游戏按存档里的复活点（本作的长椅）预加载、发复活转场，我们改道去雕像、门前的复活点（Codex 审查：不能卡在加载里）。
            IEnumerator DieAndCheck(string label, string wantScene, string wantMarker)
            {
                yield return new WaitForSecondsRealtime(3f);
                // 等的这几秒里回了标题、读了别的档、关了调试、没在打这场：不打（Codex 审查：巡视不能碰别的存档）。
                if (!Same() || !Hk1Lobby.Active || mc.State is not (LoomState.Fight or LoomState.Won))
                {
                    Check(false, $"{label}：条件变了，不打死 / conditions changed, not killing: same={Same()} state={mc.State}");
                    yield break;
                }
                DebugTools.AllowHeroDamage = true;
                HeroController h = Hero();
                yield return Until(() => h.CanTakeDamage(), 8f);
                if (!Same() || mc.State is not (LoomState.Fight or LoomState.Won))
                {
                    DebugTools.AllowHeroDamage = false;
                    Check(false, $"{label}：条件变了，不打死 / conditions changed, not killing: same={Same()} state={mc.State}");
                    yield break;
                }
                var dummy = new GameObject("Godhome Tour Hit");
                dummy.transform.position = h.transform.position + Vector3.right;
                Log($"{label} 挨打前 / before the hit: canTakeDamage={h.CanTakeDamage()} health={PlayerData.instance.health}");
                Try("打死大黄蜂 / kill the hero", () => h.TakeDamage(dummy, CollisionSide.other, 99, HazardType.ENEMY));
                Object.Destroy(dummy);
                yield return new WaitForSecondsRealtime(0.5f);
                Log($"{label} 挨打后 / after the hit: dead={h.cState.dead} health={PlayerData.instance.health} state={mc.State}");
                float t0 = Time.unscaledTime;
                yield return Until(() => Scene() == wantScene && HubReady(), 90f);
                DebugTools.AllowHeroDamage = false;
                PlayerData pdd = PlayerData.instance;
                GameObject? m2 = Scene() == wantScene ? SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == wantMarker) : null;
                float dm = m2 != null ? Vector2.Distance(m2.transform.position, Hero().transform.position) : -1f;
                Check(Scene() == wantScene && HubReady() && dm >= 0f && dm < 3f,
                    $"{label}：死后回到 / woke at {wantMarker}: {Where()} state={mc.State} 离复活点 / from marker {dm:0.0}，用时 / took {Time.unscaledTime - t0:0.0}s，加载中 / loading={GameManager.instance.IsInSceneTransition}");
                Check(!Hk1Lobby.IsHub(pdd.respawnScene) && string.IsNullOrEmpty(pdd.tempRespawnScene) && !Hk1Lobby.IsHub(pdd.nonLethalRespawnScene ?? ""),
                    $"{label}：死后的复活点 / respawn after dying: {pdd.respawnScene}@{pdd.respawnMarkerName} temp={pdd.tempRespawnScene ?? "-"}@{pdd.tempRespawnMarker ?? "-"} non-lethal={pdd.nonLethalRespawnScene ?? "-"}@{pdd.nonLethalRespawnMarker ?? "-"}");
                yield return new WaitForSecondsRealtime(1f);
                Log($"死后的画面 / view after death ({label}): {ViewInfo.HudOpaque()}"); yield return Shot("after-death-" + label, ui: true);
            }
            BossDef? victim = BossCatalog.Find("moss_mother");
            string? victimStatue = victim != null ? Hk1Hall.StatueOf(victim) : null;
            if (Same() && HubReady() && victim != null && victimStatue != null)
            {
                Try("雕像开战 / StartFight(moss_mother, statue)", () => mc.StartFight(victim, 0, victimStatue));
                mc.MarkAssisted("hk1 tour / 前作巡视");
                yield return Until(() => mc.State == LoomState.Fight, 60f);
                Check(mc.State == LoomState.Fight && mc.CurrentBoss == victim, $"雕像开战（要死一次）/ statue fight to die in: {mc.CurrentBoss?.Id}（{Scene()}）");
                if (mc.State == LoomState.Fight)
                {
                    yield return DieAndCheck("statue", Hk1Lobby.Workshop, Hk1Lobby.DeathReturnPrefix + victimStatue);
                }
            }
            PantheonDef? pDie = PantheonCatalog.Find("p1");
            if (Same() && HubReady() && pDie != null)
            {
                Try("万神殿开战 / StartPantheon(p1)", () => mc.StartPantheon(pDie, Binding.None));
                mc.MarkAssisted("hk1 tour / 前作巡视");
                yield return Until(() => mc.State == LoomState.Fight, 60f);
                Check(mc.State == LoomState.Fight && mc.Run?.Def == pDie, $"万神殿开战（要死一次）/ pantheon fight to die in: {mc.CurrentBoss?.Id}（{Scene()}）");
                if (mc.State == LoomState.Fight)
                {
                    yield return DieAndCheck("pantheon", Hk1Lobby.Atrium, Hk1Lobby.DeathReturnPrefix + ModeController.DoorSpot("p1"));
                }
            }
            completed = true;
        }
        finally
        {
            Running = false;
            Hk1Doors.DebugFinalOpen = false;
            DebugTools.AllowHeroDamage = false;
            string result = !completed ? $"没跑完 / incomplete（{fails} 项没通过 / failed）" : fails == 0 ? "全部通过 / all passed" : fails + " 项没通过 / failed";
            lines.Insert(3, $"- 结果 / result: {result}");
            File.WriteAllText(report, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            GodhomePlugin.Log.LogInfo($"[Godhome] 前作巡视结束 / hk1 tour finished ({result}): {report}");
        }
        if (GodhomeConfig.DebugQuitAfterSelfTest.Value && Same())
        {
            yield return new WaitForSecondsRealtime(5f);
            // 等的 5 秒里关了调试、取消了退出、换了档：不退（Codex 审计 0.10.3 D04）。
            if (GodhomeConfig.DebugQuitAfterSelfTest.Value && Same())
            {
                GodhomePlugin.Log.LogInfo("[Godhome] 前作巡视后退出游戏 / quitting after the hk1 tour");
                Application.Quit();
            }
        }
    }
}

/// <summary>
/// [调试] 前作巡视期间，前作场景里朝上的出口（top1、top2）收到的 OnTriggerEnter2D / TryDoTransition：
/// 谁进来、那一刻游戏状态、主角的后坐 / 过场移动 / 缚丝，查“跳进 top2 不切场景”（0.10.6 玩家报）。每个出口每秒最多记一次。
/// </summary>
[HarmonyPatch(typeof(TransitionPoint), "TryDoTransition")]
internal static class TopGateTrace
{
    internal static int Calls;
    private static float next;

    private static void Prefix(TransitionPoint __instance, Collider2D heroCollider)
    {
        if (!Hk1Tour.Running || __instance == null || !__instance.name.StartsWith("top", StringComparison.Ordinal))
        {
            return;
        }
        Calls++;
        if (Time.unscaledTime < next)
        {
            return;
        }
        next = Time.unscaledTime + 1f;
        GameManager gm = GameManager.instance;
        HeroController h = HeroController.instance;
        GodhomePlugin.Log.LogInfo($"[Godhome]   出口触发 / gate trigger {__instance.name}：{(heroCollider != null ? $"{heroCollider.name} layer {heroCollider.gameObject.layer}" : "-")}，"
            + $"gm {(Traverse.Create(__instance).Field("gm").GetValue() != null ? "有 / set" : "没有 / null")}，状态 / state {gm?.GameState}，被挡 / blocked {TransitionPoint.IsTransitionBlocked}，"
            + $"后坐 / recoiling {h?.cState.recoiling}，过场移动 / cutscene {h?.cState.isInCutsceneMovement}，缚丝 / binding {h?.cState.isBinding}，"
            + $"目的地 / target {__instance.targetScene}@{__instance.entryPoint}");
    }
}
