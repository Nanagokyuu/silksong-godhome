using HarmonyLib;

namespace Godhome;

/// <summary>调试：自检跑着时记下每次 GameManager.FadeSceneIn（等场景好了才淡入的也记），查万神殿打完回门前一直黑。</summary>
[HarmonyPatch(typeof(GameManager), nameof(GameManager.FadeSceneIn))]
internal static class FadeSceneInTrace
{
    /// <summary>最近一次淡入的时间（unscaledTime；进场检查用它算“淡入后多久才落地”）。</summary>
    internal static float Last = -1f;

    private static void Prefix(GameManager __instance)
    {
        Last = UnityEngine.Time.unscaledTime;
        if (DebugTools.Instance == null || !DebugTools.Instance.SelfTestRunning)
        {
            return;
        }
        string from = new System.Diagnostics.StackTrace(2, false).GetFrame(0)?.GetMethod() is System.Reflection.MethodBase m ? $"{m.DeclaringType?.Name}.{m.Name}" : "?";
        GodhomePlugin.Log.LogInfo($"[Godhome]   淡入 / FadeSceneIn（{UnityEngine.Time.unscaledTime:0.00}s，{__instance.GetSceneNameString()}，waitingForScene={GameManager.IsWaitingForSceneReady}，fader={__instance.screenFader_fsm?.ActiveStateName}，from {from}）");
    }
}

/// <summary>
/// 调试：自检、巡视跑着时记下每次 ScreenFaderUtils.Fade（屏幕淡入淡出 FSM 的 CUSTOM FADE）：起止颜色、时长、谁调的。
/// 查“原罪者打回来白屏”：原初罪者被缚以后的演出用它把整屏淡白，加载途中是谁、淡成什么颜色。
/// </summary>
[HarmonyPatch(typeof(ScreenFaderUtils), nameof(ScreenFaderUtils.Fade))]
internal static class ScreenFaderTrace
{
    private static void Prefix(UnityEngine.Color startColour, UnityEngine.Color endColour, float duration)
    {
        if (!(DebugTools.Instance != null && DebugTools.Instance.SelfTestRunning) && !Hk1Tour.Running)
        {
            return;
        }
        string from = new System.Diagnostics.StackTrace(2, false).GetFrame(0)?.GetMethod() is System.Reflection.MethodBase m ? $"{m.DeclaringType?.Name}.{m.Name}" : "?";
        string fsm = ScreenFaderActionTrace.Current ?? "-";
        GameManager gm = GameManager.UnsafeInstance;
        GodhomePlugin.Log.LogInfo($"[Godhome]   自定淡入淡出 / custom fade {startColour} → {endColour} in {duration:0.00}s（{UnityEngine.Time.unscaledTime:0.00}s，"
            + $"{(gm != null ? gm.GetSceneNameString() : "-")}，from {from}，FSM {fsm}）");
    }
}

/// <summary>调试：ScreenFader 动作（FSM 里的整屏淡入淡出）进状态时记下是哪个 FSM、哪个状态，给 ScreenFaderTrace 用。</summary>
[HarmonyPatch(typeof(HutongGames.PlayMaker.Actions.ScreenFader), nameof(HutongGames.PlayMaker.Actions.ScreenFader.OnEnter))]
internal static class ScreenFaderActionTrace
{
    internal static string? Current;

    private static void Prefix(HutongGames.PlayMaker.Actions.ScreenFader __instance)
    {
        Current = $"{(__instance.Owner != null ? __instance.Owner.name : "-")}|{__instance.Fsm?.Name}[{__instance.State?.Name}]";
    }

    private static void Postfix()
    {
        Current = null;
    }
}