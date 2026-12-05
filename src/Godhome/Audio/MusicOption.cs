using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TeamCherry.Localization;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Godhome;

/// <summary>
/// [Godhome] 游戏“音频”设置里加一行“神居战斗音乐：神居 / 原版”（Audio.GodhomeBossMusic，见 GodhomeMusic）。
/// 照原版样式：复制同一界面里“玩家语音”那一行（同样的字体、左右箭头、选中光标、说明文字、音效、取消键），只换文字和读写的设置，
/// 放在它下面，下面的东西往下挪一行。设置值存在 BepInEx 配置里（游戏自己的设置文件不认识它）；
/// 音频界面的“恢复默认”也把它恢复成默认（神居）。
/// 行在第一次打开音频界面时搭（UIManager.GoToAudioMenu 之前）；UIManager 换了就重搭。搭不出来只记日志，界面照原样。
/// </summary>
internal static class MusicOption
{
    private const string RowName = "Godhome Battle Music Option";

    /// <summary>给复制出来的 MenuSetting 一个游戏没用到的类型：游戏自己的 switch 都不认，读写只走下面的补丁。</summary>
    internal const MenuSetting.MenuSettingType OurType = (MenuSetting.MenuSettingType)7301;

    private static MenuOptionHorizontal? row;
    private static string lastFailure = "";

    /// <summary>搭好的那一行（调试检查用）；还没搭或 UIManager 换了是 null。</summary>
    internal static MenuOptionHorizontal? Row => row;

    private static readonly AccessTools.FieldRef<AutoLocalizeTextUI, Text> LocalizedField =
        AccessTools.FieldRefAccess<AutoLocalizeTextUI, Text>("textField");

    // 旧版序列化留下的表名、键：AutoLocalizeTextUI.Awake 看到它们不空就会拿来覆盖 Text，复制品醒来前清掉。
    private static readonly AccessTools.FieldRef<AutoLocalizeTextUI, string> LegacySheet =
        AccessTools.FieldRefAccess<AutoLocalizeTextUI, string>("sheetTitle");

    private static readonly AccessTools.FieldRef<AutoLocalizeTextUI, string> LegacyKey =
        AccessTools.FieldRefAccess<AutoLocalizeTextUI, string>("textKey");

    /// <summary>打开音频界面之前（UIManager.GoToAudioMenu 的前缀）：还没有这一行就搭。</summary>
    internal static void BeforeAudioMenu(UIManager ui)
    {
        try
        {
            Ensure(ui);
        }
        catch (Exception e)
        {
            Failed($"搭不出来 / build failed: {e}");
        }
    }

    /// <summary>界面从设置读值（MenuSetting.RefreshValueFromGameSettings）。</summary>
    internal static void Refresh(MenuSetting set)
    {
        if (set.optionList != null)
        {
            set.optionList.SetOptionTo(GodhomeConfig.GodhomeBossMusic.Value ? 0 : 1);
        }
    }

    /// <summary>玩家左右切换（MenuSetting.UpdateSetting）：0 = 神居，1 = 原版。</summary>
    internal static void Write(int settingIndex)
    {
        bool on = settingIndex == 0;
        if (GodhomeConfig.GodhomeBossMusic.Value != on)
        {
            GodhomeConfig.GodhomeBossMusic.Value = on;
            GodhomePlugin.Log.LogInfo($"[Godhome] 神居战斗音乐 / Godhome battle music: {(on ? "神居 / Godhome" : "原版 / original")}");
        }
    }

