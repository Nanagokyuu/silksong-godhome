using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Networking;

namespace Godhome;

/// <summary>
/// [Godhome] 神居战斗音乐：像前作神居里奥罗与马托、画师希欧、大师斯莱那样，几个“从 NPC 变成对手、本来没有自己战斗曲”的 Boss
/// 在神居里改放神居的战斗曲（插件目录 music/godhome.mp3）。哪些 Boss、换掉哪首原曲写在 bosses.json 的 music.replace
/// （原版 MusicCue 的名字）。只在神居的战斗里（ModeController 的 ToFight / Fight / Won）、这一场的场景里换；
/// 设置 Audio.GodhomeBossMusic 关掉就放原版，战斗中（暂停菜单里）改设置，正在放的曲子马上换过去。
///
/// 做法：AudioManager.ApplyMusicCue 的前缀把要放的 MusicCue 换成我们做的一份（同样的快照，主声道放这首曲子）。
/// 游戏判断“是不是同一首”是比 MusicCue 本身，所以每首原曲对应一份固定的替身，重复放不会从头开始。
///
/// 另外修一个模组自己带来的问题（蕾丝第一战没有音乐）：神居把人直接放在开战范围里，有的 Boss 进场零点几秒就开打、放了战斗曲
/// 或换了混音快照；场景管理器自己的背景乐和混音快照（CustomSceneManager 等镜头对准主角以后才放）晚一步到，把 Boss 的顶掉了。
/// 原版里玩家要从场景口走过去，场景的早就放了，Boss 的在后面。所以这一场里，场景管理器进场时的这两样晚于 Boss 的到了，就挡掉
/// （记日志），最后的结果和原版的先后一样：
/// - 背景乐：Boss 已经放了曲子（这一场、这个场景，现在放的还是它）就挡；
/// - 混音快照：Boss 已经换过音乐快照（这一场、这个场景）就挡；Boss 没换过就照放（原版里也是场景的快照留到最后）。
/// 只认场景管理器进场时那一次调用（看调用栈），区域音乐（MusicRegion）、战斗场景（BattleScene）、Boss 自己的 FSM 换的都不挡。
/// </summary>
internal static class GodhomeMusic
{
    internal const string FileName = "godhome.mp3";

    private enum LoadState
    {
        NotStarted,
        Loading,
        Ready,
        Failed,
    }

    private static LoadState state = LoadState.NotStarted;
    private static AudioClip? clip;
    private static string loadNote = "";

    /// <summary>原曲 → 替身（同一首原曲永远是同一份替身）。</summary>
    private static readonly Dictionary<MusicCue, MusicCue> Swaps = new();

    // 这一场（FightSerial）里 Boss 一方（不是场景管理器进场时）最近一次放的曲子（AudioManager 实际记下的那首：解析过替代曲、换过替身）
    // 和换的音乐快照，以及当时的场景。换一场就清空。
    private static int trackedSerial = -1;
    private static MusicCue? fightCue;
    private static string fightCueScene = "";
    private static AudioMixerSnapshot? fightSnapshot;
    private static string fightSnapshotScene = "";

    // 这一场的场景（ModeController.ScenesOf），按场次缓存。
    private static int scenesSerial = -1;
    private static HashSet<string> fightScenes = new(StringComparer.Ordinal);

    /// <summary>曲子还没读好时有一场要换：读好后把正在放的换过去。</summary>
    private static bool pendingReapply;

    private static readonly AccessTools.FieldRef<MusicCue, MusicCue.MusicChannelInfo[]> ChannelInfos =
        AccessTools.FieldRefAccess<MusicCue, MusicCue.MusicChannelInfo[]>("channelInfos");

    private static readonly AccessTools.FieldRef<MusicCue, AudioMixerSnapshot> CueSnapshot =
        AccessTools.FieldRefAccess<MusicCue, AudioMixerSnapshot>("snapshot");

    private static readonly AccessTools.FieldRef<MusicCue, string> CueEventName =
        AccessTools.FieldRefAccess<MusicCue, string>("originalMusicEventName");

    private static readonly AccessTools.FieldRef<MusicCue.MusicChannelInfo, AudioClip> InfoClip =
        AccessTools.FieldRefAccess<MusicCue.MusicChannelInfo, AudioClip>("clip");

    internal static string FilePath => Path.Combine(GodhomePlugin.PluginDir, "music", FileName);

    internal static bool Ready => state == LoadState.Ready && clip != null;

