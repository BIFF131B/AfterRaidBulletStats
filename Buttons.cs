using EFT;
using EFT.UI.SessionEnd;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace ARBS
{
    /// Adds a bullet button to each row of the post-raid kill list.
    class KillListButtons : ModulePatch
    {
        const string ButtonName = "ARBS_Button";
        static Sprite sprite;

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(KillListVictim), nameof(KillListVictim.Show));

        [PatchPostfix]
        static void Postfix(KillListVictim __instance, VictimStats victim)
        {
            try
            {
                if (__instance == null || victim == null) return;
                var row = __instance.transform;

                var old = row.Find(ButtonName);
                if (old != null)
                {
                    old.name = ButtonName + "_old";                 
                    UnityEngine.Object.Destroy(old.gameObject);
                }

                var record = RaidLog.Find(victim.ProfileId);
                if (record == null || record.Hits.Count == 0) return;

                BuildButton(row, record);
            }
            catch (Exception e) { ARBSPlugin.Logger.LogError(e.ToString()); }
        }

        static void BuildButton(Transform row, TargetRecord record)
        {
            sprite ??= BulletSprite.Create();

            var go = new GameObject(ButtonName) { layer = row.gameObject.layer };
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(row, false);
            go.AddComponent<LayoutElement>().ignoreLayout = true;          

            bool left = string.Equals(Settings.ButtonSide.Value, "Left", StringComparison.OrdinalIgnoreCase);
            float size = Mathf.Max(12f, Settings.ButtonSize.Value);
            rt.anchorMin = rt.anchorMax = new Vector2(left ? 0f : 1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size * 0.5f, size);
            rt.anchoredPosition = new Vector2(left ? Settings.ButtonOffset.Value : -Settings.ButtonOffset.Value, 0f);
            rt.localRotation = Quaternion.Euler(0f, 0f, -45f);

            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(0.85f, 0.85f, 0.85f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            colors.selectedColor = new Color(0.85f, 0.85f, 0.85f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            string profileId = record.ProfileId;
            button.onClick.AddListener((Action)(() =>
            {
                var r = RaidLog.Find(profileId);
                if (r != null) HitLogWindow.Instance.Show(r);
            }));

            rt.SetAsLastSibling();
        }
    }

    /// Draws the small brass-and-copper bullet icon at runtime.
    static class BulletSprite
    {
        public static Sprite Create()
        {
            const int W = 32, H = 64;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var pixels = new Color[W * H];
            float cx = (W - 1) / 2f;

            var brass = new Color(0.86f, 0.68f, 0.28f);
            var rim = new Color(0.62f, 0.46f, 0.16f);
            var copper = new Color(0.80f, 0.47f, 0.27f);
            var groove = new Color(0.35f, 0.24f, 0.10f);

            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    float dx = Mathf.Abs(x - cx);
                    Color c = Color.clear;

                    if (y < 2) { }
                    else if (y < 8) { if (dx <= 14f) c = rim; }
                    else if (y < 38) { if (dx <= 12f) c = brass; }
                    else
                    {
                        float t = (y - 38) / 26f;
                        float halfWidth = 12f * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
                        if (dx <= halfWidth) c = copper;
                    }

                    if (c.a > 0f)
                    {
                        if (y >= 36 && y <= 38 && dx <= 12f) c = groove;
                        float side = (x - cx) / 12f;                      
                        c = side < 0
                            ? Color.Lerp(c, Color.white, Mathf.Clamp01(-side) * 0.35f)
                            : Color.Lerp(c, Color.black, Mathf.Clamp01(side) * 0.35f);
                    }
                    pixels[y * W + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            tex.hideFlags = HideFlags.HideAndDontSave;                   
            var s = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }
    }
}