    /// <summary>音频界面的“恢复默认”之后（UIManager.DefaultAudioMenuSettings 的后缀）。</summary>
    internal static void AfterAudioDefaults()
    {
        try
        {
            GodhomeConfig.GodhomeBossMusic.Value = (bool)GodhomeConfig.GodhomeBossMusic.DefaultValue;
            if (row != null)
            {
                row.RefreshMenuControls();
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 神居战斗音乐恢复默认出错 / resetting the Godhome battle music option failed: {e.Message}");
        }
    }

    private static void Failed(string why)
    {
        if (why != lastFailure)
        {
            lastFailure = why;
            GodhomePlugin.Log.LogWarning($"[Godhome] 音频设置里的“神居战斗音乐” / the Godhome battle music option: {why}（改 BepInEx 配置 Audio.GodhomeBossMusic 也行 / the BepInEx config Audio.GodhomeBossMusic works too）");
        }
    }

    private static void Ensure(UIManager ui)
    {
        MenuScreen? screen = ui.audioMenuScreen;
        MenuSetting? voice = ui.playerVoiceSetting;
        MenuOptionHorizontal? tplOpt = voice != null ? voice.optionList : null;
        if (screen == null || voice == null || tplOpt == null)
        {
            Failed($"找不到音频界面或“玩家语音”那一行 / audio menu or player voice row not found (screen={screen != null} voice={voice != null} option={tplOpt != null})");
            return;
        }
        if (row != null && row.transform.IsChildOf(screen.transform))
        {
            return;
        }
        row = null;
        Transform tplRow = RowRoot(tplOpt.transform, screen.transform);
        GameObject go = Object.Instantiate(tplRow.gameObject, tplRow.parent, false);
        MenuOptionHorizontal? opt = null;
        string texts;
        try
        {
            go.name = RowName;
            go.transform.SetSiblingIndex(tplRow.GetSiblingIndex() + 1);
            opt = go.GetComponentsInChildren<MenuOptionHorizontal>(true).FirstOrDefault()
                ?? throw new InvalidOperationException("复制品里没有选项组件 / no option in the copy");
            SetUpOption(opt, go.transform);
            texts = SetUpTexts(opt, go.transform);
        }
        catch
        {
            // 到这里只改过复制品（和给它复制的那块说明）：整个删掉，界面照原样。
            if (opt != null && opt.descriptionText != null && !opt.descriptionText.transform.IsChildOf(go.transform)
                && opt.descriptionText.name == RowName + " Description")
            {
                Object.Destroy(opt.descriptionText.gameObject);
            }
            Object.Destroy(go);
            throw;
        }
        // 从这里起要改导航和别的行的位置：先记下这一行，后面哪步出错也不删它、不重搭（Codex 审查：删掉会留下指向空物体的导航，
        // 重搭会把下面的行再挪一次）。出错就记日志，界面上这一行还在，只是可能连不上导航或位置不对。
        row = opt;
        string nav = Link(screen, tplOpt, opt);
        string layout = Place(tplRow, go.transform, screen.transform);
        lastFailure = "";
        GodhomePlugin.Log.LogInfo($"[Godhome] 音频设置加了“神居战斗音乐” / added the Godhome battle music option: 照 {PathOf(tplRow)} 复制；{texts}；{nav}；{layout}");
        if (GodhomeConfig.DebugMode.Value)
        {
            // 调试：把界面结构写下来，对照原版检查位置、文字。写不了只记日志。
            try
            {
                string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "Godhome");
                System.IO.Directory.CreateDirectory(dir);
                GodhomePlugin.Log.LogInfo("[Godhome] 界面结构 / UI dump: " + UiDump.Write(System.IO.Path.Combine(dir, "ui-dump-audio.txt")));
            }
            catch (Exception e)
            {
                GodhomePlugin.Log.LogWarning($"[Godhome] 写界面结构出错 / UI dump failed: {e.Message}");
            }
        }
    }

    /// <summary>选项所在的那一行：从选项往上找，到再往上就会包进别的可选项为止（标签、说明可能和选项分开挂在行下面）。</summary>
    private static Transform RowRoot(Transform option, Transform screen)
    {
        Transform t = option;
        while (t.parent != null && t.parent != screen && t.parent.GetComponentsInChildren<Selectable>(true).Length == 1)
        {
            t = t.parent;
        }
        return t;
    }

    private static void SetUpOption(MenuOptionHorizontal opt, Transform root)
    {
        // 读写设置的 MenuSetting 要是复制品自己的；“玩家语音”的 MenuSetting 不在这一行里的话就自己加一个，绝不碰原来那个。
        MenuSetting? set = opt.menuSetting;
        if (set == null || !set.transform.IsChildOf(root))
        {
            set = opt.GetComponent<MenuSetting>();
            if (set == null || !set.transform.IsChildOf(root))
            {
                set = opt.gameObject.AddComponent<MenuSetting>();
            }
        }
        set.settingType = OurType;
        if (opt.transform != root)
        {
            // 复制品里的选项物体还叫 PlayerVoiceOption：改个名，免得按名字找“玩家语音”的找到这一行。
            opt.gameObject.name = "GodhomeBattleMusicOption";
        }
        set.optionList = opt;
        opt.menuSetting = set;
        opt.optionList = new[] { "MUSIC_OPTION_GODHOME", "MUSIC_OPTION_ORIGINAL" };
        opt.localizeText = true;
        opt.sheetTitle = L.Sheet;
        opt.selectedOptionIndex = GodhomeConfig.GodhomeBossMusic.Value ? 0 : 1;
        // 滚动即生效（和“玩家语音”一样），不要“应用”按钮。
        opt.applySettingOn = MenuOptionHorizontal.ApplyOnType.Scroll;
        opt.applyButton = null;
        Traverse.Create(opt).Field("hasApplyButton").SetValue(false);
        if (opt.refreshListOnChange != null && !opt.refreshListOnChange.transform.IsChildOf(root))
        {
            // 原来那行改了会让列表重排；我们这行不影响别的行。
            opt.refreshListOnChange = null;
        }
    }

