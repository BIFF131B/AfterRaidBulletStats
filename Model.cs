using EFT;
using HarmonyLib;
using System.Collections.Generic;
using System.Linq;

namespace ARBS
{
    public class Hit
    {
        public EBodyPart Part;
        public float Damage;
        public string Ammo;
        public string Caliber;
    }

    public class TargetRecord
    {
        public string Name;
        public bool Killed;
        public List<Hit> Hits = new List<Hit>();
        public float Total => Hits.Sum(h => h.Damage);
    }

    /// Everything recorded during the current raid.
    public static class RaidLog
    {
        public static readonly List<TargetRecord> Targets = new List<TargetRecord>();   // every target you hit
        public static readonly List<TargetRecord> Kills = new List<TargetRecord>();     // only targets you killed
        static readonly Dictionary<string, TargetRecord> byProfile = new Dictionary<string, TargetRecord>();

        public static void Clear()
        {
            Targets.Clear();
            Kills.Clear();
            byProfile.Clear();
        }

        public static TargetRecord GetOrAdd(string profileId, string name)
        {
            if (!byProfile.TryGetValue(profileId, out var target))
            {
                target = new TargetRecord { Name = name };
                byProfile[profileId] = target;
                Targets.Add(target);
            }
            return target;
        }

        public static void MarkKilled(TargetRecord target)
        {
            if (target.Killed) return;
            target.Killed = true;
            Kills.Add(target);
        }
    }

    static class Reflect
    {
        public static object Get(object obj, params string[] names)
        {
            if (obj == null) return null;
            var t = Traverse.Create(obj);
            foreach (var n in names)
            {
                var f = t.Field(n);
                if (f.FieldExists()) return f.GetValue();
                var p = t.Property(n);
                if (p.PropertyExists()) return p.GetValue();
            }
            return null;
        }
    }
}