    /// <summary>插件启动时调：设置开着就先把曲子读进来；设置改成开时再读（关着不占内存）。战斗中改设置，正在放的马上换。</summary>
    internal static void Install(MonoBehaviour host)
    {
        GodhomeConfig.GodhomeBossMusic.SettingChanged += (_, _) =>
        {
            if (GodhomeConfig.GodhomeBossMusic.Value)
            {
                EnsureLoaded(host);
            }
            Reapply();
        };
        if (GodhomeConfig.GodhomeBossMusic.Value)
        {
            EnsureLoaded(host);
        }
    }

    internal static void EnsureLoaded(MonoBehaviour host)
    {
        if (state != LoadState.NotStarted || host == null)
        {
            return;
        }
        state = LoadState.Loading;
        host.StartCoroutine(LoadRoutine());
    }

    private static IEnumerator LoadRoutine()
    {
        string path = FilePath;
        if (!File.Exists(path))
        {
            Fail($"找不到曲子文件 / music file not found: {path}");
            yield break;
        }
        UnityWebRequest req;
        try
        {
            req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG);
            if (req.downloadHandler is DownloadHandlerAudioClip dh)
            {
                // 整首读进内存、保持压缩（播放时再解码）：不常驻几十兆的 PCM，也不在战斗中从磁盘流式读。
                dh.streamAudio = false;
                dh.compressed = true;
            }
        }
        catch (Exception e)
        {
            Fail($"读不了曲子 / cannot load the music: {e.Message}");
            yield break;
        }
        using (req)
        {
            yield return req.SendWebRequest();
            AudioClip? c = null;
            string error = "";
            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                {
                    c = DownloadHandlerAudioClip.GetContent(req);
                }
                else
                {
                    error = req.error ?? req.result.ToString();
                }
            }
            catch (Exception e)
            {
                error = e.Message;
            }
            if (c == null || c.length <= 0f)
            {
                Fail($"曲子解不开 / the music could not be decoded: {(error.Length > 0 ? error : "empty clip")} ({path})");
                yield break;
            }
            c.name = "Godhome Battle";
            c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            clip = c;
            state = LoadState.Ready;
            loadNote = $"{c.length:0.0}s {c.frequency}Hz x{c.channels}";
            GodhomePlugin.Log.LogInfo($"[Godhome] 神居战斗音乐已读入 / Godhome battle music loaded: {loadNote}");
        }
        if (pendingReapply)
        {
            pendingReapply = false;
            Reapply();
        }
    }

    private static void Fail(string why)
    {
        state = LoadState.Failed;
        loadNote = why;
        GodhomePlugin.Log.LogWarning($"[Godhome] {why}；这些 Boss 照常放原版音乐 / those bosses keep their original music");
    }

    /// <summary>神居的战斗（进场中、开打以后、刚赢）里。won = 已经赢了（Boss 自己在结尾换回场景音乐是正常的，不挡）。</summary>
    private static bool InFight(out BossDef boss, out bool won)
    {
        ModeController? mc = ModeController.Instance;
        boss = null!;
        won = false;
        if (mc == null || mc.CurrentBoss == null || mc.State is not (LoomState.ToFight or LoomState.Fight or LoomState.Won))
        {
            return false;
        }
        boss = mc.CurrentBoss;
        won = mc.State == LoomState.Won;
        int serial = mc.FightSerial;
        if (serial != scenesSerial)
        {
            fightScenes = new HashSet<string>(ModeController.ScenesOf(boss), StringComparer.Ordinal);
            scenesSerial = serial;
        }
        if (serial != trackedSerial)
        {
            // 换了一场（包括同一个场景里重打）：上一场记下的都不算（Codex 审查）。
            trackedSerial = serial;
            fightCue = null;
            fightCueScene = "";
            fightSnapshot = null;
            fightSnapshotScene = "";
        }
        return true;
    }

    /// <summary>当前场景是不是这一场的场景（进场时旧场景还没卸掉，那边晚到的音乐不算这一场的，Codex 审查）。</summary>
    private static bool InFightScene(string scene) => scene.Length > 0 && fightScenes.Contains(scene);

    private static bool HasSound(MusicCue? cue)
    {
        if (cue == null)
        {
            return false;
        }
        MusicCue.MusicChannelInfo[]? infos = ChannelInfos(cue);
        return infos != null && infos.Any(i => i != null && i.IsEnabled);
    }

    private static string SceneName()
    {
        GameManager? gm = GameManager.SilentInstance;
        return gm != null ? gm.sceneName ?? "" : "";
    }

    /// <summary>
    /// 这次调用是不是场景管理器进场时放场景背景乐、混音快照（CustomSceneManager.Start 里挂在“镜头对准主角”上的委托）。
    /// 游戏里只有那里从 CustomSceneManager 调 ApplyMusicCue / ApplyMusicSnapshot。看不出来就当不是（不挡）。
    /// </summary>
    private static bool FromSceneManager()
    {
        try
        {
            System.Diagnostics.StackFrame[]? frames = new System.Diagnostics.StackTrace(2, false).GetFrames();
            if (frames == null)
            {
                return false;
            }
            for (int i = 0; i < frames.Length && i < 10; i++)
            {
                Type? t = frames[i].GetMethod()?.DeclaringType;
                if (t != null && (t == typeof(CustomSceneManager) || t.DeclaringType == typeof(CustomSceneManager)))
                {
                    return true;
                }
            }
        }
        catch (Exception)
        {
            // 取不到调用栈：当不是。
        }
        return false;
    }

    /// <summary>原曲的替身：同样的快照，主声道放神居战斗曲。</summary>
    private static MusicCue SwapFor(MusicCue original)
    {
        if (Swaps.TryGetValue(original, out MusicCue? ours) && ours != null)
        {
            return ours;
        }
        ours = ScriptableObject.CreateInstance<MusicCue>();
        ours.name = $"Godhome Battle ({original.name})";
        ours.hideFlags = HideFlags.DontUnloadUnusedAsset;
        var main = new MusicCue.MusicChannelInfo();
        InfoClip(main) = clip!;
        ChannelInfos(ours) = new[] { main };
        CueSnapshot(ours) = original.Snapshot;
        CueEventName(ours) = "Godhome";
        Swaps[original] = ours;
        return ours;
    }

    /// <summary>这一场要不要换（设置开着、表里写了这首原曲）。</summary>
    private static bool WantsSwap(BossDef boss, MusicCue resolved)
    {
        return GodhomeConfig.GodhomeBossMusic.Value && boss.MusicReplace.Length > 0
            && boss.MusicReplace.Contains(resolved.name, StringComparer.Ordinal);
    }

    /// <summary>AudioManager.ApplyMusicCue 的前缀（见 GodhomeMusicPatch）。返回 false = 不放。</summary>
    internal static bool BeforeApplyMusicCue(AudioManager am, ref MusicCue musicCue)
    {
        try
        {
            if (musicCue == null || AudioManager.BlockAudioChange || !InFight(out BossDef boss, out bool won))
            {
                return true;
            }
            MusicCue raw = musicCue;
            MusicCue? resolved = raw.ResolveAlternatives();
            string scene = SceneName();
            string what = raw.name + (resolved != raw ? $" → {(resolved != null ? resolved.name : "null")}" : "");
            if (!InFightScene(scene))
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: {what}（{scene} 不是这一场的场景，不管 / not this fight's scene, left alone）");
                return true;
            }
            bool fromScene = FromSceneManager();

            // 场景背景乐晚到：这一场、这个场景里 Boss 已经放了曲子（现在放的还是它），就不让它顶掉。
            if (!won && fromScene && fightCue != null && fightCueScene == scene && am.CurrentMusicCue == fightCue)
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: 场景背景乐 {what} 晚于 Boss 的 {fightCue.name}，挡掉 / the scene's music came after the boss's {fightCue.name}; blocked");
                return false;
            }
            if (resolved == null)
            {
                // AudioManager 自己也会直接返回。
                GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: {what}{(fromScene ? "（场景 / scene）" : "")}");
                return true;
            }
            MusicCue applied = resolved;
            if (WantsSwap(boss, resolved))
            {
                if (Ready)
                {
                    applied = SwapFor(resolved);
                    musicCue = applied;
                    GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: {what} 换成神居战斗曲 / swapped for the Godhome battle music ({boss.Id}){(fromScene ? "（场景 / scene）" : "")}");
                }
                else
                {
                    pendingReapply = true;
                    if (state == LoadState.NotStarted && GodhomePlugin.Instance != null)
                    {
                        EnsureLoaded(GodhomePlugin.Instance);
                    }
                    GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: {what} 先放原版，神居战斗曲读好后换 / original for now, swapped once the Godhome music is loaded ({state} {loadNote})");
                }
            }
            else
            {
                GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: {what}{(fromScene ? "（场景 / scene）" : "")}");
            }
            if (!fromScene)
            {
                // 记 AudioManager 实际会记下的那首（解析过替代曲、换过替身；Codex 审查），有没有声音都算 Boss 接管了音乐。
                fightCue = applied;
                fightCueScene = scene;
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 音乐替换出错，照原样放 / music swap failed, playing as is: {e.Message}");
        }
        return true;
    }

    /// <summary>AudioManager.ApplyMusicSnapshot 的前缀（见 GodhomeMusicSnapshotPatch）。返回 false = 不换。</summary>
    internal static bool BeforeApplyMusicSnapshot(AudioMixerSnapshot snapshot, float delayTime)
    {
        try
        {
            if (snapshot == null || !InFight(out _, out bool won))
            {
                return true;
            }
            string scene = SceneName();
            if (!InFightScene(scene))
            {
                return true;
            }
            bool fromScene = FromSceneManager();
            if (!won && fromScene && fightSnapshot != null && fightSnapshotScene == scene)
            {
                // 场景的混音快照晚到：Boss 已经换过（原版里场景的在前面，Boss 的留到最后）。
                GodhomePlugin.Log.LogInfo($"[Godhome] 音乐快照 / music snapshot: 场景的 {snapshot.name} 晚于 Boss 的 {fightSnapshot.name}，挡掉 / the scene's snapshot came after the boss's; blocked");
                return false;
            }
            GodhomePlugin.Log.LogInfo($"[Godhome] 音乐快照 / music snapshot: {snapshot.name} 延迟 / delay {delayTime:0.##}s{(fromScene ? "（场景 / scene）" : "")}");
            if (!fromScene)
            {
                fightSnapshot = snapshot;
                fightSnapshotScene = scene;
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 音乐快照检查出错，照原样换 / music snapshot check failed, applied as is: {e.Message}");
        }
        return true;
    }

    /// <summary>
    /// 战斗中改了设置（暂停菜单里），或者曲子刚读好：正在放的马上换（换成替身，或换回原曲；从头放）。
    /// 不在神居战斗里、已经赢了、正在放的不是表里的曲子就什么都不做。
    /// </summary>
    private static void Reapply()
    {
        try
        {
            GameManager? gm = GameManager.SilentInstance;
            AudioManager? am = gm != null ? gm.AudioManager : null;
            if (am == null || !InFight(out BossDef boss, out bool won) || won || !InFightScene(SceneName()))
            {
                return;
            }
            MusicCue? cur = am.CurrentMusicCue;
            if (cur == null)
            {
                return;
            }
            if (GodhomeConfig.GodhomeBossMusic.Value)
            {
                if (!Swaps.ContainsValue(cur) && WantsSwap(boss, cur))
                {
                    if (Ready)
                    {
                        GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: 设置改成神居，{cur.name} 马上换 / setting switched to Godhome, swapping {cur.name} now");
                        am.ApplyMusicCue(cur, 0f, 0f, applySnapshot: false);
                    }
                    else
                    {
                        pendingReapply = true;
                    }
                }
                return;
            }
            foreach (KeyValuePair<MusicCue, MusicCue> kv in Swaps)
            {
                if (kv.Value == cur && kv.Key != null)
                {
                    GodhomePlugin.Log.LogInfo($"[Godhome] 音乐 / music: 设置改成原版，换回 {kv.Key.name} / setting switched to original, back to {kv.Key.name}");
                    am.ApplyMusicCue(kv.Key, 0f, 0f, applySnapshot: false);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 改设置后换曲出错 / switching the music after the setting change failed: {e.Message}");
        }
    }
}

[HarmonyPatch(typeof(AudioManager), nameof(AudioManager.ApplyMusicCue))]
internal static class GodhomeMusicPatch
{
    private static bool Prefix(AudioManager __instance, ref MusicCue musicCue) => GodhomeMusic.BeforeApplyMusicCue(__instance, ref musicCue);
}

[HarmonyPatch(typeof(AudioManager), nameof(AudioManager.ApplyMusicSnapshot), new[] { typeof(AudioMixerSnapshot), typeof(float), typeof(float), typeof(bool) })]
internal static class GodhomeMusicSnapshotPatch
{
    private static bool Prefix(AudioMixerSnapshot snapshot, float delayTime) => GodhomeMusic.BeforeApplyMusicSnapshot(snapshot, delayTime);
}
