using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Godhome;

/// <summary>连战休息房左侧的生命血茧。每扇门每种束缚只计一次，一个休息房只生成一茧。</summary>
internal sealed class PantheonLifeblood : MonoBehaviour, IHitResponder
{
    private const string Pool = "localpoolprefabs_assets_lifeblood";
    // 这些 prefab 是场景的间接资源，没有自己的 Addressables 条目。只加载 prefab 包时，冷启动缺少贴图和动画。
    private static readonly string[] LifebloodArt = { "tk2dcollections_assets_lifeblood", "tk2danimations_assets_lifeblood", "shaders_assets_all" };
    private static readonly string[] FlyerAssets = LifebloodArt.Concat(new[] { "globalpoolprefabs_assets_all", "sharedeffects_assets_all", "journalrecords",
        "camerashake", "sfxdynamic_assets_shared", "sfxstatic_assets_shared", "sfxstatic_assets_areabellshared" }).ToArray();
    private AsyncOperationHandle<GameObject> flyerAsset;
    private AsyncOperationHandle<GameObject> globAsset;
    private GameObject? flyer;
    private Collider2D? shell;
    private int count;

    internal static int CompletedBindings(GodhomeSaveData records)
    {
        int marks = 0;
        foreach (PantheonDef door in PantheonCatalog.All)
        {
            if (records.Pantheons.TryGetValue(door.Id, out var record) && record.Completed)
            {
                marks += PantheonMenu.Order.Count(b => record.AllBindings || record.Bound(b));
            }
        }
        return marks;
    }

    internal static int SeedCount(GodhomeSaveData records) => SeedsFor(CompletedBindings(records));

    private static int SeedsFor(int marks) => marks >= 16 ? 5 : marks >= 12 ? 4 : marks >= 8 ? 3 : 0;

