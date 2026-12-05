using System;
using System.Collections;
using System.IO;
using BepInEx;
using GlobalEnums;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Godhome;

/// <summary>
/// [Godhome] 调试（Debug.Enabled 且 Debug.AudioMenuCheck）：标题画面上自动打开“选项 → 音频”，看“神居战斗音乐”那一行
/// 搭得对不对：截图（连界面）、选中它、左右各切一次（最后回到原来的值）、记下上下导航。只在标题画面跑一次，不读档。
/// 截图在 BepInEx\Godhome\shots\audiomenu-时间\；Debug.QuitAfterSelfTest 开着就之后退出游戏。
/// </summary>
internal sealed class AudioMenuCheck : MonoBehaviour
{
    internal static void Install(GameObject host)
    {
        if (GodhomeConfig.DebugMode.Value && GodhomeConfig.DebugAudioMenuCheck.Value)
        {
            host.AddComponent<AudioMenuCheck>();
        }
    }

    private string dir = "";

    private static void Log(string s) => GodhomePlugin.Log.LogInfo("[Godhome] 音频界面检查 / audio menu check: " + s);

    private IEnumerator Start()
    {
        dir = Path.Combine(Paths.BepInExRootPath, "Godhome", "shots", "audiomenu-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(dir);
        float since = -1f;
        float deadline = Time.unscaledTime + 180f;
        while (true)
        {
            GameManager gm = GameManager.UnsafeInstance;
            // 不用 UIManager.instance：还没有 UIManager 时它每次都记一条错误日志（标题画面出来前每帧一条）。
            UIManager? ui0 = gm != null ? gm.ui : null;
            bool title = gm != null && gm.IsMenuScene() && ui0 != null && ui0.menuState == MainMenuState.MAIN_MENU;
            if (title)
            {
                if (since < 0f)
                {
                    since = Time.unscaledTime;
                }
                if (Time.unscaledTime - since >= 4f)
                {
                    break;
                }
            }
            else
            {
                since = -1f;
            }
            if (Time.unscaledTime > deadline)
            {
                Log("等不到标题画面，不查 / the title screen never came; skipped");
                yield break;
            }
            yield return null;
        }
        UIManager ui = GameManager.instance.ui;
        Log($"开始 / start（设置 / setting = {GodhomeConfig.GodhomeBossMusic.Value}）");
        ui.UIGoToOptionsMenu();
        yield return new WaitForSecondsRealtime(2f);
        yield return Shot("1-options");
        ui.UIGoToAudioMenu();
        yield return new WaitForSecondsRealtime(2.5f);
        yield return Shot("2-audio");
        MenuOptionHorizontal? row = MusicOption.Row;
        if (row == null)
        {
            Log("没有“神居战斗音乐”那一行 / the row is missing");
            yield return Finish(ui);
            yield break;
        }
        Log($"行 / row: active {row.gameObject.activeInHierarchy} interactable {row.interactable} 文字 / text '{(row.optionText != null ? row.optionText.text : "-")}'，"
            + $"上 / up {Name(row.navigation.selectOnUp)} 下 / down {Name(row.navigation.selectOnDown)}；"
            + $"玩家语音 / player voice 下 / down {Name(ui.playerVoiceSetting != null && ui.playerVoiceSetting.optionList != null ? ui.playerVoiceSetting.optionList.navigation.selectOnDown : null)}");
        UIManager.HighlightSelectableNoSound(row);
        yield return new WaitForSecondsRealtime(1f);
        yield return Shot("3-selected");
        bool before = GodhomeConfig.GodhomeBossMusic.Value;
        Move(row, MoveDirection.Right);
        yield return new WaitForSecondsRealtime(1f);
        Log($"右切一次 / right once: 设置 / setting {before} → {GodhomeConfig.GodhomeBossMusic.Value}，文字 / text '{(row.optionText != null ? row.optionText.text : "-")}'");
        yield return Shot("4-switched");
        Move(row, MoveDirection.Left);
        yield return new WaitForSecondsRealtime(1f);
        Log($"左切一次 / left once: 设置 / setting {GodhomeConfig.GodhomeBossMusic.Value}（应回到 / should be back to {before}），文字 / text '{(row.optionText != null ? row.optionText.text : "-")}'");
        yield return Shot("5-back");
        // 选中下面一行，看导航和说明文字有没有跟着换。
        Selectable? down = row.navigation.selectOnDown;
        if (down != null)
        {
            UIManager.HighlightSelectableNoSound(down);
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("6-below");
        }
        yield return Finish(ui);
    }

    private IEnumerator Finish(UIManager ui)
    {
        ui.UIGoToOptionsMenu();
        yield return new WaitForSecondsRealtime(1.5f);
        ui.UIGoToMainMenu();
        yield return new WaitForSecondsRealtime(1.5f);
        Log($"完成，截图在 / done, shots in {dir}");
        if (GodhomeConfig.DebugQuitAfterSelfTest.Value)
        {
            Log("退出游戏 / quitting");
            Application.Quit();
        }
    }

    private IEnumerator Shot(string name)
    {
        string path = Path.Combine(dir, name + ".jpg");
        yield return Shots.CaptureWithUi(path);
        Log($"截图 / shot {name}: {(File.Exists(path) ? "ok" : "没有 / missing")}");
    }

    private static void Move(Selectable s, MoveDirection d)
    {
        var e = new AxisEventData(EventSystem.current) { moveDir = d };
        ExecuteEvents.Execute(s.gameObject, e, ExecuteEvents.moveHandler);
    }

    private static string Name(Selectable? s) => s != null ? s.name : "-";
}
