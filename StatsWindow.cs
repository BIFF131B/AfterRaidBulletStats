using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ARBS
{
    /// The on-screen panels: the list of everything you hit, and the per-target detail view.
    class HitLogWindow
    {
        public static readonly HitLogWindow Instance = new HitLogWindow();

        const float Width = 640f;
        const int WindowId = 9911;

        TargetRecord selected;
        bool showList;
        Vector2 scroll;
        Rect rect;
        float appliedScale = -1f;

        GUI.WindowFunction listFn, detailsFn;

        public bool IsOpen => selected != null || showList;

        public void Reset() { selected = null; showList = false; }

        public void ToggleList()
        {
            selected = null;
            showList = !showList;
            Recenter();
        }

        public void Show(TargetRecord target)
        {
            selected = target;
            showList = false;
            Recenter();
        }

        void BackToList()
        {
            selected = null;
            showList = true;
            scroll = Vector2.zero;
        }

        /// How much to enlarge the window: the Scale setting, times screen height / 1080 when auto-scaling is on.
        static float CurrentScale()
        {
            float s = Settings.UiScale.Value;
            if (Settings.UiAutoScale.Value) s *= Screen.height / 1080f;
            return Mathf.Clamp(s, 0.25f, 6f);
        }

        void Recenter()
        {
            float s = CurrentScale();
            float viewW = Screen.width / s, viewH = Screen.height / s;
            rect = new Rect(viewW * 0.5f - Width * 0.5f, Mathf.Max(0f, viewH * 0.5f - 230f), Width, 0f);
            scroll = Vector2.zero;
        }

        public void OnGUI()
        {
            bool listVisible = showList && RaidLog.Targets.Count > 0;
            if (selected == null && !listVisible) return;

            UiStyles.Ensure();

            float scale = CurrentScale();
            if (!Mathf.Approximately(scale, appliedScale))
            {
                appliedScale = scale;
                Recenter();
            }

            var oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            listFn ??= (GUI.WindowFunction)(Action<int>)DrawList;
            detailsFn ??= (GUI.WindowFunction)(Action<int>)DrawDetails;
            rect = GUILayout.Window(WindowId, rect, selected != null ? detailsFn : listFn, Gui.Text(""), Gui.Width(Width));

            // keep the window on screen when it's dragged or the scale changes
            float viewW = Screen.width / scale, viewH = Screen.height / scale;
            rect.x = Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, viewW - rect.width));
            rect.y = Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, viewH - rect.height));

            GUI.matrix = oldMatrix;
        }

        // ----- list view -----
		
        const float ListRowHeight = 36f, HitRowHeight = 24f;

        void DrawList(int id)
        {
            UiStyles.DrawBackground(rect);
            var targets = RaidLog.Targets;
            GUILayout.Label(Gui.Text("Raid Hits"), UiStyles.Title, Gui.None);
            GUILayout.Label(Gui.Text(RaidLog.Summary), UiStyles.Label, Gui.None);
            GUILayout.Label(Gui.Text("Click a target to see its hits.  F9 closes."), UiStyles.Dim, Gui.None);
            GUILayout.Space(8);

            float viewHeight = Mathf.Min(targets.Count * ListRowHeight + 4f, 360f);
            scroll = GUILayout.BeginScrollView(scroll, Gui.Height(viewHeight));
            VisibleRange(targets.Count, ListRowHeight, viewHeight, out int first, out int last);
            if (first > 0) GUILayout.Space(first * ListRowHeight);
            for (int i = first; i < last; i++)
            {
                var t = targets[i];
                if (GUILayout.Button(Gui.Text(t.ListLabel(i)), UiStyles.ListButton, Gui.Height(ListRowHeight - 4f)))
                    Show(t);
            }
            if (last < targets.Count) GUILayout.Space((targets.Count - last) * ListRowHeight);
            GUILayout.EndScrollView();

            GUILayout.Space(8);
            if (GUILayout.Button(Gui.Text("Close"), UiStyles.Button, Gui.Height(28))) showList = false;
            GUI.DragWindow();
        }

        // ----- detail view -----

        void DrawDetails(int id)
        {
            var t = selected;
            if (t == null) return;
            UiStyles.DrawBackground(rect);

            GUILayout.Label(Gui.Text(string.IsNullOrEmpty(t.Name) ? "Unknown" : t.Name), UiStyles.Title, Gui.None);
            GUILayout.Label(Gui.Text(StatusTag(t)), UiStyles.Status, Gui.None);
            GUILayout.Space(6);

            GUILayout.BeginHorizontal(Gui.None);
            DrawTile(t.HitsText, "HITS");
            DrawTile(t.TotalText, "TOTAL DAMAGE");
            DrawTile(t.AverageText, "AVG PER HIT");
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            DrawHeaderRow();

            float maxDamage = Mathf.Max(1f, t.MaxDamage);
            int count = t.Hits.Count;
            float viewHeight = Mathf.Min(count * HitRowHeight + 4f, 280f);
            scroll = GUILayout.BeginScrollView(scroll, Gui.Height(viewHeight));
            VisibleRange(count, HitRowHeight, viewHeight, out int first, out int last);
            if (first > 0) GUILayout.Space(first * HitRowHeight);
            for (int i = first; i < last; i++) DrawHitRow(t.Hits[i], maxDamage);
            if (last < count) GUILayout.Space((count - last) * HitRowHeight);
            GUILayout.EndScrollView();

            GUILayout.Space(10);
            GUILayout.BeginHorizontal(Gui.None);
            if (GUILayout.Button(Gui.Text("< Back to list"), UiStyles.Button, Gui.Height(28))) BackToList();
            if (GUILayout.Button(Gui.Text("Close"), UiStyles.Button, Gui.Height(28))) selected = null;
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        void VisibleRange(int count, float rowHeight, float viewHeight, out int first, out int last)
        {
            first = Mathf.Clamp(Mathf.FloorToInt(scroll.y / rowHeight) - 1, 0, count);
            last = Mathf.Clamp(Mathf.CeilToInt((scroll.y + viewHeight) / rowHeight) + 1, first, count);
        }

        static void DrawHeaderRow()
        {
            GUILayout.BeginHorizontal(Gui.None);
            GUILayout.Label(Gui.Text("#"), UiStyles.Dim, Gui.Width(26));
            GUILayout.Label(Gui.Text("BODY PART"), UiStyles.Dim, Gui.Width(96));
            GUILayout.Label(Gui.Text("AMMO"), UiStyles.Dim, Gui.Width(130));
            GUILayout.Label(Gui.Text("CALIBER"), UiStyles.Dim, Gui.Width(84));
            GUILayout.Label(Gui.Text(""), UiStyles.Dim, Gui.Expand);
            GUILayout.Label(Gui.Text("DAMAGE"), UiStyles.Dim, Gui.Width(56));
            GUILayout.EndHorizontal();
        }

        static void DrawHitRow(Hit hit, float maxDamage)
        {
            float fraction = hit.Damage / maxDamage;
            GUILayout.BeginHorizontal(Gui.Height(HitRowHeight - 2f));
            GUILayout.Label(Gui.Text(hit.IndexText), UiStyles.Dim, Gui.Width(26));
            GUILayout.Label(Gui.Text(hit.PartText), UiStyles.Label, Gui.Width(96));
            GUILayout.Label(Gui.Text(hit.AmmoText), UiStyles.Ammo, Gui.Width(130));
            GUILayout.Label(Gui.Text(hit.CaliberText), UiStyles.Ammo, Gui.Width(84));
            DrawBar(fraction, Color.Lerp(new Color(0.85f, 0.70f, 0.25f), new Color(0.88f, 0.25f, 0.20f), fraction));
            GUILayout.Label(Gui.Text(hit.DamageText), UiStyles.Value, Gui.Width(56));
            GUILayout.EndHorizontal();
        }

        // ----- small helpers -----

        static void DrawTile(string value, string label)
        {
            GUILayout.BeginVertical(UiStyles.Tile, Gui.Expand);
            GUILayout.Label(Gui.Text(value), UiStyles.StatValue, Gui.None);
            GUILayout.Label(Gui.Text(label), UiStyles.StatLabel, Gui.None);
            GUILayout.EndVertical();
        }

        static void DrawBar(float fraction, Color color)
        {
            var r = GUILayoutUtility.GetRect(10f, 14f, Gui.ExpandBar);
            r.y += 2f;
            r.height = 10f;
            var white = UiStyles.White;
            GUI.color = new Color(1f, 1f, 1f, 0.08f);
            GUI.DrawTexture(r, white);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), white);
            GUI.color = Color.white;
        }

        internal static string PrettyPart(EBodyPart part) => Regex.Replace(part.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

        static string StatusTag(TargetRecord t) =>
            t.Killed ? "<color=#e05050>KILLED</color>" : "<color=#9aa0a6>NOT KILLED</color>";
    }

    /// Caches for IMGUI arguments, so the same text and layout options aren't re-sent to the game every frame.
    static class Gui
    {
        static readonly Dictionary<string, GUIContent> contents = new Dictionary<string, GUIContent>();
        static readonly Dictionary<float, Il2CppReferenceArray<GUILayoutOption>> widths = new Dictionary<float, Il2CppReferenceArray<GUILayoutOption>>();
        static readonly Dictionary<float, Il2CppReferenceArray<GUILayoutOption>> heights = new Dictionary<float, Il2CppReferenceArray<GUILayoutOption>>();

        public static readonly Il2CppReferenceArray<GUILayoutOption> None = new Il2CppReferenceArray<GUILayoutOption>(0);
        static Il2CppReferenceArray<GUILayoutOption> expand, expandBar;
        public static Il2CppReferenceArray<GUILayoutOption> Expand => expand ??= Options(GUILayout.ExpandWidth(true));
        public static Il2CppReferenceArray<GUILayoutOption> ExpandBar => expandBar ??= Options(GUILayout.ExpandWidth(true), GUILayout.Height(14f));

        public static GUIContent Text(string text)
        {
            text ??= "";
            if (!contents.TryGetValue(text, out var content))
            {
                if (contents.Count > 4000) contents.Clear();        
                content = new GUIContent(text);
                contents[text] = content;
            }
            return content;
        }

        public static Il2CppReferenceArray<GUILayoutOption> Width(float w)
        {
            if (!widths.TryGetValue(w, out var o)) widths[w] = o = Options(GUILayout.Width(w));
            return o;
        }

        public static Il2CppReferenceArray<GUILayoutOption> Height(float h)
        {
            if (!heights.TryGetValue(h, out var o)) heights[h] = o = Options(GUILayout.Height(h));
            return o;
        }

        static Il2CppReferenceArray<GUILayoutOption> Options(params GUILayoutOption[] options) =>
            new Il2CppReferenceArray<GUILayoutOption>(options);
    }

    // ---------- styles ----------

    static class UiStyles
    {
        public static GUIStyle Title, Label, Dim, Value, StatValue, StatLabel, Tile, Button, ListButton, Status, Ammo;
        static Texture2D windowBg;
        public static Texture2D White;

        static Texture2D Solid(float r, float g, float b, float a = 1f)
        {
            // HideAndDontSave stops the game's asset cleanup between scenes from destroying it
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, new Color(r, g, b, a));
            t.Apply();
            return t;
        }

        /// Fills the whole window with the dark panel color. Call first inside the window function.
        public static void DrawBackground(Rect windowRect)
        {
            GUI.DrawTexture(new Rect(0f, 0f, windowRect.width, windowRect.height), windowBg);
        }

        public static void Ensure()
        {
            if (windowBg != null) return;                    

            windowBg = Solid(0.08f, 0.09f, 0.10f, 0.97f);
            White = Solid(1f, 1f, 1f);

            Title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            Title.normal.textColor = new Color(0.95f, 0.80f, 0.40f);

            Label = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            Label.normal.textColor = new Color(0.88f, 0.88f, 0.88f);

            Value = new GUIStyle(Label) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };

            Dim = new GUIStyle(Label) { fontSize = 11 };
            Dim.normal.textColor = new Color(0.55f, 0.57f, 0.60f);

            Ammo = new GUIStyle(Label) { fontSize = 12, clipping = TextClipping.Clip, wordWrap = false };
            Ammo.normal.textColor = new Color(0.85f, 0.72f, 0.45f);

            Status = new GUIStyle(Label) { fontSize = 12, fontStyle = FontStyle.Bold, richText = true };

            StatValue = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            StatValue.normal.textColor = Color.white;

            StatLabel = new GUIStyle(Dim) { alignment = TextAnchor.MiddleCenter };

            Tile = new GUIStyle(GUI.skin.box);
            Tile.normal.background = Solid(0.14f, 0.15f, 0.17f);

            Button = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold };
            Button.normal.background = Solid(0.20f, 0.22f, 0.25f);
            Button.hover.background = Solid(0.30f, 0.33f, 0.37f);
            Button.active.background = Solid(0.14f, 0.15f, 0.17f);
            Button.normal.textColor = Button.hover.textColor = Button.active.textColor = Color.white;

            ListButton = new GUIStyle(Button)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Normal,
                padding = new RectOffset(10, 10, 6, 6),
                richText = true
            };
        }
    }
}