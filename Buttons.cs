using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ARBS
{
    /// Adds a bullet button to each row of the post-raid kill list.
    class KillListButtons
    {
        const string ListPath = "Session End UI/Session Result Kill List/Panel/Scroll View/Viewport/KillList";
        const string ButtonName = "KHL_Button";

        readonly Sprite sprite = BulletSprite.Create();
        readonly Action<TargetRecord> onSelect;

        public KillListButtons(Action<TargetRecord> onSelect) { this.onSelect = onSelect; }

        public void Scan()
        {
            if (RaidLog.Kills.Count == 0) return;
            var list = GameObject.Find(ListPath);
            if (list == null) return;

            var used = new HashSet<TargetRecord>();
            int rowIndex = 0;

            for (int i = 0; i < list.transform.childCount; i++)
            {
                var row = list.transform.GetChild(i);
                if (!row.gameObject.activeInHierarchy || !row.name.Contains("(Clone)")) continue;

                // match the row to a kill by player name, falling back to row order
                string rowName = ReadText(row.Find("Player"));
                var record = RaidLog.Kills.FirstOrDefault(k => !used.Contains(k)
                                 && !string.IsNullOrEmpty(k.Name) && rowName.Contains(k.Name));
                if (record == null && rowIndex < RaidLog.Kills.Count && !used.Contains(RaidLog.Kills[rowIndex]))
                    record = RaidLog.Kills[rowIndex];
                rowIndex++;

                if (record == null) continue;
                used.Add(record);

                if (row.Find(ButtonName) == null) BuildButton(row, record);
            }
        }

        static string ReadText(Transform t)
        {
            var label = t == null ? null : t.GetComponent("CustomTextMeshProUGUI");
            return label == null ? "" : Traverse.Create(label).Property("text").GetValue<string>() ?? "";
        }

        void BuildButton(Transform row, TargetRecord record)
        {
            var go = new GameObject(ButtonName, typeof(RectTransform)) { layer = row.gameObject.layer };
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(row, false);
            go.AddComponent<LayoutElement>().ignoreLayout = true;          // don't widen the row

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
            button.colors = new ColorBlock
            {
                normalColor = new Color(0.85f, 0.85f, 0.85f),
                highlightedColor = Color.white,
                pressedColor = new Color(0.65f, 0.65f, 0.65f),
                selectedColor = new Color(0.85f, 0.85f, 0.85f),
                disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            button.onClick.AddListener(() => onSelect(record));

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
                        float side = (x - cx) / 12f;                      // light on the left, shadow on the right
                        c = side < 0
                            ? Color.Lerp(c, Color.white, Mathf.Clamp01(-side) * 0.35f)
                            : Color.Lerp(c, Color.black, Mathf.Clamp01(side) * 0.35f);
                    }
                    pixels[y * W + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}