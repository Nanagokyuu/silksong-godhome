using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Godhome;

/// <summary>
/// [Godhome] 前作手办屋（GG_Workshop）的环境光 defaultColor 是纯黑 (0, 0, 0)（靠场景里的聚光灯和角色光照亮石像和地面）：
/// 前作小骑士的精灵不吃环境光，照样是全亮的；丝之歌大黄蜂的材质（Sprites/Default-ColorFlash）开了 IS_HERO / IS_CHARACTER，
/// 着色器会把颜色按 0.4 向环境光混合（lerp(c, c * ambient, 0.4)），环境光为黑时大黄蜂整体变暗 40%（面具发灰、披风发暗）。
/// 不动场景本身的环境光（不然石像和暗部背景会被冲亮），只在前作神居的暗环境光房间里给大黄蜂的 tk2dSprite 实例材质
/// 关掉 IS_HERO / IS_CHARACTER 并改走 CAN_DESATURATE（保留相同的 _HeroDesaturation 饱和度，不吃环境光变暗；SpriteFlash 照常工作）。
/// 离开房间、进战斗、回标题或放弃前作神居时全部还原。
/// </summary>
internal static class Hk1HeroLighting
{
    private const string ShaderName = "Sprites/Default-ColorFlash";
    private const string KeywordHero = "IS_HERO";
    private const string KeywordCharacter = "IS_CHARACTER";
    private const string KeywordCanDesaturate = "CAN_DESATURATE";
    private const float DarkAmbientThreshold = 0.25f;

    private static readonly int DesaturationId = Shader.PropertyToID("_Desaturation");
    private static readonly int HeroDesaturationId = Shader.PropertyToID("_HeroDesaturation");
    private static readonly MethodInfo? UpdateMaterialMethod = AccessTools.Method(typeof(tk2dSprite), "UpdateMaterial");

    private readonly struct OriginalMaterialState
    {
        public readonly bool Hero;
        public readonly bool Character;
        public readonly float Desaturation;

        public OriginalMaterialState(bool hero, bool character, float desaturation)
        {
            Hero = hero;
            Character = character;
            Desaturation = desaturation;
        }
    }

    private static readonly Dictionary<Material, OriginalMaterialState> Patched = new();
    private static bool active;
    private static tk2dSprite? targetSprite;
    private static bool addedDesaturate;

    /// <summary>根据当前主场景与实际环境光决定是否启用或还原大黄蜂免暗处理。</summary>
    internal static void Sync(string? scene, Color ambient)
    {
        bool need = Hk1Lobby.Active && Hk1Lobby.IsHk1Scene(scene) && ambient.maxColorComponent < DarkAmbientThreshold;
        if (!need)
        {
            Restore();
            return;
        }
        HeroController? hero = HeroController.SilentInstance;
        tk2dSprite? sprite = hero != null ? hero.GetComponent<tk2dSprite>() : null;
        if (sprite == null)
        {
            return;
        }
        if (active && targetSprite != sprite)
        {
            Restore();
        }
        if (!active)
        {
            active = true;
            targetSprite = sprite;
            addedDesaturate = !sprite.HasKeyword(KeywordCanDesaturate);
            // EnableKeyword 会让 tk2dSprite 为每张图集缓存一份独立实例材质，再触发 UpdateMaterial → OnMaterialUpdated，绝不改共享原材质。
            sprite.EnableKeyword(KeywordCanDesaturate);
            GodhomePlugin.Log.LogInfo($"[Godhome] 前作神居 {scene}：环境光偏暗（{ambient}），大黄蜂改用免环境光变暗材质 / dark ambient, keeping Hornet un-darkened");
        }
        else
        {
            OnMaterialUpdated(sprite);
        }
    }

