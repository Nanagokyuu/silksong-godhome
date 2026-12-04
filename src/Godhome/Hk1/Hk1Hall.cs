using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Godhome;

/// <summary>
/// [Godhome] 前作的手办屋（GG_Workshop）：36 尊前作雕像用前作自己的代码（BossStatue 的拉杆换版、雕像沉下升起的动画、
/// 奖牌、BossChallengeUI 的三档挑战面板），放的是本作的 Boss（data/hk1.json）。
/// 改动都在补丁里（Hk1Patches）：雕像的完成情况读我们的记录，挑战面板显示本作的名字，选好难度走我们的开战流程；
/// 雕像的画换成本作 Boss 雕成的石像（和织忆圣所同一套 StatueCarver）。
/// </summary>
internal static class Hk1Hall
{
    /// <summary>
    /// 下层的展位，从左到右（前作雕像的名字，去掉 GG_Statue_）。Godhome_ 开头的是照 Template 复制出来的
    /// （0.10.6 实测清单：推杆只切同一个 Boss 的形态，拆开 7 对合并以后前作的 36 尊不够）。
    /// 回程门、战斗记录、死亡复活点都按雕像名找，所以复制品沿用 0.10.7 的名字：名字里的数字是当时的 x 坐标，和现在的位置无关。
    /// （x 249.9 的 GG_Statue_Knight 只是摆设，没有 BossStatue，用不上。）
    /// </summary>
    private static readonly string[] Lower =
    {
        "Gruz", "Vengefly", "Mawlek", "FalseKnight", "Hornet", "MegaMossCharger", "Flukemarm", "MantisLords", "Oblobbles",
        "HiveKnight", "Vessel", "Nosk", "Collector", "GodTamer", "CrystalGuardian", "Uumuu", "TraitorLord", "GreyPrince",
        "Godhome_L205", "Godhome_L217", "Godhome_L226", "Godhome_L234",
    };

    /// <summary>上层，从左到右。</summary>
    private static readonly string[] Upper =
    {
        "Mage_Knight", "SoulMaster", "Defender", "Godhome_U65", "WatcherKnights", "NoEyes", "Marmu", "Xero", "Markoth", "Galien", "Gorb",
        "ElderHu", "Nailmasters", "Godhome_U155", "Paintmaster", "Sly", "HollowKnight", "Grimm", "Godhome_U202", "Zote", "Radiance",
    };

    /// <summary>
    /// 展位的排法（0.10.8，PR #2）：两层各一排，从 FirstX 起每隔 Spacing 一个，上层比下层高 FloorSeparation。
    /// 前作手办屋（level470）的两层通道在 y = 5 和 35，平地都是 x 21–207（0.10.7 巡视量的）；两端避开楼梯缺口和场景的门。
    /// 到 0.10.7 是前作雕像留在原位、另外复制 7 尊放在量过的空地上，间距不一；现在 43 尊（前作 36 尊 + 复制 7 尊）全部按这个网格排，
    /// 前作的皮鬼、辐光雕像也从原来的角落挪进上层末尾。
    /// </summary>
    private const float FirstX = 28f;
    private const float Spacing = 8.25f;
    private const float FloorSeparation = 30f;

    /// <summary>台座的图（每尊雕像 Base 下面）。统一用 Template 那尊的：前作有的雕像台座是重复的、拉伸过的，或者只有占位物。</summary>
    private const string Plinth = "GG_statues_0001_plinth_02";
    private const string Prefix = "GG_Statue_";

    /// <summary>排展位的基准雕像：位置（高度、深度）、复制品、台座都照它。</summary>
    private const string Template = Prefix + "Gruz";

    /// <summary>一尊前作雕像现在的样子：放的是哪组 Boss、两个展示物体上各是哪个版本、现在露出来的是哪个。</summary>
    internal sealed class Slot
    {
        public BossStatue Statue = null!;
        public string Name = "";
        public StatueDef Def = null!;
        public int Main;
        public int Alt;
        public bool UsingAlt;
        public SpriteRenderer? MainArt;
        public SpriteRenderer? AltArt;
        public string Pd = "";

        /// <summary>前作梦境版的那圈红光（BossStatueDreamToggle.litPieces）：露出来的不是第一个形态时亮。</summary>
        public GameObject? Glow;
        public ColorFader[] GlowFaders = Array.Empty<ColorFader>();

        public int ShownIndex => UsingAlt ? Alt : Main;

        public BossDef Shown => Def.Variants[ShownIndex];
    }

    /// <summary>石像最高多高（世界单位；前作最高的螳螂领主的画约 11.7）。按 Boss 真实大小摆，太高的压到这个高度。</summary>
    private const float StatueMaxHeight = 13f;

    private static Dictionary<string, List<string>> merge = new();
    private static Dictionary<string, string> special = new();
    private static Dictionary<string, StatueDef>? assignment;
    private static readonly Dictionary<int, Slot> slots = new();
    private static int token;

    /// <summary>手办屋内仍有石像待雕；不影响移动和挑战。</summary>
    internal static bool Carving { get; private set; }

    /// <summary>
    /// 这次启动游戏以来，手办屋的雕刻（CarveRoutine）有没有完整跑完过一次（0.10.9）。没跑完就离屋的，下次进屋再跑：
    /// 有的版本（兽蝇 2、蕾丝 2、颅骨暴君入侵）先用的是和一形态共用的后备图，CarvedStatue 已经不是 null，
    /// 只看它会以为都雕好了，专用的动作帧就一直不补雕（要等下次启动游戏）。
    /// </summary>
    private static bool carveFinished;

