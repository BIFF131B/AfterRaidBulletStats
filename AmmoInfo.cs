using Comfort.Common;
using EFT;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace ARBS
{
    /// Turns an ammo item ID into a readable name and caliber.
    static class AmmoInfo
    {
        const BindingFlags AnyMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const BindingFlags StaticMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        static readonly Dictionary<string, string> nameCache = new Dictionary<string, string>();
        static readonly Dictionary<string, string> caliberCache = new Dictionary<string, string>();
        static Type[] gameTypes;
        static IDictionary templates;
        static List<Type> templateHolders;
        static MethodInfo localizer;
        static bool localizerSearched, templateFailLogged;

        // ----- public -----

        public static string Name(object sourceId)
        {
            string id = sourceId?.ToString();
            if (string.IsNullOrEmpty(id)) return "?";
            if (nameCache.TryGetValue(id, out var cached)) return cached;

            string name = null;
            try { name = ResolveName(id); }
            catch (Exception e) { ARBSPlugin.Log.LogWarning("Ammo lookup failed: " + e.Message); }

            if (name == null) return id;               // not cached, so it retries on the next hit
            nameCache[id] = name;
            return name;
        }

        public static string Caliber(object sourceId, object weapon)
        {
            string id = sourceId?.ToString();
            if (!string.IsNullOrEmpty(id) && caliberCache.TryGetValue(id, out var cached)) return cached;

            string raw = null;
            try
            {
                if (!string.IsNullOrEmpty(id))
                    raw = Reflect.Get(FindTemplate(id), "Caliber") as string;
                if (string.IsNullOrEmpty(raw))
                    raw = Reflect.Get(weapon, "AmmoCaliber") as string;   // fallback: the weapon's own caliber
            }
            catch (Exception e) { ARBSPlugin.Log.LogWarning("Caliber lookup failed: " + e.Message); }

            if (string.IsNullOrEmpty(raw)) return "";
            string result = PrettyCaliber(raw);
            if (!string.IsNullOrEmpty(id)) caliberCache[id] = result;
            return result;
        }

        // ----- naming -----

        static string ResolveName(string id)
        {
            // 1) direct localization, no templates needed
            string direct = Localize(id + " ShortName") ?? Localize(id + " Name");
            if (!string.IsNullOrEmpty(direct)) return direct;

            // 2) item template
            var template = FindTemplate(id);
            if (template == null) return null;

            string loc = Localize(Reflect.Get(template, "ShortNameLocalizationKey") as string)
                      ?? Localize(Reflect.Get(template, "NameLocalizationKey") as string);
            if (!string.IsNullOrEmpty(loc)) return loc;

            string raw = (Reflect.Get(template, "Name") ?? Reflect.Get(template, "_name")) as string;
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

        static Type[] GameTypes()
        {
            if (gameTypes != null) return gameTypes;
            try { gameTypes = typeof(Player).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { gameTypes = ex.Types.Where(t => t != null).ToArray(); }
            return gameTypes;
        }

        static object FindTemplate(string id)
        {
            if (templates == null && !LoadTemplates()) return null;
            foreach (DictionaryEntry e in templates)
                if (e.Key != null && e.Key.ToString() == id) return e.Value;
            return null;
        }

        static bool LoadTemplates()
        {
            if (templateHolders == null)
            {
                templateHolders = new List<Type>();
                foreach (var t in GameTypes())
                {
                    if (t.IsGenericTypeDefinition) continue;
                    var f = t.GetField("ItemTemplates", AnyMember);
                    var p = t.GetProperty("ItemTemplates", AnyMember);
                    Type memberType = f != null ? f.FieldType : p?.PropertyType;
                    if (memberType != null && typeof(IDictionary).IsAssignableFrom(memberType))
                        templateHolders.Add(t);
                }
                if (templateHolders.Count == 0) LogTemplateFailure("no class with a dictionary ItemTemplates member found");
            }

            foreach (var t in templateHolders)
            {
                try
                {
                    var f = t.GetField("ItemTemplates", AnyMember);
                    var p = t.GetProperty("ItemTemplates", AnyMember);
                    var getter = p?.GetGetMethod(true);
                    bool isStatic = f != null ? f.IsStatic : (getter != null && getter.IsStatic);

                    object holder = null;
                    if (!isStatic)
                    {
                        var singleton = typeof(Singleton<>).MakeGenericType(t);
                        holder = singleton.GetProperty("Instance", StaticMember)?.GetValue(null, null)
                              ?? singleton.GetField("Instance", StaticMember)?.GetValue(null);
                        if (holder == null) continue;                       // not ready yet, retry later
                    }

                    var dict = (f != null ? f.GetValue(holder) : p.GetValue(holder, null)) as IDictionary;
                    if (dict != null && dict.Count > 0)
                    {
                        templates = dict;
                        ARBSPlugin.Log.LogInfo("Item template dictionary found in: " + t.FullName);
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }

        static void LogTemplateFailure(string why)
        {
            if (templateFailLogged) return;
            templateFailLogged = true;
            ARBSPlugin.Log.LogWarning("Item templates unavailable (" + why + ").");
        }

        static string Localize(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;

            if (!localizerSearched)
            {
                localizerSearched = true;
                foreach (var t in GameTypes().Where(t => t.IsAbstract && t.IsSealed))      // static classes only
                {
                    localizer = t.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m =>
                    {
                        var ps = m.GetParameters();
                        return m.Name == "Localized" && ps.Length >= 1 && ps[0].ParameterType == typeof(string)
                            && ps.Skip(1).All(p => p.IsOptional);
                    });
                    if (localizer != null) break;
                }
            }
            if (localizer == null) return null;

            var pars = localizer.GetParameters();
            var args = new object[pars.Length];
            args[0] = key;
            for (int i = 1; i < pars.Length; i++) args[i] = pars[i].DefaultValue;

            var result = localizer.Invoke(null, args) as string;
            return string.IsNullOrEmpty(result) || result == key ? null : result;
        }
    }
}