    /// <summary>换文字：标签、说明（说明如果是整个界面共用的一块，复制一块给这一行）。返回给日志看的说明。</summary>
    private static string SetUpTexts(MenuOptionHorizontal opt, Transform root)
    {
        var notes = new List<string>();
        Transform? desc = null;
        if (opt.descriptionText != null)
        {
            Animator d = opt.descriptionText;
            if (!d.transform.IsChildOf(root))
            {
                GameObject copy = Object.Instantiate(d.gameObject, d.transform.parent, false);
                copy.name = RowName + " Description";
                opt.descriptionText = copy.GetComponent<Animator>();
                notes.Add($"说明是共用的 {d.name}，复制了一块 / shared description copied");
            }
            desc = opt.descriptionText.transform;
            notes.Add($"说明 / description: {Localize(desc, null, "MUSIC_OPTION_DESC", opt.optionText)} 处");
        }
        notes.Add($"标签 / label: {Localize(root, desc, "MUSIC_OPTION", opt.optionText)} 处");
        return string.Join("，", notes);
    }

    /// <summary>
    /// 把 under 下面（跳过 skip 下面、跳过选项本身的文字）的文字换成我们的键：有 AutoLocalizeTextUI 就改它的表和键（换语言时游戏自己刷新），
    /// 没有就直接写字。返回改了几处。
    /// </summary>
    private static int Localize(Transform under, Transform? skip, string key, Text? optionText)
    {
        int n = 0;
        var done = new HashSet<Text>();
        foreach (AutoLocalizeTextUI a in under.GetComponentsInChildren<AutoLocalizeTextUI>(true))
        {
            if (skip != null && a.transform.IsChildOf(skip))
            {
                continue;
            }
            Text field = LocalizedField(a);
            if (field != null && field == optionText)
            {
                continue;
            }
            LegacySheet(a) = "";
            LegacyKey(a) = "";
            a.Text = new LocalisedString(L.Sheet, key);
            if (field != null)
            {
                done.Add(field);
            }
            n++;
        }
        if (n > 0)
        {
            return n;
        }
        foreach (Text t in under.GetComponentsInChildren<Text>(true))
        {
            if ((skip != null && t.transform.IsChildOf(skip)) || t == optionText || done.Contains(t))
            {
                continue;
            }
            t.text = L.Get(key);
            n++;
        }
        return n;
    }

    /// <summary>上下键导航：界面有 MenuButtonList 就把这一行插进它的列表（游戏自己连上下），没有就手动连在“玩家语音”下面。</summary>
    private static string Link(MenuScreen screen, MenuOptionHorizontal after, MenuOptionHorizontal ours)
    {
        foreach (MenuButtonList list in screen.GetComponentsInChildren<MenuButtonList>(true).Concat(screen.GetComponentsInParent<MenuButtonList>(true)))
        {
            var field = AccessTools.Field(typeof(MenuButtonList), "entries");
            if (field?.GetValue(list) is not Array entries)
            {
                continue;
            }
            Type entryType = entries.GetType().GetElementType()!;
            var selectable = AccessTools.Field(entryType, "selectable");
            int at = -1;
            for (int i = 0; i < entries.Length; i++)
            {
                if (ReferenceEquals(selectable.GetValue(entries.GetValue(i)), after))
                {
                    at = i;
                    break;
                }
            }
            if (at < 0)
            {
                continue;
            }
            object entry = Activator.CreateInstance(entryType, true)!;
            selectable.SetValue(entry, ours);
            Array grown = Array.CreateInstance(entryType, entries.Length + 1);
            for (int i = 0, j = 0; i < grown.Length; i++)
            {
                grown.SetValue(i == at + 1 ? entry : entries.GetValue(j++), i);
            }
            field.SetValue(list, grown);
            list.SetupActive();
            return $"插进菜单列表 {list.name} 第 {at + 2} 项 / inserted into the menu list";
        }
        Selectable? down = after.navigation.selectOnDown;
        MenuClone.Link(ours, after, down);
        Navigation n = after.navigation;
        n.mode = Navigation.Mode.Explicit;
        n.selectOnDown = ours;
        after.navigation = n;
        if (down != null)
        {
            Navigation dn = down.navigation;
            dn.mode = Navigation.Mode.Explicit;
            dn.selectOnUp = ours;
            down.navigation = dn;
        }
        return $"手动连在“玩家语音”下面 / linked under player voice (下 / down: {(down != null ? down.name : "-")})";
    }