    internal static string Note { get; private set; } = "";

    internal static IEnumerable<Slot> Slots => slots.Values;

    /// <summary>读 data/hk1.json 的雕像部分（合并、特殊雕像）；门的部分给 Hk1Doors。</summary>
    internal static void Load(string path)
    {
        try
        {
            JObject root = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            merge = (root["merge"] as JObject)?.Properties().ToDictionary(p => p.Name, p => p.Value.Values<string>().Where(s => s != null).Select(s => s!).ToList())
                ?? new Dictionary<string, List<string>>();
            special = (root["special"] as JObject)?.Properties().ToDictionary(p => p.Name, p => p.Value.ToString()) ?? new Dictionary<string, string>();
            Hk1Doors.Load(root["doors"] as JObject);
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogError($"[Godhome] 读 hk1.json 失败 / failed to read hk1.json: {e.Message}");
        }
        assignment = null;
    }

    /// <summary>前作雕像名 → 放在上面的那组 Boss（第一次用到时按雕像表、合并、特殊雕像排好）。</summary>
    private static Dictionary<string, StatueDef> Assignment()
    {
        if (assignment != null)
        {
            return assignment;
        }
        var groups = StatueCatalog.All.Select(s => new StatueDef { Id = s.Id, Variants = new List<BossDef>(s.Variants), Black = new HashSet<string>(s.Black) }).ToList();
        foreach (KeyValuePair<string, List<string>> m in merge)
        {
            StatueDef? into = groups.FirstOrDefault(g => g.Id == m.Key);
            if (into == null)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] hk1.json：合并的雕像不在雕像表里 / merge target not found: {m.Key}");
                continue;
            }
            foreach (string id in m.Value)
            {
                StatueDef? from = groups.FirstOrDefault(g => g.Id == id);
                if (from == null || from == into)
                {
                    GodhomePlugin.Log.LogWarning($"[Godhome] hk1.json：要并进 {m.Key} 的雕像不在雕像表里 / merge source not found: {id}");
                    continue;
                }
                into.Variants.AddRange(from.Variants);
                into.Black.UnionWith(from.Black);
                groups.Remove(from);
            }
        }
        var map = new Dictionary<string, StatueDef>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> sp in special)
        {
            StatueDef? g = groups.FirstOrDefault(x => x.Id == sp.Value || x.Variants.Any(v => v.Id == sp.Value));
            if (g == null)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] hk1.json：特殊雕像 {sp.Key} 的 Boss 不在雕像表里 / special statue boss not found: {sp.Value}");
                continue;
            }
            map[sp.Key] = g;
            groups.Remove(g);
        }
        string[] rows = Lower.Concat(Upper).Select(n => Prefix + n).Where(n => !map.ContainsKey(n)).ToArray();
        for (int i = 0; i < rows.Length && i < groups.Count; i++)
        {
            map[rows[i]] = groups[i];
        }
        if (groups.Count > rows.Length)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 前作雕像不够，这些 Boss 没地方放 / not enough hk1 statues for: {string.Join(", ", groups.Skip(rows.Length).Select(g => g.Id))}");
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 前作手办屋 / hk1 hall: {map.Count} 尊雕像放了 {map.Values.Sum(g => g.Variants.Count)} 个 Boss / statues hold bosses（带拉杆 / with a lever {map.Values.Count(g => g.Variants.Count > 1)}）");
        assignment = map;
        return map;
    }

    internal static bool IsStatue(string name) => Assignment().ContainsKey(name);

    internal static Slot? SlotOf(BossStatue? s) => s != null && slots.TryGetValue(s.GetInstanceID(), out Slot? x) ? x : null;

    internal static Slot? SlotNamed(string name) => slots.Values.FirstOrDefault(s => s.Name == name);

    /// <summary>这个 Boss 在哪尊前作雕像上（自检、日志用）。</summary>
    internal static string? StatueOf(BossDef b) => Assignment().FirstOrDefault(kv => kv.Value.Variants.Contains(b)).Key;

    internal static void Forget()
    {
        slots.Clear();
        Carving = false;
        token++;
    }

    /// <summary>这个版本的完成情况（照前作 BossStatue.Completion）：神居存档全部解锁；三档按我们的记录；奖牌一直显示。</summary>
    internal static BossStatue.Completion CompletionOf(BossDef b, bool usingAlt)
    {
        GodhomeSaveData rec = GodhomePlugin.Instance.Records;
        rec.Bosses.TryGetValue(b.Id, out BossRecord? r);
        return new BossStatue.Completion
        {
            hasBeenSeen = true,
            isUnlocked = true,
            completedTier1 = r != null && r.ClearsAt(0) > 0,
            completedTier2 = r != null && r.ClearsAt(1) > 0,
            completedTier3 = r != null && r.ClearsAt(2) > 0,
            // 前作第三档要先打过第二档才开、第一次开时有个特效：照前作的规矩走（seenTier3Unlock 记在运行时，特效只放一次）。
            seenTier3Unlock = true,
            usingAltVersion = usingAlt,
        };
    }

    // ───────────────────────────── 加载时 ─────────────────────────────

    private static readonly AccessTools.FieldRef<BossStatue, IBossStatueToggle> ToggleField = AccessTools.FieldRefAccess<BossStatue, IBossStatueToggle>("dreamToggle");

    /// <summary>
    /// 手办屋刚加载完（雕像的 Awake 已跑、Start 没跑）：每尊雕像接上本作的 Boss，换上石像；有几个版本的打开拉杆（前作的拉杆用织针敲），
    /// 梦之钉切换的那种关掉（丝之歌没有梦之钉）；藏起来的雕像（墙后的、笼子里的）直接打开。
    /// </summary>
    internal static void Prepare(Scene scene)
    {
        Forget();
        Dictionary<string, StatueDef> map = Assignment();
        GameObject[] roots = scene.GetRootGameObjects();
        OpenHidden(roots);
        // 同名的只认第一个（ToDictionary 遇到重名会抛异常，整间手办屋就不布置了）。
        var stations = new Dictionary<string, BossStatue>(StringComparer.Ordinal);
        foreach (BossStatue st in roots.SelectMany(r => r.GetComponentsInChildren<BossStatue>(true)))
        {
            if ((map.ContainsKey(st.name) || st.name == Template) && !stations.ContainsKey(st.name))
            {
                stations.Add(st.name, st);
            }
        }
        // 展位的位置、复制的雕像、统一的台座都照这一尊（下层最左边的苔藓之母那尊，前作的 Gruz）。它不在就没法排：
        // 记错误、不布置（雕像保持前作的样子，接不上本作的 Boss），不让异常从场景加载的回调里抛出去。
        SpriteRenderer? plinth = stations.TryGetValue(Template, out BossStatue? template)
            ? template.transform.Find("Base/" + Plinth)?.GetComponent<SpriteRenderer>() : null;
        if (template == null || plinth == null || plinth.sprite == null)
        {
            Note = "前作手办屋 / hk1 hall: 找不到排展位用的雕像或台座 / layout template missing";
            GodhomePlugin.Log.LogError($"[Godhome] 前作手办屋：找不到 {Template} 或它的台座 Base/{Plinth}，雕像没有布置 / hk1 hall: layout template statue or its plinth is missing; statues not set up");
            return;
        }
        if (roots.FirstOrDefault(r => r.name == "left1") is GameObject entrance)
        {
            Hk1BindingStand.Prepare(entrance, plinth);
        }
        Vector3 origin = template.transform.position;
        ArrangeRow(Lower, origin, template, stations);
        ArrangeRow(Upper, origin + Vector3.up * FloorSeparation, template, stations);
        ClearForeground(roots, stations.Values);
        GodhomeSaveData rec = GodhomePlugin.Instance.Records;
        int n = 0, levers = 0, art = 0;
        var noArt = new List<string>();
        foreach (BossStatue st in stations.Values)
        {
            if (!map.TryGetValue(st.name, out StatueDef? def))
            {
                continue;
            }
            int k = 0;
            if (rec.StatueVariant.TryGetValue(def.Id, out string? chosen))
            {
                k = Math.Max(0, def.Variants.FindIndex(v => v.Id == chosen));
            }
            var slot = new Slot
            {
                Statue = st,
                Name = st.name,
                Def = def,
                Main = k,
                Alt = (k + 1) % def.Variants.Count,
                UsingAlt = false,
                Pd = st.statueStatePD ?? "",
            };
            slots[st.GetInstanceID()] = slot;
            // 雕像的战斗里死了照前作回到雕像前：回程门那里放一个复活点。
            Hk1Lobby.AddDeathMarker(scene, st.name, st.dreamReturnGate, st.transform);
            n++;
            try
            {
                WireStatue(slot, ref levers);
                SpriteRenderer pedestal = StandardPlinth(st, plinth);
                Bounds bounds = pedestal.sprite.bounds;
                Vector3 top = pedestal.transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, 0f));
                top.z = pedestal.transform.position.z + 0.3f;
                slot.MainArt = Dress(st.statueDisplay, pedestal, top);
                if (def.Variants.Count > 1)
                {
                    slot.AltArt = Dress(st.statueDisplayAlt, pedestal, top, slot.MainArt != null ? slot.MainArt.sharedMaterial : null);
                }
                if (slot.MainArt == null || (def.Variants.Count > 1 && slot.AltArt == null))
                {
                    // 前作的雕像都有两个展示物体（Base/Statue、Base/StatueAlt）；真缺了就没地方挂石像，记下来（审查 PR #2：原来直接空引用）。
                    GodhomePlugin.Log.LogWarning($"[Godhome] 前作雕像 {st.name}（{def.Id}）缺展示物体，石像挂不上 / hk1 statue has no display object: main {(slot.MainArt != null ? "ok" : "-")}，alt {(slot.AltArt != null ? "ok" : "-")}");
                }
                if (Paint(slot))
                {
                    art++;
                }
                else
                {
                    noArt.Add(def.Id);
                }
            }
            catch (Exception e)
            {
                GodhomePlugin.Log.LogError($"[Godhome] 前作雕像 {st.name}（{def.Id}）布置出错 / hk1 statue setup failed: {e}");
            }
        }
        Note = $"前作手办屋 / hk1 hall: 雕像 / statues {n}，拉杆 / levers {levers}，已有石像 / carved art {art}";
        GodhomePlugin.Log.LogInfo($"[Godhome] {Note}{(noArt.Count > 0 ? "；还要雕 / to carve: " + string.Join(", ", noArt) : "")}");
        // 上次可能在拉杆的第三个形态准备好之前就离开，进屋时要补齐；上次雕到一半就离屋的也要接着雕（见 carveFinished）。
        Carving = noArt.Count > 0 || !carveFinished || slots.Values.Any(s =>
            s.Def.Variants.Any(v => Sanctum.CarvedStatue(v) == null));
    }

    /// <summary>
    /// 把一排雕像摆到网格上（row 是这一排从左到右的雕像名，origin 给高度和深度）。Godhome_ 开头、场景里没有的，照 template 复制一尊：
    /// 复制时 template 已经 Awake 过（回程门名字接过雕像名），复制品自己的 Awake 又接一次，改回 door_dreamReturnGG_ + 新名字
    /// （回程、死后复活点都按这个名字找）。前作原有的雕像缺了只记警告，那个展位空着。
    /// 每尊都从原来的父物体里拿出来、缩放改回 1、打开；镜头锁的高度前作在 Awake 里按当时的位置算，这里按新位置重算。
    /// </summary>
    private static void ArrangeRow(string[] row, Vector3 origin, BossStatue template, Dictionary<string, BossStatue> stations)
    {
        // 复制品直接 Instantiate 会出生在当时的 ActiveScene（读档进手办屋时是 Menu_Title，从战场回来时是 Boss 场景），
        // Awake / InitTemplate 期间 scene.name 不是 GG_Workshop，Hk1TemplatePromptPatch 和 Hk1Lobby.OnFsmAwake 都会跳过，
        // 留下前作坏掉的 ShowPromptMarker 与 CanTalk。先在手办屋场景建一个空容器作父物体再 Instantiate，确保克隆体在 Awake 前就属于手办屋。
        GameObject? cloneHost = null;
        try
        {
            for (int i = 0; i < row.Length; i++)
            {
                string name = Prefix + row[i];
                var position = new Vector3(FirstX + i * Spacing, origin.y, origin.z);
                if (!stations.TryGetValue(name, out BossStatue st))
                {
                    if (!row[i].StartsWith("Godhome_", StringComparison.Ordinal))
                    {
                        GodhomePlugin.Log.LogWarning($"[Godhome] 手办屋缺少展位 / missing workshop station {name}");
                        continue;
                    }
                    if (cloneHost == null)
                    {
                        cloneHost = new GameObject("Godhome_StatueCloneHost");
                        SceneManager.MoveGameObjectToScene(cloneHost, template.gameObject.scene);
                    }
                    st = Object.Instantiate(template, position, Quaternion.identity, cloneHost.transform);
                    st.transform.SetParent(null, true);
                    st.name = name;
                    if (st.dreamReturnGate != null)
                    {
                        st.dreamReturnGate.name = Hk1Lobby.ReturnGatePrefix + name;
                    }
                    // 兜底：对克隆体补跑一次 Sanitize 并确保回程门不可交互。
                    Hk1Lobby.Sanitize(new[] { st.gameObject });
                    if (st.dreamReturnGate != null && st.dreamReturnGate.TryGetComponent(out TransitionPoint tp) && tp.isADoor)
                    {
                        tp.SetIsInactive(true);
                    }
                    stations.Add(name, st);
                }
                // 前作的左特雕像挂在缩放过、受门禁控制的布景下；连同 Inspect、拉杆和回程门整座移出。
                st.transform.SetParent(null, false);
                st.transform.SetPositionAndRotation(position, Quaternion.identity);
                st.transform.localScale = Vector3.one;
                st.gameObject.SetActive(true);
                if (st.cameraLock != null)
                {
                    st.cameraLock.cameraYMin = st.cameraLock.cameraYMax = position.y + st.inspectCameraHeight;
                }
            }
        }
        finally
        {
            if (cloneHost != null)
            {
                Object.Destroy(cloneHost);
            }
        }
    }

    /// <summary>
    /// 展位重排以后，前景里的黑色剪影（前作摆在雕像之间的石柱 BG_pillar/GG_pillar_bg 和柱头）有两根正好落在展位正前面，
    /// 把台座和石像下半截挡住（0.10.8 巡视截图：上层 x 52.75 和 168.25 两个展位）。
    /// 只关这样的：不在雕像下面、明显在主角前面（z 小于 -1）、几乎纯黑的精灵，而且它的范围盖住了某个展位的正中
    /// （展位 x 左右 1.2、台座到石像最高处）。夹在两个展位之间的石柱不动。
    /// </summary>
    private static void ClearForeground(GameObject[] roots, IEnumerable<BossStatue> stations)
    {
        List<Vector3> spots = stations.Where(s => s != null).Select(s => s.transform.position).ToList();
        var hidden = new List<string>();
        foreach (SpriteRenderer r in roots.SelectMany(x => x.GetComponentsInChildren<SpriteRenderer>(false)))
        {
            if (!r.enabled || r.sprite == null || r.transform.position.z > -1f || r.GetComponentInParent<BossStatue>() != null)
            {
                continue;
            }
            Color c = r.color;
            if (c.a < 0.5f || Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > 0.1f)
            {
                continue;
            }
            Bounds b = r.bounds;
            if (spots.Any(p => b.min.x < p.x + 1.2f && b.max.x > p.x - 1.2f && b.min.y < p.y + StatueMaxHeight && b.max.y > p.y - 2f))
            {
                r.enabled = false;
                hidden.Add($"{SceneTools.PathOf(r.transform)}({r.transform.position.x:0.0},{r.transform.position.y:0.0})");
            }
        }
        if (hidden.Count > 0)
        {
            GodhomePlugin.Log.LogInfo($"[Godhome] 前作手办屋：挡在展位正前面的前景关掉 {hidden.Count} 个 / hk1 hall: foreground silhouettes in front of stations hidden: {string.Join("，", hidden)}");
        }
    }

    /// <summary>
    /// 这尊雕像用统一的台座（照 template，Template 那尊的）。Template 自己直接用原来的；别的把原来的台座图藏起来，
    /// 在 Base 下面放一个 template 的复制品（Godhome Plinth），奖牌（Plaque）的位置、大小也改成和 Template 一样。
    /// 返回这尊用的台座渲染器（石像的底边对在它的顶面上）。
    /// </summary>
    private static SpriteRenderer StandardPlinth(BossStatue statue, SpriteRenderer template)
    {
        Transform holder = statue.transform.Find("Base");
        if (holder == null)
        {
            // 调用处 catch 后记错误、这尊不布置；这里给一句看得懂的原因。
            throw new InvalidOperationException($"雕像 {statue.name} 没有 Base / statue has no Base");
        }
        if (template.transform.parent == holder)
        {
            return template;
        }
        // 前作底座有同名重复、被拉伸或只有占位物的情况；只替换台座，让奖牌和特效继续挂在原处。
        foreach (Transform child in holder)
        {
            if (child.name.StartsWith(Plinth, StringComparison.Ordinal))
            {
                foreach (SpriteRenderer old in child.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    old.enabled = false;
                }
            }
        }
        SpriteRenderer plinth = Object.Instantiate(template, holder, false);
        plinth.name = "Godhome Plinth";
        Transform plaque = holder.Find("Plaque");
        Transform? regular = template.transform.parent != null ? template.transform.parent.Find("Plaque") : null;
        if (plaque != null && regular != null)
        {
            plaque.localPosition = regular.localPosition;
            plaque.localScale = regular.localScale;
            plaque.gameObject.SetActive(true);
        }
        return plinth;
    }

    /// <summary>
    /// 红光（前作梦境版底座旁的那圈）：露出来的不是第一个形态时亮（实测清单第 4 条：前作切到第二形态时才有）。
    /// fade = true 时照前作淡入淡出（ColorFader），否则直接开关。
    /// </summary>
    internal static void SetGlow(Slot s, bool fade)
    {
        if (s.Glow == null)
        {
            return;
        }
        bool on = s.ShownIndex != 0;
        if (on)
        {
            s.Glow.SetActive(true);
            foreach (ColorFader f in s.GlowFaders)
            {
                if (f != null)
                {
                    f.Fade(up: true);
                }
            }
        }
        else if (fade && s.Glow.activeInHierarchy && s.GlowFaders.Length > 0)
        {
            foreach (ColorFader f in s.GlowFaders)
            {
                if (f != null)
                {
                    f.Fade(up: false);
                }
            }
        }
        else
        {
            s.Glow.SetActive(false);
        }
    }

    /// <summary>藏起来的雕像：墙后的（前作皮鬼的雕像，要先打破墙）、笼子里的（辐光，要先打完万神殿）。神居存档里直接打开。</summary>
    private static void OpenHidden(GameObject[] roots)
    {
        foreach (GameObject r in roots)
        {
            switch (r.name)
            {
                case "Zote_Appear_bits":
                    foreach (DeactivateIfPlayerdataFalse d in r.GetComponents<DeactivateIfPlayerdataFalse>())
                    {
                        Object.Destroy(d);
                    }
                    r.SetActive(true);
                    Transform? seq = r.transform.Find("first_appear_sequence");
                    if (seq != null)
                    {
                        seq.gameObject.SetActive(false);
                    }
                    break;
                case "Zote_Break_wall":
                case "Radiance Statue Gate":
                    r.SetActive(false);
                    break;
            }
        }
    }

    /// <summary>
    /// 接线：完成情况、名字走补丁（Hk1Patches）；这里只管拉杆。前作每尊雕像都带一个拉杆（BossStatueLever）和一个梦之钉开关
    /// （BossStatueDreamToggle），哪个开着由前作的数据定。几个版本的统一用拉杆，梦之钉开关一律关掉。
    /// BossStatue.Awake 已经按“开着的那个”记下了 dreamToggle，这里改掉它（Start 里会调 SetOwner/SetState）。
    /// </summary>
    private static void WireStatue(Slot slot, ref int levers)
    {
        BossStatue st = slot.Statue;
        st.isAlwaysUnlocked = true;
        st.isAlwaysUnlockedDream = true;
        st.hasNoTiers = false;
        st.dontCountCompletion = false;
        st.isHidden = false;
        // 前作的数据里没有梦境版的雕像，StatueState / HasDreamVersion 都看这两个：补上占位的。
        if (st.bossScene == null)
        {
            st.bossScene = ScriptableObject.CreateInstance<BossScene>();
        }
        if (string.IsNullOrEmpty(st.statueStatePD))
        {
            st.statueStatePD = "godhome_" + slot.Def.Id;
        }
        bool multi = slot.Def.Variants.Count > 1;
        if (multi)
        {
            if (st.dreamBossScene == null)
            {
                st.dreamBossScene = ScriptableObject.CreateInstance<BossScene>();
            }
            if (string.IsNullOrEmpty(st.dreamStatueStatePD))
            {
                st.dreamStatueStatePD = "godhome_alt_" + slot.Def.Id;
            }
        }
        else
        {
            // 前作有梦境版的雕像（失败的冠军之类）上放了只有一个形态的 Boss：底座照前作会摆左右两块牌子（BossStatue.SetPlaquesVisible
            // 看 dreamBossScene），像是还有第二个形态（实测清单第 3 条）。去掉梦境版，只摆中间一块。
            st.dreamBossScene = null!;
            st.dreamStatueStatePD = "";
        }
        foreach (BossStatueDreamToggle d in st.GetComponentsInChildren<BossStatueDreamToggle>(true))
        {
            // 梦之钉开关本身不用（丝之歌没有梦之钉）。它亮的那圈红光（litPieces）留给有几个形态的雕像：露出来的不是第一个形态时亮（SetGlow）。
            // 开关所在的那组物体里，红光以外的（梦境球的底座、粒子）都关掉；组件关掉，它的 Start 不会再按梦境版去开关红光。
            d.enabled = false;
            GameObject? lit = d.litPieces;
            Transform? group = lit != null ? lit.transform.parent : null;
            if (multi && slot.Glow == null && lit != null && group != null)
            {
                slot.Glow = lit;
                slot.GlowFaders = lit.GetComponentsInChildren<ColorFader>(true);
                foreach (Transform c in group)
                {
                    c.gameObject.SetActive(false);
                }
                group.gameObject.SetActive(true);
                if (d.transform != group)
                {
                    d.gameObject.SetActive(false);
                }
            }
            else
            {
                d.gameObject.SetActive(false);
                // 只有一个形态：梦境版那一整组（dream_version_switch：梦境球的底座、一直在放的红色符文粒子 Statue Pt）都关掉。
                // 以前只关开关本身；0.10.8 展位重排以后所有雕像的深度都一样，粒子飘到了石像前面，
                // 单形态的雕像看着像带着第二形态的红光（0.10.8 巡视截图；实测清单第 3、4 条的意思）。
                if (!multi && group != null && group != st.transform)
                {
                    group.gameObject.SetActive(false);
                }
            }
        }
        BossStatueLever? lever = st.GetComponentsInChildren<BossStatueLever>(true).FirstOrDefault();
        // 拉杆在 alt_lever 下面（架子 GG_statue_switch_bracket、拉杆 GG_statue_switch_lever）：前作只有变体雕像的 alt_lever 是开着的，
        // 以前只开了拉杆本身，父物体关着，大多数有几个形态的雕像看不到拉杆（实测清单第 2 条）。
        Transform? rack = lever != null ? lever.transform : null;
        while (rack != null && rack.parent != null && rack.parent != st.transform)
        {
            rack = rack.parent;
        }
        if (multi && lever != null)
        {
            for (Transform? t = lever.transform; t != null && t != st.transform; t = t.parent)
            {
                t.gameObject.SetActive(true);
            }
            ToggleField(st) = lever;
            levers++;
        }
        else
        {
            if (rack != null)
            {
                rack.gameObject.SetActive(false);
            }
            ToggleField(st) = null!;
            if (multi)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] 前作雕像 {slot.Name} 没有拉杆，只能打第一个版本 / no lever on this statue, only the first variant ({slot.Def.Id})");
            }
        }
        // 换版本的动画放完：奖牌按新露出来的版本重新显示（三个版本的雕像两边的奖牌会换）。
        st.OnStatueSwapFinished += () =>
        {
            if (st != null)
            {
                st.SetPlaquesVisible(true);
            }
        };
    }

    /// <summary>
    /// 展示物体（statueDisplay / statueDisplayAlt，前作的 Base/Statue、Base/StatueAlt）里前作的画藏起来，直接在它下面挂一张我们的石像，
    /// 返回挂上的渲染器（石像还没雕好时先放图鉴立绘，见 Set）。展示物体是空的返回 null。
    ///
    /// 0.10.8（PR #2）改的两处：
    /// - 挂在展示物体自己下面，不再挂在“最大的那张前作的画”下面。前作的备用展示物体多数只有一个 Animator、没有画
    ///   （例如苔藓之母那尊的 StatueAlt），以前找不到画就不挂，复制出来的雕像换形态以后是空的。
    ///   升降动画动的是展示物体本身，石像照样跟着沉下、升起（实测清单第 6 条的修法不变：位置记在父物体的本地坐标里）。
    /// - 底边对在台座顶面（top），不再对在前作那张画的底边：前作的画各自离台座高低不一，石像有的悬空（0.10.7 遗留的 L217）。
    ///
    /// 材质：前作雕像用会受光的 Sprites-Diffuse（靠光柱和点光照亮，深色石料就是按它调的）；这个展示物体里没有画时，
    /// 备用形态沿用主形态的材质。有的雕像上 SpriteFadeMaterial 会在 Start 里把子精灵的材质换掉，由 Hk1StatueFit 盯着换回来。
    /// 大小按 Boss 真实大小、所有雕像同一个比例（实测清单第 5 条）；宽度上限是展位间距减 2（两边各留 1），
    /// 到 0.10.7 是按左右邻居的间距 5–12，现在间距统一，宽的 Boss 会比以前压得多一些。
    /// </summary>
    private static SpriteRenderer? Dress(GameObject? display, SpriteRenderer plinth, Vector3 top, Material? mainMaterial = null)
    {
        if (display == null)
        {
            return null;
        }
        SpriteRenderer[] original = display.GetComponentsInChildren<SpriteRenderer>(true);
        foreach (SpriteRenderer r in original)
        {
            r.enabled = false;
        }
        var go = new GameObject("Godhome Statue");
        go.transform.SetParent(display.transform, false);
        SpriteRenderer mine = go.AddComponent<SpriteRenderer>();
        Material? lit = original.Select(r => r.sharedMaterial)
            .FirstOrDefault(m => m != null && m.shader != null && m.shader.name.Contains("Diffuse"));
        mine.sharedMaterial = lit != null ? lit : mainMaterial != null ? mainMaterial : plinth.sharedMaterial;
        mine.sortingLayerID = plinth.sortingLayerID;
        mine.sortingOrder = plinth.sortingOrder;
        var fit = go.AddComponent<Hk1StatueFit>();
        fit.Mat = mine.sharedMaterial;
        fit.LocalBottom = display.transform.InverseTransformPoint(top);
        fit.MaxHeight = StatueMaxHeight;
        fit.MaxWidth = Spacing - 2f;
        return mine;
    }

    /// <summary>两个展示物体按各自的版本换上石像。全都有了返回 true。</summary>
    internal static bool Paint(Slot s)
    {
        bool ok = Set(s.MainArt, s.Def.Variants[s.Main]);
        if (s.Def.Variants.Count > 1)
        {
            ok &= Set(s.AltArt, s.Def.Variants[s.Alt]);
        }
        return ok;
    }

    /// <summary>
    /// 一个展示物体换上这个版本的石像。还没雕好时先摆图鉴立绘（0.10.8：不再黑幕等雕完），雕好后 RefreshCarved 再换。
    /// 返回石像是不是已经有了；没有展示物体（r 是 null）也算没有。
    /// </summary>
    private static bool Set(SpriteRenderer? r, BossDef b)
    {
        if (r == null)
        {
            return false;
        }
        Sprite? sp = Sanctum.CarvedStatue(b);
        Sprite? display = sp ?? Sanctum.JournalSprite(b);
        if (r.sprite != display)
        {
            r.sprite = display;
            r.GetComponent<Hk1StatueFit>()?.Apply();
        }
        return sp != null;
    }

    /// <summary>
    /// 拉杆换版本（BossStatue.SetDreamVersion 前缀，doAnim = true 时是拉杆敲的）：要露出来的那个展示物体换成下一个版本，
    /// 记下选中的版本。前作只有两个版本，来回切；我们的雕像可能有三个，按顺序轮。
    /// </summary>
    internal static void OnToggle(Slot s, bool toAlt)
    {
        int cur = s.UsingAlt ? s.Alt : s.Main;
        int next = (cur + 1) % s.Def.Variants.Count;
        if (toAlt)
        {
            s.Alt = next;
        }
        else
        {
            s.Main = next;
        }
        s.UsingAlt = toAlt;
        Paint(s);
        SetGlow(s, fade: true);
        GodhomePlugin.Instance.Records.StatueVariant[s.Def.Id] = s.Def.Variants[next].Id;
        GodhomePlugin.Log.LogInfo($"[Godhome] 前作雕像换版本 / hk1 statue variant: {s.Name} → {s.Def.Variants[next].Id}");
    }

    // ───────────────────────────── 到场以后 ─────────────────────────────

    internal static void OnArrive()
    {
        ModeController? host = ModeController.Instance;
        if (host == null)
        {
            return;
        }
        int t = token;
        if (Carving)
        {
            host.StartCoroutine(CarveRoutine(t));
        }
        host.StartCoroutine(GlowAfterStart(t));
    }

    /// <summary>雕像、渐变组件的 Start 跑过以后（下一帧）按当前露出来的形态开关红光。</summary>
    private static IEnumerator GlowAfterStart(int t)
    {
        yield return null;
        if (!Alive(t))
        {
            yield break;
        }
        int on = 0;
        foreach (Slot s in slots.Values)
        {
            SetGlow(s, fade: false);
            on += s.Glow != null && s.Glow.activeSelf ? 1 : 0;
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 前作雕像的红光 / hk1 statue glows: {slots.Values.Count(s => s.Glow != null)} 尊有 / statues have one，亮着 / lit {on}");
    }

    /// <summary>
    /// 从雕像的战斗回来（ModeController 在回到手办屋时调，name 是刚打的那尊）：前作的“Return from boss”FSM 先关掉雕像的交互
    /// （Inspect），等前作的转场特效发“DREAM WAKE”再打开；丝之歌里那个事件可能不来。
    /// 0.10.8（PR #2）起主要靠 Hk1StatueReturnReady：人一拿回操作就替它发事件。这里是最后一道：6 秒后还关着就直接打开。
    /// 到 0.10.7 是每次进手办屋 6 秒后把所有关着的都打开；会关的只有回程经过的那一尊，所以现在只看它。
    /// </summary>
    internal static void WatchReturn(string name)
    {
        Slot? slot = SlotNamed(name);
        if (slot?.Statue != null)
        {
            ModeController.Instance?.StartCoroutine(InspectWatch(token, slot.Statue.transform.Find("Inspect")));
        }
    }

    /// <summary>
    /// 回来 6 秒以后：交互已经开了就收工；还关着，等人能交互（不在转场、暂停，接着输入）时打开，记一条警告。
    /// 我们的界面开着（别的雕像的挑战面板、结算）时先等着，不放弃（审查 PR #2：原来界面一开就不再看，
    /// 这尊要是真没开，就得出门再进来才能交互）。离开手办屋、换了一批雕像就结束。
    /// </summary>
    private static IEnumerator InspectWatch(int t, Transform? inspect)
    {
        float deadline = Time.unscaledTime + 6f;
        while (Alive(t) && inspect != null)
        {
            if (Time.unscaledTime >= deadline && !Hk1Lobby.InteractionBlocked)
            {
                if (inspect.gameObject.activeSelf)
                {
                    yield break;
                }
                GameManager gm = GameManager.UnsafeInstance;
                HeroController hero = HeroController.SilentInstance;
                if (gm != null && !gm.IsInSceneTransition && !gm.IsGamePaused() && hero != null && hero.acceptingInput && hero.CanInteract())
                {
                    inspect.gameObject.SetActive(true);
                    GodhomePlugin.Log.LogWarning($"[Godhome] 回程后补开雕像交互 / reopened statue inspect region: {inspect.parent.name}");
                    yield break;
                }
            }
            yield return null;
        }
    }

    private static bool Alive(int t) => t == token && Hk1Lobby.Active && ModeController.Instance != null && ModeController.Instance.State == LoomState.Lobby
        && SceneManager.GetActiveScene().name == Hk1Lobby.Workshop;

    private static IEnumerator CarveRoutine(int t)
    {
        // 每一轮开始先清掉（Codex 审查 0.10.9）：回标题会清空内存里的石像，上一轮完整雕完的标记不能带到这一轮。
        carveFinished = false;
        try
        {
            yield return null;
            if (!Alive(t))
            {
                yield break;
            }
            yield return Sanctum.CarveAllRoutine(() => Alive(t), RefreshCarved);
            if (!Alive(t))
            {
                yield break;
            }
            carveFinished = true;
            var missing = slots.Values.Where(s => !Paint(s)).ToList();
            GodhomePlugin.Log.LogInfo($"[Godhome] 前作手办屋：石像雕好 / hk1 hall: statues carved, {slots.Count - missing.Count}/{slots.Count}");
            foreach (Slot s in missing)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome]   前作雕像没有石像 / hk1 statue without carved art: {s.Name}（{s.Def.Id}）");
            }
        }
        finally
        {
            if (t == token)
            {
                Carving = false;
            }
        }
    }

    /// <summary>
    /// 一个版本的石像刚雕好（或者刚从磁盘缓存读回来）：正摆着这个版本的展示物体马上换上。
    /// 0.10.8（PR #2）起进手办屋不再黑幕等全部雕完，石像一尊一尊出现，没雕好的先摆图鉴立绘。
    /// </summary>
    private static void RefreshCarved(BossDef boss)
    {
        foreach (Slot s in slots.Values)
        {
            if (s.Def.Variants[s.Main] == boss)
            {
                Set(s.MainArt, boss);
            }
            if (s.AltArt != null && s.Def.Variants[s.Alt] == boss)
            {
                Set(s.AltArt, boss);
            }
        }
    }
}

