using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.EventSystems;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Godhome;

/// <summary>手办屋直接打开门前的挑战画布。四个束缚照门前的方式切换，底下的按钮只关面板。</summary>
internal sealed class Hk1WorkshopMenu
{
    private static AsyncOperationHandle<GameObject>? holder;
    private static readonly AccessTools.FieldRef<BossDoorChallengeUIBindingButton, bool> Selected =
        AccessTools.FieldRefAccess<BossDoorChallengeUIBindingButton, bool>("selected");
    private static readonly AccessTools.FieldRef<BossDoorChallengeUIBindingButton, bool> Counted =
        AccessTools.FieldRefAccess<BossDoorChallengeUIBindingButton, bool>("isCounted");
    private static readonly AccessTools.FieldRef<int> Count =
        AccessTools.StaticFieldRefAccess<int>(AccessTools.Field(typeof(BossDoorChallengeUIBindingButton), "currentAmount"));
    private static readonly AccessTools.FieldRef<BossDoorChallengeUI, bool> AllSelected =
        AccessTools.FieldRefAccess<BossDoorChallengeUI, bool>("allPreviouslySelected");

    private readonly Binding initial;
    private readonly Action<Binding> changed;
    private readonly Action closed;
    private readonly float openedAt = Time.unscaledTime;
    private BossDoorChallengeUI? ui;
    private BossDoorChallengeUIBindingButton[] buttons = Array.Empty<BossDoorChallengeUIBindingButton>();
    private Text? hint;
    private CanvasGroup? group;
    private bool shown;
    private bool iconsReady;
    private bool hiding;
    private float hideStarted;
    private bool inputEnabled;
    private bool hidden;
    private bool accepting, navigation, mouse;
    private InputHandler? input;
    private EventSystem? events;
    private InControl.HollowKnightInputModule? module;
    private GameObject? focus;

    internal Hk1WorkshopMenu(Binding initial, Action<Binding> changed, Action closed)
    {
        this.initial = initial;
        this.changed = changed;
        this.closed = closed;
    }

    /// <summary>已经在关（取消或 Hide）：这时 Tick 返回 false 是关得太久，不是面板打不开。</summary>
    internal bool Hiding => hiding;

    internal static void BeginLoad()
    {
        if (holder is { } h && h.IsValid())
        {
            if (h.Status != AsyncOperationStatus.Failed)
            {
                return;
            }
            Addressables.Release(h);
        }
        holder = Hk1Assets.LoadBindingsHolder();
    }

    internal bool Tick()
    {
        if (!shown)
        {
            if (holder is not { } h || !h.IsValid() || h.Status == AsyncOperationStatus.Failed)
            {
                return false;
            }
            if (!h.IsDone)
            {
                return Time.unscaledTime - openedAt < 10f;
            }
            GameObject? prefab = Hk1Assets.FindPrefab(h.Result, "GG_Challenge_Door_Canvas", out _);
            if (prefab == null || EventSystem.current == null || InputHandler.Instance == null || UIManager.instance?.inputModule == null)
            {
                return false;
            }
            Show(prefab);
        }
        if (ui == null || !ui.gameObject.activeInHierarchy)
        {
            return false;
        }
        if (!iconsReady && SanctumArt.Has("inventory") && SanctumArt.Has("ui"))
        {
            Hk1Doors.DressBindings(ui);
            iconsReady = true;
        }
        if (hiding)
        {
            return Time.unscaledTime - hideStarted < 3f;
        }
        GameObject? selected = events != null ? events.currentSelectedGameObject : null;
        if (selected != focus)
        {
            focus = selected;
            int i = Array.FindIndex(buttons, b => b.gameObject == selected);
            hint!.text = i >= 0 ? PantheonMenu.Description(PantheonMenu.Order[i]) : "";
        }
        return true;
    }

