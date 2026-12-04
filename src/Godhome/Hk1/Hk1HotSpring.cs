using System.Linq;
using UnityEngine;

namespace Godhome;

/// <summary>前作神居三处温泉共用原场景的水域。进水后逐格回复，离水重新计时。</summary>
internal sealed class Hk1HotSpring : MonoBehaviour
{
    private const float HealthDelay = 1.25f;
    private const float HealthInterval = 1f;
    private BoxCollider2D water = null!;
    private Collider2D? body;
    private bool restStop;
    private float healthRemaining = HealthDelay;
    private float silkRemaining = PantheonRestBench.SylphsongDelay;
    private bool refilledTools;

    internal static void Prepare(GameObject[] roots)
    {
        GameObject? region = roots.FirstOrDefault(r => r.name == "Spa Region");
        if (region == null || !region.TryGetComponent<BoxCollider2D>(out var water)
            || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance) || region.GetComponent<Hk1HotSpring>() != null)
        {
            return;
        }
        foreach (PlayMakerFSM pm in region.GetComponents<PlayMakerFSM>())
        {
            if (pm.FsmName is "Heal HP" or "Heal Soul")
            {
                pm.enabled = false;
            }
        }
        var spring = region.AddComponent<Hk1HotSpring>();
        spring.water = water;
        spring.restStop = region.scene.name == Hk1Lobby.Spa;
    }

    private void OnDisable() => ResetTimers();

    private void ResetTimers()
    {
        healthRemaining = HealthDelay;
        silkRemaining = PantheonRestBench.SylphsongDelay;
        refilledTools = false;
    }

    private void Update()
    {
        var mode = ModeController.Instance;
        var gm = GameManager.UnsafeInstance;
        var hero = HeroController.SilentInstance;
        bool serving = restStop
            ? mode?.State == LoomState.Rest && mode.Run != null
            : mode?.State == LoomState.Lobby;
        if (!serving || !Hk1Lobby.Active || !GodhomeSave.IsGodhome(gm) || hero == null || hero.cState.dead
            || hero.cState.hazardRespawning || gm.IsInSceneTransition || gm.playerData.atBench || !water.enabled)
        {
            ResetTimers();
            return;
        }
        if (gm.IsGamePaused())
        {
            return;
        }
        if (body == null || body.gameObject != hero.gameObject)
        {
            body = hero.GetComponent<Collider2D>();
        }
        if (body == null || !body.enabled || !water.Distance(body).isOverlapped)
        {
            ResetTimers();
            return;
        }
        PlayerData pd = gm.playerData;
        healthRemaining -= Time.deltaTime;
        if (healthRemaining <= 0f)
        {
            healthRemaining = HealthInterval;
            if (!refilledTools)
            {
                RunToolSupply.RefillAtRest(pd, redOnly: true);
                refilledTools = true;
            }
            if (pd.health < pd.CurrentMaxHealth)
            {
                // AddHealth 在最后一格会写回未束缚的 maxHealth。补一格后跟原生治疗一样通知空面具。
                pd.health++;
                EventRegister.SendEvent(EventRegisterEvents.HeroHealed);
            }
        }
        silkRemaining -= Time.deltaTime;
        if (silkRemaining <= 0f)
        {
            silkRemaining = PantheonRestBench.SylphsongInterval;
            if (pd.silk < pd.CurrentSilkMax)
            {
                hero.AddSilk(1, false);
            }
        }
    }
}
