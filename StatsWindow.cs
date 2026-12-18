using EFT;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ARBS
{
    /// The on-screen panels: the list of everything you hit, and the per-target detail view.
    class HitLogWindow
    {
        const float Width = 640f;
        const int WindowId = 9911;

        TargetRecord selected;
        bool showList;
        Vector2 scroll;
        Rect rect;
        float appliedScale = -1f;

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

            if (selected != null)
                rect = GUILayout.Window(WindowId, rect, DrawDetails, "", UiStyles.Window, GUILayout.Width(Width));
            else
                rect = GUILayout.Window(WindowId, rect, DrawList, "", UiStyles.Window, GUILayout.Width(Width));

            // keep the window on screen when it's dragged or the scale changes
            float viewW = Screen.width / scale, viewH = Screen.height / scale;
            rect.x = Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, viewW - rect.width));
            rect.y = Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, viewH - rect.height));

            GUI.matrix = oldMatrix;
        }

        // ----- list view -----

        void DrawList(int id)
        {
            var targets = RaidLog.Targets;
            GUILayout.Label("Raid Hits", UiStyles.Title);
            GUILayout.Label($"{targets.Count} targets   {targets.Sum(t => t.Hits.Count)} hits   {targets.Sum(t => t.Total):F0} damage", UiStyles.Label);
            GUILayout.Label("Click a target to see its hits.  F9 closes.", UiStyles.Dim);
            GUILayout.Space(8);

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(Mathf.Min(targets.Count * 36f + 4f, 360f)));
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (GUILayout.Button($"#{i + 1}   {t.Name}      {t.Hits.Count} hits   {t.Total:F0} dmg      {StatusTag(t)}", UiStyles.ListButton))
                    Show(t);
            }
            GUILayout.EndScrollView();

            GUILayout.Space(8);
            if (GUILayout.Button("Close", UiStyles.Button, GUILayout.Height(28))) showList = false;
            GUI.DragWindow();
        }

        // ----- detail view -----

        void DrawDetails(int id)
        {
            var t = selected;
            if (t == null) return;

            GUILayout.Label(string.IsNullOrEmpty(t.Name) ? "Unknown" : t.Name, UiStyles.Title);
            GUILayout.Label(StatusTag(t), UiStyles.Status);
            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            DrawTile(t.Hits.Count.ToString(), "HITS");
            DrawTile(t.Total.ToString("F0"), "TOTAL DAMAGE");
            DrawTile(t.Hits.Count > 0 ? (t.Total / t.Hits.Count).ToString("F1") : "0", "AVG PER HIT");
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            DrawHeaderRow();

            float maxDamage = Mathf.Max(1f, t.Hits.Count > 0 ? t.Hits.Max(h => h.Damage) : 1f);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(Mathf.Min(t.Hits.Count * 24f + 4f, 280f)));
            for (int i = 0; i < t.Hits.Count; i++) DrawHitRow(i, t.Hits[i], maxDamage);
            GUILayout.EndScrollView();

            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("< Back to list", UiStyles.Button, GUILayout.Height(28))) BackToList();
            if (GUILayout.Button("Close", UiStyles.Button, GUILayout.Height(28))) selected = null;
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        static void DrawHeaderRow()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("#", UiStyles.Dim, GUILayout.Width(26));
            GUILayout.Label("BODY PART", UiStyles.Dim, GUILayout.Width(96));
            GUILayout.Label("AMMO", UiStyles.Dim, GUILayout.Width(130));
            GUILayout.Label("CALIBER", UiStyles.Dim, GUILayout.Width(84));
            GUILayout.Label("", UiStyles.Dim, GUILayout.ExpandWidth(true));
            GUILayout.Label("DAMAGE", UiStyles.Dim, GUILayout.Width(56));
            GUILayout.EndHorizontal();
        }

        static void DrawHitRow(int index, Hit hit, float maxDamage)
        {
            float fraction = hit.Damage / maxDamage;
            GUILayout.BeginHorizontal(GUILayout.Height(22));
            GUILayout.Label((index + 1).ToString(), UiStyles.Dim, GUILayout.Width(26));
            GUILayout.Label(PrettyPart(hit.Part), UiStyles.Label, GUILayout.Width(96));
            GUILayout.Label(string.IsNullOrEmpty(hit.Ammo) ? "?" : hit.Ammo, UiStyles.Ammo, GUILayout.Width(130));
            GUILayout.Label(string.IsNullOrEmpty(hit.Caliber) ? "-" : hit.Caliber, UiStyles.Ammo, GUILayout.Width(84));
            DrawBar(fraction, Color.Lerp(new Color(0.85f, 0.70f, 0.25f), new Color(0.88f, 0.25f, 0.20f), fraction));
            GUILayout.Label(hit.Damage.ToString("F1"), UiStyles.Value, GUILayout.Width(56));
            GUILayout.EndHorizontal();
        }

        // ----- small helpers -----

        static void DrawTile(string value, string label)
        {
            GUILayout.BeginVertical(UiStyles.Tile, GUILayout.ExpandWidth(true));
            GUILayout.Label(value, UiStyles.StatValue);
            GUILayout.Label(label, UiStyles.StatLabel);
            GUILayout.EndVertical();
        }

        static void DrawBar(float fraction, Color color)
        {
            var r = GUILayoutUtility.GetRect(10f, 14f, GUILayout.ExpandWidth(true), GUILayout.Height(14f));
            r.y += 2f;
            r.height = 10f;
            GUI.color = new Color(1f, 1f, 1f, 0.08f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static string PrettyPart(EBodyPart part) => Regex.Replace(part.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

        static string StatusTag(TargetRecord t) =>
            t.Killed ? "<color=#e05050>KILLED</color>" : "<color=#9aa0a6>NOT KILLED</color>";
    }

    // ---------- styles ----------

    static class UiStyles
    {
        public static GUIStyle Window, Title, Label, Dim, Value, StatValue, StatLabel, Tile, Button, ListButton, Status, Ammo;
        static bool ready;

        static Texture2D Solid(float r, float g, float b, float a = 1f)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, new Color(r, g, b, a));
            t.Apply();
            return t;
        }

        public static void Ensure()
        {
            if (ready) return;
            ready = true;

            Window = new GUIStyle(GUI.skin.window) { padding = new RectOffset(16, 16, 12, 14), border = new RectOffset(2, 2, 2, 2) };
            Window.normal.background = Window.onNormal.background = Solid(0.08f, 0.09f, 0.10f, 0.97f);
            Window.normal.textColor = Window.onNormal.textColor = new Color(0.9f, 0.9f, 0.9f);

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