    private void Show(GameObject prefab)
    {
        ui = Object.Instantiate(prefab.GetComponent<BossDoorChallengeUI>());
        ui.gameObject.SetActive(true);
        buttons = new[] { ui.boundNailButton, ui.boundHeartButton, ui.boundCharmsButton, ui.boundSoulButton };
        group = ui.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        iconsReady = SanctumArt.Has("inventory") && SanctumArt.Has("ui");
        Hk1Doors.DressBindings(ui);
        Hk1Text.Set(ui.titleTextSuper, "");
        Hk1Text.Set(ui.titleTextMain, L.Get("HALL_BINDINGS"));
        Hk1Text.Set(ui.descriptionText, L.Get("HALL_BINDINGS_DESC"));
        hint = ui.transform.Find("Panel/Binding_Title").GetComponent<Text>();
        Hk1Text.Set(hint, "");
        hint.resizeTextMaxSize = hint.fontSize;
        hint.resizeTextMinSize = Math.Min(14, hint.fontSize);
        hint.resizeTextForBestFit = true;

        Transform back = ui.transform.Find("Panel/BeginButton");
        Hk1Text.Set(back.Find("Text").GetComponent<Text>(), L.Get("CH_CANCEL"));
        // 只改本次画布的事件表。原按钮的 Submit 和 PointerClick 都连到了 Begin。
        EventTrigger trigger = back.GetComponent<EventTrigger>();
        foreach (EventTrigger.Entry entry in trigger.triggers)
        {
            if (entry.eventID is EventTriggerType.Submit or EventTriggerType.PointerClick or EventTriggerType.Cancel)
            {
                entry.callback = new EventTrigger.TriggerEvent();
                entry.callback.AddListener(_ => Hide());
            }
        }
        input = InputHandler.Instance;
        events = EventSystem.current;
        module = UIManager.instance.inputModule;
        accepting = input.acceptingInput;
        navigation = events.sendNavigationEvents;
        mouse = module.allowMouseInput;
        ui.OnHidden += OnHidden;
        shown = true;
        ui.Show();
        ui.StartCoroutine(Restore());
    }

    private IEnumerator Restore()
    {
        // Start 会重置四个按钮。等它结束再静默还原，并把计数交给原按钮的 OnDisable 对称扣除。
        yield return null;
        if (ui == null || hiding)
        {
            yield break;
        }
        bool all = initial == Binding.All;
        AllSelected(ui) = all;
        for (int i = 0; i < buttons.Length; i++)
        {
            BossDoorChallengeUIBindingButton b = buttons[i];
            if ((initial & PantheonMenu.Order[i]) != 0)
            {
                Selected(b) = true;
                Counted(b) = true;
                Count()++;
                b.iconImage.sprite = all ? b.allSelectedSprite : b.selectedSprite;
                Hk1Doors.FitIcon(b);
                b.chainAnimator.Play(all ? "Bind All" : "Bind", 0, 1f);
            }
            b.OnButtonSelected += OnSelected;
            b.OnButtonCancelled += MarkHiding;
        }
        while (ui != null && !hiding && !group!.interactable)
        {
            yield return null;
        }
        if (!hiding && group != null)
        {
            inputEnabled = true;
            group.blocksRaycasts = true;
        }
    }

    private void OnSelected()
    {
        if (hiding)
        {
            return;
        }
        Binding selected = Binding.None;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i].Selected)
            {
                selected |= PantheonMenu.Order[i];
            }
        }
        changed(selected);
    }

    private void MarkHiding()
    {
        if (hiding)
        {
            return;
        }
        hiding = true;
        hideStarted = Time.unscaledTime;
        inputEnabled |= group!.interactable;
        group.blocksRaycasts = false;
        group.interactable = false;
    }

    internal bool Hide()
    {
        if (ui == null || !shown)
        {
            return false;
        }
        if (!hiding)
        {
            // 在入场动画中取消时，别让 ShowSequence 随后再打开界面输入。
            ui.StopAllCoroutines();
            MarkHiding();
            ui.Hide();
        }
        return true;
    }

    private void OnHidden()
    {
        hidden = true;
        closed();
    }

    internal void Dispose()
    {
        if (ui != null)
        {
            ui.OnHidden -= OnHidden;
            foreach (BossDoorChallengeUIBindingButton b in buttons)
            {
                if (b != null)
                {
                    b.OnButtonSelected -= OnSelected;
                    b.OnButtonCancelled -= MarkHiding;
                    Hk1Doors.ForgetIcon(b);
                }
            }
            if (events != null && events.currentSelectedGameObject != null
                && events.currentSelectedGameObject.transform.IsChildOf(ui.transform))
            {
                events.SetSelectedGameObject(null);
            }
            // 强制关掉时立刻停掉进场协程；正常关闭让 OnHidden 返回，原协程还要恢复 HUD。
            if (!hidden)
            {
                ui.gameObject.SetActive(false);
            }
            Object.Destroy(ui.gameObject);
        }
        if (shown && !hidden && GameCameras.instance != null)
        {
            GameCameras.instance.HUDIn();
        }
        if (inputEnabled || (shown && group != null && group.interactable))
        {
            if (!navigation && events != null)
            {
                events.sendNavigationEvents = false;
            }
            if (!mouse && module != null)
            {
                module.allowMouseInput = false;
            }
            if (!accepting && input != null && input.acceptingInput)
            {
                input.StopAcceptingInput();
            }
        }
    }
}
