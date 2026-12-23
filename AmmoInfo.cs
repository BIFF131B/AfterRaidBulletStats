using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ARBS
{
    /// Turns an ammo item ID into a readable name and caliber.
    static class AmmoInfo
    {
        static readonly Dictionary<string, string> nameCache = new Dictionary<string, string>();
        static readonly Dictionary<string, string> caliberCache = new Dictionary<string, string>();
        static bool templateFailLogged;

        // ----- public -----

        public static string Name(string id)
        {
            if (string.IsNullOrEmpty(id)) return "?";
            if (nameCache.TryGetValue(id, out var cached)) return cached;

            string name = null;
            try { name = ResolveName(id); }
            catch (Exception e) { ARBSPlugin.Logger.LogWarning("Ammo lookup failed: " + e.Message); }

            name ??= id;
            nameCache[id] = name;
            return name;
        }

        public static string Caliber(string id, Item weapon)
        {
            if (!string.IsNullOrEmpty(id) && caliberCache.TryGetValue(id, out var cached)) return cached;

            string raw = null;
            try
            {
                if (!string.IsNullOrEmpty(id))
                    raw = FindTemplate(id)?.TryCast<AmmoTemplate>()?.Caliber;
                if (string.IsNullOrEmpty(raw))
                    raw = weapon?.TryCast<Weapon>()?.AmmoCaliber;        
            }
            catch (Exception e) { ARBSPlugin.Logger.LogWarning("Caliber lookup failed: " + e.Message); }

            if (string.IsNullOrEmpty(raw)) return "";
            string result = PrettyCaliber(raw);
            if (!string.IsNullOrEmpty(id)) caliberCache[id] = result;
            return result;
        }

        /// Touches the item templates once at raid start, so a slow first lookup doesn't land on your first hit.
        public static void Warmup()
        {
            try { FindTemplate("5449016a4bdc2d6f028b456f"); }       // any ID will do; this one is roubles
            catch (Exception e) { ARBSPlugin.Logger.LogWarning("Ammo warmup failed: " + e.Message); }
        }

        // ----- naming -----

        static string ResolveName(string id)
        {
            string direct = Localize(id + " ShortName") ?? Localize(id + " Name");
            if (!string.IsNullOrEmpty(direct)) return direct;

            var template = FindTemplate(id);
            if (template == null) return null;

            string loc = Localize(template.ShortNameLocalizationKey) ?? Localize(template.NameLocalizationKey);
            if (!string.IsNullOrEmpty(loc)) return loc;

            string raw = template.Name;
            return string.IsNullOrEmpty(raw)
                ? null
                : Regex.Replace(raw, "^patron_", "", RegexOptions.IgnoreCase).Replace('_', ' ');
        }

        static string PrettyCaliber(string raw)
        {
            string loc = Localize(raw);                                  // "Caliber545x39" -> "5.45x39"
            if (!string.IsNullOrEmpty(loc)) return loc;

            string s = Regex.Replace(raw, "^Caliber", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, "^127x", "12.7x");
            return Regex.Replace(s, "^(\\d)(\\d{2})x", "$1.$2x");          // 762x39 -> 7.62x39
        }

        // ----- game lookups -----

        static ItemTemplate FindTemplate(string id)
        {
            if (!Singleton<ItemFactory>.Instantiated)
            {
                LogTemplateFailure("item factory not ready");
                return null;
            }
            var templates = Singleton<ItemFactory>.Instance.ItemTemplates;
            if (templates == null) return null;
            return templates.TryGetValue(new MongoID(id), out var template) ? template : null;
        }

        static void LogTemplateFailure(string why)
        {
            if (templateFailLogged) return;
            templateFailLogged = true;
            ARBSPlugin.Logger.LogWarning("Item templates unavailable (" + why + "), falling back to the weapon's caliber.");
        }

        static string Localize(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string result = key.Localized(null);
            return string.IsNullOrEmpty(result) || result == key ? null : result;
        }
    }
}