    /// <summary>
    /// 位置：父物体有布局组件就交给它（已经排在“玩家语音”后面）。没有就放在“玩家语音”下面一行（行距取它和上面一行的距离），
    /// 同一层里在它下面的东西（同样的锚点）往下挪一行；再往上几层里排在这一块下面的（例如“恢复默认”“返回”按钮）也挪。
    /// </summary>
    private static string Place(Transform tplRow, Transform ours, Transform screen)
    {
        if (tplRow.parent != null && tplRow.parent.GetComponent<LayoutGroup>() != null)
        {
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)tplRow.parent);
            return $"父物体 {tplRow.parent.name} 自己排版 / parent layout group";
        }
        if (tplRow is not RectTransform tpl || ours is not RectTransform rt)
        {
            return "不是界面物体，没挪 / not a RectTransform, not moved";
        }
        float step = RowStep(tpl);
        rt.anchoredPosition = tpl.anchoredPosition - new Vector2(0f, step);
        int moved = 0;
        Transform level = tplRow;
        float levelY = tpl.anchoredPosition.y;
        while (level.parent != null && level != screen)
        {
            foreach (Transform s in level.parent)
            {
                if (s == level || s == ours || s is not RectTransform sr || level is not RectTransform lr)
                {
                    continue;
                }
                if (sr.anchorMin == lr.anchorMin && sr.anchorMax == lr.anchorMax && sr.anchoredPosition.y < levelY - 1f)
                {
                    sr.anchoredPosition -= new Vector2(0f, step);
                    moved++;
                }
            }
            level = level.parent;
            levelY = level is RectTransform up ? up.anchoredPosition.y : 0f;
            if (level == screen)
            {
                break;
            }
        }
        return $"行距 / row step {step:0.#}，往下挪了 {moved} 个 / moved {moved} below";
    }

    /// <summary>行距：同一层里紧挨在上面、带可选项的那一行到它的距离；找不到就用它自己的高度。</summary>
    private static float RowStep(RectTransform tpl)
    {
        float best = float.MaxValue;
        foreach (Transform s in tpl.parent)
        {
            if (s == tpl || s is not RectTransform sr || sr.anchorMin != tpl.anchorMin || sr.anchorMax != tpl.anchorMax
                || s.GetComponentInChildren<Selectable>(true) == null)
            {
                continue;
            }
            float d = sr.anchoredPosition.y - tpl.anchoredPosition.y;
            if (d > 1f && d < best)
            {
                best = d;
            }
        }
        if (best < float.MaxValue)
        {
            return best;
        }
        return tpl.rect.height > 1f ? tpl.rect.height : 60f;
    }

    private static string PathOf(Transform t)
    {
        string p = t.name;
        for (Transform? x = t.parent; x != null && p.Count(c => c == '/') < 3; x = x.parent)
        {
            p = x.name + "/" + p;
        }
        return p;
    }
}

[HarmonyPatch(typeof(UIManager), nameof(UIManager.GoToAudioMenu))]
internal static class AudioMenuOpenPatch
{
    private static void Prefix(UIManager __instance) => MusicOption.BeforeAudioMenu(__instance);
}

[HarmonyPatch(typeof(UIManager), nameof(UIManager.DefaultAudioMenuSettings))]
internal static class AudioMenuDefaultsPatch
{
    private static void Postfix() => MusicOption.AfterAudioDefaults();
}

/// <summary>“神居战斗音乐”那一行的 MenuSetting 从 BepInEx 配置读值；别的设置照常。</summary>
[HarmonyPatch(typeof(MenuSetting), nameof(MenuSetting.RefreshValueFromGameSettings))]
internal static class MusicSettingRefreshPatch
{
    private static bool Prefix(MenuSetting __instance)
    {
        if (__instance.settingType != MusicOption.OurType)
        {
            return true;
        }
        MusicOption.Refresh(__instance);
        return false;
    }
}

/// <summary>“神居战斗音乐”那一行的 MenuSetting 写进 BepInEx 配置；别的设置照常。</summary>
[HarmonyPatch(typeof(MenuSetting), nameof(MenuSetting.UpdateSetting))]
internal static class MusicSettingUpdatePatch
{
    private static bool Prefix(MenuSetting __instance, int settingIndex)
    {
        if (__instance.settingType != MusicOption.OurType)
        {
            return true;
        }
        MusicOption.Write(settingIndex);
        return false;
    }
}