    /// <summary>大黄蜂切换动画图集页或切换纹章时 UpdateMaterial 会换到新实例材质：同步改掉它的关键字和饱和度。</summary>
    internal static void OnMaterialUpdated(tk2dSprite sprite)
    {
        if (!active || sprite == null || sprite != targetSprite)
        {
            return;
        }
        if (!Hk1Lobby.Active || !Hk1Lobby.IsHk1Scene(SceneManager.GetActiveScene().name))
        {
            Restore();
            return;
        }
        try
        {
            Renderer? r = sprite.GetComponent<Renderer>();
            Material? m = r != null ? r.sharedMaterial : null;
            Material? asset = sprite.CurrentSprite != null ? sprite.CurrentSprite.materialInst : null;
            // 只动 tk2dSprite 自己克隆出来的实例材质，绝不碰图集原材质。
            if (m == null || m == asset || m.shader == null || m.shader.name != ShaderName)
            {
                return;
            }
            if (!Patched.ContainsKey(m))
            {
                float prevDesat = m.HasProperty(DesaturationId) ? m.GetFloat(DesaturationId) : 0f;
                Patched[m] = new OriginalMaterialState(m.IsKeywordEnabled(KeywordHero), m.IsKeywordEnabled(KeywordCharacter), prevDesat);
            }
            if (m.IsKeywordEnabled(KeywordHero))
            {
                m.DisableKeyword(KeywordHero);
            }
            if (m.IsKeywordEnabled(KeywordCharacter))
            {
                m.DisableKeyword(KeywordCharacter);
            }
            m.SetFloat(DesaturationId, Shader.GetGlobalFloat(HeroDesaturationId));
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 前作神居大黄蜂光照补偿出错 / hk1 hero lighting update failed: {e.Message}");
        }
    }

    /// <summary>离开暗环境光前作房间、切战斗、回标题或放弃前作神居时：恢复实例材质原状，切回共享原材质。</summary>
    internal static void Restore()
    {
        if (!active && Patched.Count == 0 && targetSprite == null)
        {
            return;
        }
        active = false;
        tk2dSprite? sprite = targetSprite;
        bool removeKeyword = addedDesaturate;
        targetSprite = null;
        addedDesaturate = false;
        try
        {
            foreach (KeyValuePair<Material, OriginalMaterialState> kv in Patched)
            {
                Material m = kv.Key;
                if (m == null)
                {
                    continue;
                }
                if (kv.Value.Hero)
                {
                    m.EnableKeyword(KeywordHero);
                }
                if (kv.Value.Character)
                {
                    m.EnableKeyword(KeywordCharacter);
                }
                m.SetFloat(DesaturationId, kv.Value.Desaturation);
            }
            Patched.Clear();
            if (sprite != null)
            {
                if (removeKeyword)
                {
                    sprite.DisableKeyword(KeywordCanDesaturate);
                }
                // DisableKeyword 不自动切回原材质，手动跑一次 UpdateMaterial 让 Renderer 立即恢复共享材质。
                UpdateMaterialMethod?.Invoke(sprite, null);
            }
        }
        catch (Exception e)
        {
            GodhomePlugin.Log.LogWarning($"[Godhome] 还原大黄蜂材质出错 / hk1 hero lighting restore failed: {e.Message}");
        }
    }
}

/// <summary>每次主场景套完环境光和 _HeroDesaturation 后，按当前场景同步大黄蜂免暗状态。</summary>
[HarmonyPatch(typeof(CustomSceneManager), nameof(CustomSceneManager.UpdateScene))]
internal static class Hk1HeroLightingScenePatch
{
    private static void Postfix(CustomSceneManager __instance)
    {
        if (__instance == null || __instance.gameObject.scene != SceneManager.GetActiveScene())
        {
            return;
        }
        Hk1HeroLighting.Sync(__instance.gameObject.scene.name, RenderSettings.ambientLight);
    }
}

/// <summary>大黄蜂换帧、换图集或换纹章时同步更新实例材质的关键字。</summary>
[HarmonyPatch(typeof(tk2dSprite), "UpdateMaterial")]
internal static class Hk1HeroSpriteMaterialPatch
{
    private static void Postfix(tk2dSprite __instance) => Hk1HeroLighting.OnMaterialUpdated(__instance);
}