/// <summary>
/// 石像摆放：底边中点对齐底座顶面，锚点使用各自展示物体的本地坐标；
/// 大小是 Boss 的真实大小（所有雕像同一个比例），超过高度、宽度上限的压下来。
/// </summary>
internal sealed class Hk1StatueFit : MonoBehaviour
{
    public Vector3 LocalBottom;
    public float MaxHeight = 13f;
    public float MaxWidth = 8f;
    public Material? Mat;

    /// <summary>同一个物体上的渲染器（第一次用时取，之后不再每帧找，Codex 审查）。</summary>
    private SpriteRenderer? rend;

    private void LateUpdate()
    {
        if (Mat == null)
        {
            return;
        }
        if (rend == null)
        {
            rend = GetComponent<SpriteRenderer>();
            if (rend == null)
            {
                enabled = false;
                return;
            }
        }
        if (rend.sharedMaterial != Mat)
        {
            rend.sharedMaterial = Mat;
        }
    }

    internal void Apply()
    {
        SpriteRenderer r = GetComponent<SpriteRenderer>();
        if (r == null || r.sprite == null)
        {
            return;
        }
        Transform t = transform;
        Transform? p = t.parent;
        Vector3 ps = p != null ? p.lossyScale : Vector3.one;
        Bounds b = r.sprite.bounds;
        float h = Mathf.Max(0.01f, b.size.y), w = Mathf.Max(0.01f, b.size.x);
        float s = Mathf.Min(1f, Mathf.Min(MaxHeight / h, MaxWidth / w));
        // 世界缩放 = s；本地缩放要除掉父物体的缩放（前作的画可能是翻过来的：保留符号）。
        t.localScale = new Vector3(s / Mathf.Max(0.0001f, Mathf.Abs(ps.x)) * Mathf.Sign(ps.x == 0 ? 1 : ps.x), s / Mathf.Max(0.0001f, Mathf.Abs(ps.y)), 1f);
        t.localRotation = Quaternion.identity;
        // 本地位置：精灵的底边中点放到 LocalBottom（父物体空间里，精灵上一点 = 位置 + 本地缩放 × 精灵里的坐标）。
        Vector3 ls = t.localScale;
        t.localPosition = new Vector3(LocalBottom.x - b.center.x * ls.x, LocalBottom.y - b.min.y * ls.y, LocalBottom.z - 0.01f);
    }
}
