using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace Godhome;

/// <summary>
/// [Godhome] 前作温泉长椅上风灵谣回丝的光效和音效（0.10.8，PR #2；加丝本身在 PantheonRestBench）。
/// 本作长椅的 Eva Heal FSM 从全局对象池取光效预制体、放一个音效；前作长椅没有这个 FSM，这里直接从游戏的资源包借同样的两样：
/// 光效 Silk_Recharge_glow（localpoolprefabs_assets_bench 包），音效 focus_ready（herosfxstatic_assets_all 包）。
/// 借的方式和 SanctumAudio 借拉杆音效一样（GameAssetBundle.Find 找包，再按包里的路径取）；借不到只记警告，照样回丝，只是没有光和声音。
/// 组件销毁时归还。
/// </summary>
internal sealed class SylphsongEffects : MonoBehaviour
{
    private AsyncOperationHandle<GameObject> glowAsset;
    private AsyncOperationHandle<AudioClip> soundAsset;

    /// <summary>这一轮回丝的光效实例（光效预制体自己的 FSM：收到 MAX / STOP 淡出）。</summary>
    private PlayMakerFSM? glow;

    private void Start()
    {
        glowAsset = Borrow<GameObject>("localpoolprefabs_assets_bench", "Assets/Sprites/Effects/Bench_Silk_Recharge/Silk_Recharge_glow.prefab");
        soundAsset = Borrow<AudioClip>("herosfxstatic_assets_all", "Assets/Audio/SFX/Heroes/Knight/focus_ready.wav");
    }

    internal static AsyncOperationHandle<T> Borrow<T>(string group, string path, params string[] dependencies) where T : UnityEngine.Object
    {
        try
        {
            var bundle = GameAssetBundle.Find(group);
            var provider = Addressables.ResourceManager.ResourceProviders.OfType<BundledAssetProvider>().FirstOrDefault();
            if (bundle != null && provider != null)
            {
                var bundles = new List<IResourceLocation> { bundle };
                foreach (string dependency in dependencies)
                {
                    if (GameAssetBundle.Find(dependency) is { } location)
                    {
                        bundles.Add(location);
                    }
                }
                var asset = new ResourceLocationBase(path, path, provider.ProviderId, typeof(T), bundles.ToArray());
                return Addressables.ResourceManager.ProvideResource<T>(asset);
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 休息房资源加载失败 / rest room asset {path}: {e.Message}");
        }
        return default;
    }

    /// <summary>加了一格丝：第一次时在主角脚下放出光效（位置照 Eva Heal：主角位置往下 0.367685），每次放一声音效（音高 0.9–1.1）。</summary>
    internal void Pulse(Transform hero)
    {
        if (glow == null && glowAsset.IsValid() && glowAsset.IsDone && glowAsset.Status == AsyncOperationStatus.Succeeded)
        {
            var effect = Instantiate(glowAsset.Result, hero.position + Vector3.down * 0.367685f, Quaternion.identity, transform);
            glow = effect.GetComponent<PlayMakerFSM>();
            if (glow == null)
            {
                Destroy(effect);
            }
        }
        if (soundAsset.IsValid() && soundAsset.IsDone && soundAsset.Status == AsyncOperationStatus.Succeeded)
        {
            new AudioEvent { Clip = soundAsset.Result, PitchMin = 0.9f, PitchMax = 1.1f, Volume = 1f }.SpawnAndPlayOneShot(transform.position);
        }
    }

    /// <summary>这一轮回丝结束：丝满了发 MAX，中途起身发 STOP（照 Eva Heal 的 Silk Maxed / Inert），一秒后收回光效实例。</summary>
    internal void End(bool full)
    {
        if (glow != null)
        {
            // 光效是自己 Instantiate 的。给淡出动作留出时间，之后收回这一轮的实例。
            Destroy(glow.gameObject, 1f);
            glow.SendEvent(full ? "MAX" : "STOP");
            glow = null;
        }
    }

    private void OnDestroy()
    {
        if (glowAsset.IsValid())
        {
            Addressables.Release(glowAsset);
        }
        if (soundAsset.IsValid())
        {
            Addressables.Release(soundAsset);
        }
    }
}