    internal static void RefreshHub(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance))
        {
            return;
        }
        int marks = CompletedBindings(GodhomePlugin.Instance.Records);
        bool open = SeedsFor(marks) > 0;
        // 前作的装饰脚本直接查 PlayerData 字段，绕过门锁调用的 GetBool。等场景激活后再更新。
        if (scene.name == Hk1Lobby.Atrium && scene.GetRootGameObjects().FirstOrDefault(r => r.name == "blue_vine_set") is { } vines)
        {
            if (vines.TryGetComponent<DeactivateIfPlayerdataFalse>(out var gate))
            {
                gate.enabled = false;
            }
            vines.SetActive(open);
        }
        if (scene.name == Hk1Lobby.BlueRoom && open && scene.GetRootGameObjects().FirstOrDefault(r => r.name == "gg_blue_core") is { } core)
        {
            core.SetActive(false);
        }
        GodhomePlugin.Log.LogInfo($"[Godhome] 蓝血门 / lifeblood door: {scene.name}, slot {GameManager.instance.profileID}, bindings {marks}, seeds {SeedsFor(marks)}");
    }

    // 原版门心、藤蔓和蓝茧会在 Start 里读取前作字段。温泉加载后先停掉原版开关，
    // 等玩家实际抵达、连战状态已切到 Rest 时再读取该槽记录并显示。
    internal static void PrepareSpa(GameObject[] roots)
    {
        if (roots.FirstOrDefault(r => r.name == "blue stuff") is not { } vines)
        {
            return;
        }
        if (vines.TryGetComponent<DeactivateIfPlayerdataFalse>(out var gate))
        {
            gate.enabled = false;
        }
        if (vines.TryGetComponent<PlayMakerFSM>(out var bindings))
        {
            bindings.enabled = false;
        }
        if (vines.GetComponentInChildren<HealthCocoon>(true) is { } cocoon)
        {
            cocoon.enabled = false;
            if (cocoon.TryGetComponent<PersistentBoolItem>(out var persistent))
            {
                persistent.enabled = false;
            }
            // Hit 调用 IHitResponder 时不检查组件的 enabled，配好蓝虫后才开放茧的碰撞。
            cocoon.gameObject.SetActive(false);
        }
    }

    internal static void Arrive(Scene scene)
    {
        var mode = ModeController.Instance;
        if (mode?.Run == null || mode.State != LoomState.Rest || !scene.IsValid() || !scene.isLoaded
            || !GodhomeSave.IsGodhome(GameManager.UnsafeInstance))
        {
            return;
        }
        GameObject[] roots = scene.GetRootGameObjects();
        if (roots.Any(r => r.GetComponent<PantheonLifeblood>() != null))
        {
            return;
        }
        int marks = CompletedBindings(GodhomePlugin.Instance.Records);
        int seeds = SeedsFor(marks);
        GodhomePlugin.Log.LogInfo($"[Godhome] 休息房蓝血 / rest lifeblood: {scene.name}, slot {GameManager.instance.profileID}, bindings {marks}, seeds {seeds}");
        GameObject? vines = scene.name == Hk1Lobby.Spa ? roots.FirstOrDefault(r => r.name == "blue stuff") : null;
        var cocoon = vines != null ? vines.GetComponentInChildren<HealthCocoon>(true) : null;
        if (vines != null)
        {
            vines.SetActive(seeds > 0);
        }
        if (seeds == 0)
        {
            return;
        }
        var go = new GameObject("Godhome Lifeblood Cocoon");
        SceneManager.MoveGameObjectToScene(go, scene);
        var reward = go.AddComponent<PantheonLifeblood>();
        reward.count = seeds;
        reward.StartCoroutine(reward.Load(cocoon, roots));
    }

    private IEnumerator Load(HealthCocoon? cocoon, GameObject[] roots)
    {
        yield return null;
        // 在前作场景优先使用 Health Scuttler。部分重打包版本不能反序列化旧版喷出物的 prefab 字段。
        GameObject? seed = cocoon != null ? Resources.FindObjectsOfTypeAll<ScuttlerControl>()
            .FirstOrDefault(s => s.name == "Health Scuttler" && !s.gameObject.scene.IsValid())?.gameObject : null;
        if (seed == null)
        {
            flyerAsset = SylphsongEffects.Borrow<GameObject>(Pool, "Assets/Prefabs/Items/Health Flyer.prefab", FlyerAssets);
            if (flyerAsset.IsValid())
            {
                yield return flyerAsset;
                seed = flyerAsset.Status == AsyncOperationStatus.Succeeded ? flyerAsset.Result : null;
            }
        }
        if (seed == null)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 休息点没有可用的生命籽 / rest lifeseed prefab unavailable: {(flyerAsset.IsValid() ? flyerAsset.OperationException?.Message : Pool)}");
            yield break;
        }
        if (cocoon != null)
        {
            ConfigureCocoon(cocoon, seed, count);
            cocoon.gameObject.SetActive(true);
            cocoon.enabled = true;
            GodhomePlugin.Log.LogInfo($"[Godhome] 原版蓝茧 / spa cocoon: {cocoon.transform.position}, active {cocoon.gameObject.activeInHierarchy}, {count} × {seed.name}");
            yield break;
        }

        // 丝之歌的备用长椅房，用本作蓝果的画面和生命血飞虫。果实本身没有拾取行为。
        var bench = roots.SelectMany(r => r.GetComponentsInChildren<PlayMakerFSM>(true)).FirstOrDefault(pm => pm.FsmName == "Bench Control");
        if (bench == null)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 找不到长椅 / no bench for lifeblood cocoon in {gameObject.scene.name}");
            yield break;
        }
        globAsset = SylphsongEffects.Borrow<GameObject>(Pool, "Assets/Prefabs/Items/Blue Glob.prefab", LifebloodArt);
        if (!globAsset.IsValid())
        {
            GodhomePlugin.Log.LogWarning("[Godhome] 休息房蓝果无法加载 / no Blue Glob asset location");
            yield break;
        }
        yield return globAsset;
        if (globAsset.Status != AsyncOperationStatus.Succeeded || globAsset.Result.GetComponent<tk2dSprite>() is not { } glob)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 蓝果没有贴图 / Blue Glob sprite unavailable: {globAsset.OperationException}");
            yield break;
        }
        flyer = seed;
        transform.position = bench.transform.position + new Vector3(-4f, 0.8f, 0f);
        gameObject.layer = seed.layer;
        var sprite = tk2dSprite.AddComponent(gameObject, glob.Collection, glob.spriteId);
        sprite.scale = Vector3.one * 1.8f;
        var box = gameObject.AddComponent<BoxCollider2D>();
        Bounds bounds = sprite.GetBounds();
        box.offset = bounds.center;
        box.size = bounds.size;
        box.isTrigger = true;
        shell = box;
        GodhomePlugin.Log.LogInfo($"[Godhome] 备用蓝茧 / bench cocoon: {transform.position}, {count} × {seed.name}");
    }

    private static void ConfigureCocoon(HealthCocoon cocoon, GameObject seed, int seeds)
    {
        // 丝之歌保留了原茧的打击、碎片、声音和抛出逻辑，删掉了前作的 SetScuttlerAmount。
        FieldInfo field = AccessTools.Field(typeof(HealthCocoon), "flingPrefabs");
        var entries = (Array?)field.GetValue(cocoon);
        Type type = field.FieldType.GetElementType()!;
        FieldInfo prefab = AccessTools.Field(type, "Prefab");
        var valid = entries?.Cast<object>().Where(e => e != null && (GameObject?)prefab.GetValue(e) != null).ToList()
            ?? new List<object>();
        object? bugs = valid.Find(e =>
        {
            var item = (GameObject)prefab.GetValue(e);
            return item == seed || item.GetComponent<ScuttlerControl>() != null || item.GetComponent<HealthFlyer>() != null;
        });
        if (bugs == null)
        {
            bugs = Activator.CreateInstance(type);
            prefab.SetValue(bugs, seed);
            AccessTools.Field(type, "MinSpeed").SetValue(bugs, 10f);
            AccessTools.Field(type, "MaxSpeed").SetValue(bugs, 15f);
            AccessTools.Field(type, "MinAngle").SetValue(bugs, 40f);
            AccessTools.Field(type, "MaxAngle").SetValue(bugs, 140f);
            valid.Add(bugs);
        }
        AccessTools.Field(type, "MinAmount").SetValue(bugs, seeds);
        AccessTools.Field(type, "MaxAmount").SetValue(bugs, seeds);
        var configured = Array.CreateInstance(type, valid.Count);
        valid.ToArray().CopyTo(configured, 0);
        field.SetValue(cocoon, configured);
        // 旧茧没有丝之歌新增的震屏配置。
        var shake = AccessTools.Field(typeof(HealthCocoon), "deathCameraShake");
        if (shake.GetValue(cocoon) == null)
        {
            shake.SetValue(cocoon, new CameraShakeTarget());
        }
    }

    public IHitResponder.HitResponse Hit(HitInstance hit)
    {
        if (shell == null || !shell.enabled || flyer == null || !hit.IsFirstHit || !hit.IsNailDamage)
        {
            return IHitResponder.Response.None;
        }
        shell.enabled = false;
        GetComponent<MeshRenderer>().enabled = false;
        for (int i = 0; i < count; i++)
        {
            var bug = Instantiate(flyer, transform.position, Quaternion.identity, transform);
            bug.SetActive(true);
            bug.GetComponent<Rigidbody2D>().linearVelocity = new Vector2(UnityEngine.Random.Range(-6f, 6f), 10f);
        }
        return IHitResponder.Response.GenericHit;
    }

    private void OnDestroy()
    {
        if (flyerAsset.IsValid())
        {
            Addressables.Release(flyerAsset);
        }
        if (globAsset.IsValid())
        {
            Addressables.Release(globAsset);
        }
    }
}
