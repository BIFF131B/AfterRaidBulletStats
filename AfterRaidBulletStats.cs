using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;
using UnityEngine;

namespace ARBS
{
    [BepInPlugin("BIFF.ARBS", "After Raid Bullet Stats", "2.0.0")]
    public class ARBSPlugin : BasePlugin
    {
        internal static ManualLogSource Logger;

        public override void Load()
        {
            Logger = Log;
            Settings.Bind(Config);

            EnablePatch(new HitRecorder());
            EnablePatch(new KillListButtons());

            var behaviour = AddComponent<ARBSBehaviour>();
            behaviour.Drawer = AddComponent<WindowDrawer>();
            behaviour.Drawer.enabled = false;
        }

        static void EnablePatch(ModulePatch patch)
        {
            try { patch.Enable(); }
            catch (Exception e) { Logger.LogError("Could not enable " + patch.GetType().Name + ": " + e.Message); }
        }
    }

    public class ARBSBehaviour : MonoBehaviour
    {
        public ARBSBehaviour(IntPtr pointer) : base(pointer) { }

        internal WindowDrawer Drawer;
        bool wasInRaid, drawerOn;
        float nextRaidCheck;

        public void Update()
        {
            try
            {
                float now = Time.unscaledTime;
                if (now >= nextRaidCheck)
                {
                    nextRaidCheck = now + 0.25f;
                    bool inRaid = InRaid();
                    if (inRaid && !wasInRaid)
                    {
                        RaidLog.Clear();
                        HitLogWindow.Instance.Reset();
                        AmmoInfo.Warmup();       // do the one-time ammo lookups now, not on your first hit
                    }
                    wasInRaid = inRaid;
                }

                var window = HitLogWindow.Instance;
                if (Input.anyKeyDown)
                {
                    if (Input.GetKeyDown(KeyCode.F9)) window.ToggleList();
                    if (window.IsOpen) HandleScaleKeys();
                }

                // Unity calls OnGUI several times a frame on every enabled script, so only enable it while the window is open
                bool wantDrawer = window.IsOpen;
                if (Drawer != null && drawerOn != wantDrawer)
                {
                    drawerOn = wantDrawer;
                    Drawer.enabled = wantDrawer;
                }
            }
            catch (Exception e) { ARBSPlugin.Logger.LogError(e.ToString()); }
        }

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
            if (!Singleton<GameWorld>.Instantiated) return false;
            var me = Singleton<GameWorld>.Instance.MainPlayer;
            return me != null && me.HealthController != null && me.HealthController.IsAlive;
        }
    }

    /// Draws the window. Kept separate so it can be switched off while nothing is shown.
    public class WindowDrawer : MonoBehaviour
    {
        public WindowDrawer(IntPtr pointer) : base(pointer) { }

        public void OnGUI()
        {
            try { HitLogWindow.Instance.OnGUI(); }
            catch (Exception e) { ARBSPlugin.Logger.LogError(e.ToString()); HitLogWindow.Instance.Reset(); }   // close instead of erroring every frame
        }
    }

    // ---------- config ----------

    static class Settings
    {
        public static ConfigEntry<string> ButtonSide;
        public static ConfigEntry<float> ButtonOffset, ButtonSize;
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
        }
    }

    // ---------- the damage hook ----------

    class HitRecorder : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Player), nameof(Player.ApplyDamageInfo));

        // Runs after any player takes a hit, bots shooting bots included, so the cheap checks come first.
        [PatchPostfix]
        static void Postfix(Player __instance, DamageInfo damageInfo, EBodyPart bodyPartType)
        {
            try
            {
                if (__instance == null || damageInfo == null || __instance.IsYourPlayer) return;

                var attacker = damageInfo.Player?.iPlayer;
                if (attacker == null || !attacker.IsYourPlayer) return;

                var target = RaidLog.GetOrAdd(__instance.ProfileId, __instance.Profile?.Info?.Nickname);
                if (target.Killed) return;                       // ignore hits on a corpse

                string ammoId = damageInfo.SourceId;
                RaidLog.AddHit(target, new Hit
                {
                    Part = bodyPartType,
                    Damage = damageInfo.Damage,
                    Ammo = AmmoInfo.Name(ammoId),
                    Caliber = AmmoInfo.Caliber(ammoId, damageInfo.Weapon)
                });

                var health = __instance.HealthController;
                if (health != null && !health.IsAlive) RaidLog.MarkKilled(target);
            }
            catch (Exception e) { ARBSPlugin.Logger.LogError(e.ToString()); }
        }
    }
}
