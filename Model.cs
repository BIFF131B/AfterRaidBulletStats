using EFT;
using System.Collections.Generic;

namespace ARBS
{
    public class Hit
    {
        public EBodyPart Part;
        public float Damage;
        public string Ammo;
        public string Caliber;

        // display text, built once when the hit is recorded instead of every frame the window is open
        public string IndexText, PartText, AmmoText, CaliberText, DamageText;
    }

    public class TargetRecord
    {
        public string ProfileId;
        public string Name;
        public bool Killed;
        public readonly List<Hit> Hits = new List<Hit>();

        // kept up to date as hits come in, so the window doesn't re-add them every frame
        public float Total { get; private set; }
        public float MaxDamage { get; private set; }

        public string HitsText = "0", TotalText = "0", AverageText = "0";
        string listLabel;
        int listLabelIndex = -1;

        public void Add(Hit hit)
        {
            Hits.Add(hit);
            Total += hit.Damage;
            if (hit.Damage > MaxDamage) MaxDamage = hit.Damage;

            hit.IndexText = Hits.Count.ToString();
            hit.PartText = HitLogWindow.PrettyPart(hit.Part);
            hit.AmmoText = string.IsNullOrEmpty(hit.Ammo) ? "?" : hit.Ammo;
            hit.CaliberText = string.IsNullOrEmpty(hit.Caliber) ? "-" : hit.Caliber;
            hit.DamageText = hit.Damage.ToString("F1");

            HitsText = Hits.Count.ToString();
            TotalText = Total.ToString("F0");
            AverageText = (Total / Hits.Count).ToString("F1");
            listLabel = null;
        }

        public void MarkChanged() => listLabel = null;

        /// The row text in the F9 list, rebuilt only when this target changes.
        public string ListLabel(int index)
        {
            if (listLabel == null || listLabelIndex != index)
            {
                listLabelIndex = index;
                string status = Killed ? "<color=#e05050>KILLED</color>" : "<color=#9aa0a6>NOT KILLED</color>";
                listLabel = $"#{index + 1}   {Name}      {Hits.Count} hits   {Total:F0} dmg      {status}";
            }
            return listLabel;
        }
    }

    /// Everything recorded during the current raid.
    public static class RaidLog
    {
        public static readonly List<TargetRecord> Targets = new List<TargetRecord>();
        public static readonly List<TargetRecord> Kills = new List<TargetRecord>(); 
        static readonly Dictionary<string, TargetRecord> byProfile = new Dictionary<string, TargetRecord>();

        public static int HitCount { get; private set; }
        public static float DamageTotal { get; private set; }
        static string summary;

     
        public static string Summary =>
            summary ??= $"{Targets.Count} targets   {HitCount} hits   {DamageTotal:F0} damage";

        public static void Clear()
        {
            Targets.Clear();
            Kills.Clear();
            byProfile.Clear();
            HitCount = 0;
            DamageTotal = 0f;
            summary = null;
        }

        public static void AddHit(TargetRecord target, Hit hit)
        {
            target.Add(hit);
            HitCount++;
            DamageTotal += hit.Damage;
            summary = null;
        }

        public static TargetRecord GetOrAdd(string profileId, string name)
        {
            if (!byProfile.TryGetValue(profileId, out var target))
            {
                target = new TargetRecord { ProfileId = profileId, Name = name };
                byProfile[profileId] = target;
                Targets.Add(target);
            }
            return target;
        }

        /// The record for a player you hit this raid, or null.
        public static TargetRecord Find(string profileId) =>
            profileId != null && byProfile.TryGetValue(profileId, out var target) ? target : null;

        public static void MarkKilled(TargetRecord target)
        {
            if (target.Killed) return;
            target.Killed = true;
            target.MarkChanged();
            Kills.Add(target);
        }
    }
}
