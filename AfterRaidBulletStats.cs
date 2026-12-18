using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using HarmonyLib;
using System;
using System.Reflection;
using UnityEngine;

namespace ARBS
{
    [BepInPlugin("BIFF.ARBS", "After Raid Bullet Stats", "1.1.0")]
    public class ARBSPlugin : BaseUnityPlugin
    {
        internal static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("ARBS");

        HitLogWindow window;
        KillListButtons buttons;
        bool wasInRaid;
        float nextScan;

        void Awake()
        {
            Settings.Bind(Config);
            window = new HitLogWindow();
            buttons = new KillListButtons(window.Show);
            HitRecorder.Install(new Harmony("BIFF.ARBS"));
        }

        void Update()
        {
            bool inRaid = InRaid();
            if (inRaid && !wasInRaid)
            {
                RaidLog.Clear();
                window.Reset();
            }
            wasInRaid = inRaid;

            if (Input.GetKeyDown(KeyCode.F9)) window.ToggleList();
            if (window.IsOpen) HandleScaleKeys();

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                try { buttons.Scan(); }
                catch (Exception e) { Log.LogError(e.ToString()); }
            }
        }

        void OnGUI() => window.OnGUI();

        // Ctrl + plus / minus resizes the window, Ctrl + 0 resets it. The new size is saved to the config.
        static void HandleScaleKeys()
        {
            if (!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl)) return;

            float step = 0f;
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) step = 0.1f;
            else if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) step = -0.1f;
            else if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0))
            {
                Settings.UiScale.Value = 1f;
                return;
            }
            if (step == 0f) return;

            // the config entry's range clamps this to 0.5 - 3
            Settings.UiScale.Value = Mathf.Round((Settings.UiScale.Value + step) * 10f) / 10f;
        }

        static bool InRaid()
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return false;
                var me = Singleton<GameWorld>.Instance.MainPlayer;
                return me != null && me.HealthController != null && me.HealthController.IsAlive;
            }
            catch { return false; }
        }
    }

    // ---------- config ----------

    static class Settings
    {
        public static ConfigEntry<string> ButtonSide;
        public static ConfigEntry<float> ButtonOffset, ButtonSize;
        public static ConfigEntry<bool> DebugLogging;
        public static ConfigEntry<float> UiScale;
        public static ConfigEntry<bool> UiAutoScale;

        public static void Bind(ConfigFile c)
        {
            ButtonSide = c.Bind("Button", "Side", "Right", "Which edge of each kill row the bullet button sits on: Right or Left");
            ButtonOffset = c.Bind("Button", "OffsetFromEdge", 24f, "How far in from that edge the button sits (pixels)");
            ButtonSize = c.Bind("Button", "Size", 26f, "Button size (pixels)");
            UiScale = c.Bind("Window", "Scale", 1f, new ConfigDescription(
                "Size of the stats window. 1 is normal, 1.5 is 50% bigger, 0.75 is smaller. Ctrl + plus/minus changes it in game, Ctrl + 0 resets it.",
                new AcceptableValueRange<float>(0.5f, 3f)));
            UiAutoScale = c.Bind("Window", "AutoScaleWithResolution", true,
                "Grow the window with your screen resolution (1080p = 1x, 1440p = 1.33x, 4K = 2x), on top of Scale");
            DebugLogging = c.Bind("Debug", "LogDamageFields", false, "Log the fields of the game's damage struct on the first hit (for troubleshooting after game updates)");
        }
    }

    // ---------- the damage hook ----------

    static class HitRecorder
    {
        static bool fieldsLogged;

        public static void Install(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(Player), "ApplyDamageInfo");
            if (target == null)
            {
                ARBSPlugin.Log.LogError("ApplyDamageInfo not found");
                return;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(HitRecorder), nameof(Postfix)));
            ARBSPlugin.Log.LogInfo("Kill Hit Log patched OK");
        }

        // Harmony postfix: runs after a player takes a hit. __0 is the damage struct, __1 the body part.
        public static void Postfix(Player __instance, object __0, EBodyPart __1)
        {
            try
            {
                if (Settings.DebugLogging.Value) LogFieldsOnce(__0);

                var owner = Reflect.Get(__0, "Player");
                var attacker = (Reflect.Get(owner, "iPlayer", "IPlayer") ?? owner) as Player;
                if (attacker == null || !attacker.IsYourPlayer || __instance.IsYourPlayer) return;

                var target = RaidLog.GetOrAdd(__instance.ProfileId, __instance.Profile.Info.Nickname);
                if (target.Killed) return;                       // ignore hits on a corpse

                var ammoId = Reflect.Get(__0, "SourceId");
                var weapon = Reflect.Get(__0, "Weapon");
                float damage = Reflect.Get(__0, "Damage") is float d ? d : 0f;

                target.Hits.Add(new Hit
                {
                    Part = __1,
                    Damage = damage,
                    Ammo = AmmoInfo.Name(ammoId),
                    Caliber = AmmoInfo.Caliber(ammoId, weapon)
                });

                if (!__instance.HealthController.IsAlive) RaidLog.MarkKilled(target);
            }
            catch (Exception e) { ARBSPlugin.Log.LogError(e.ToString()); }
        }

        static void LogFieldsOnce(object damageStruct)
        {
            if (fieldsLogged || damageStruct == null) return;
            fieldsLogged = true;
            var log = ARBSPlugin.Log;
            log.LogInfo("Damage struct type: " + damageStruct.GetType().FullName);
            foreach (var f in damageStruct.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                log.LogInfo("  field " + f.Name + " : " + f.FieldType.Name);
        }
    }
}