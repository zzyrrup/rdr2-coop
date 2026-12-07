// Which train configuration a real train most likely came from, by its cars'
// models: the game can list a configuration's cars, but can't say which
// configuration a train was built from. Pure, so it's tested; TrainConfigs
// gives it the game's lists (0.8.0, [Gameplay] Trains).
using System;
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    public static class TrainMatch
    {
        public const int Exact = 1000;

        // trains: the train's car models in order (tried with and without the
        // engine: which way the game counts isn't sure). An exact match wins;
        // else the configuration with the same first car and the most cars in
        // the same place (cars uncoupled, say), then the nearest length. 0 when
        // none starts with the same car (a loose carriage): no copy beats a
        // wrong train. alike: the cars in place, or Exact.
        public static uint Closest(IDictionary<uint, List<uint>> configs, IEnumerable<IList<uint>> trains, out int alike)
        {
            uint best = 0;
            int bestGap = int.MaxValue;
            alike = 0;
            foreach (var t in trains)
                foreach (var kv in configs)
                {
                    var c = kv.Value;
                    if (t.Count == 0 || c.Count == 0 || t[0] != c[0]) continue;
                    if (c.SequenceEqual(t)) { alike = Exact; return kv.Key; }
                    int same = 0;
                    for (int i = 0; i < Math.Min(c.Count, t.Count); i++) if (c[i] == t[i]) same++;
                    int gap = Math.Abs(c.Count - t.Count);
                    if (same > alike || (same == alike && gap < bestGap)) { best = kv.Key; alike = same; bestGap = gap; }
                }
            return best;
        }

        // How many of the cars we can see sit anywhere in a configuration.
        // A story train whose first car is a flatcar matches nothing in Closest
        // (a loose carriage is not a train). The configuration that contains
        // the most of those cars is the one to build. 0 when none of them appear.
        public static uint Overlap(IDictionary<uint, List<uint>> configs, IList<uint> seen, out int shared)
        {
            uint best = 0;
            shared = 0;
            int bestGap = int.MaxValue;
            if (configs == null || seen == null || seen.Count == 0) return 0;
            var have = new HashSet<uint>(seen);
            foreach (var kv in configs)
            {
                var c = kv.Value;
                if (c == null || c.Count == 0) continue;
                int n = 0;
                foreach (uint m in have) if (c.Contains(m)) n++;
                if (n == 0) continue;
                int gap = Math.Abs(c.Count - seen.Count);
                if (n > shared || (n == shared && gap < bestGap)) { best = kv.Key; shared = n; bestGap = gap; }
            }
            return best;
        }

        // A story consist is still a train when the carriage list never named an
        // engine: two or more cars together, or one the mission itself spawned.
        // One loose flatcar out in the world is not.
        public static bool WorthACopy(bool story, int parts, bool missionEntity) =>
            story && (parts >= 2 || missionEntity);

        /// <summary>
        /// Loose cars (a model no configuration starts with) within <paramref name="reach"/>
        /// of an engine join that engine. Loose cars within reach of each other, and of
        /// no engine, are one train: the story consist that never reported an engine.
        /// Cars already listed on an engine (<paramref name="linked"/>) are left out.
        /// Each group is an anchor index and the extra loose-car indexes.
        /// </summary>
        public static List<(int anchor, int[] extra)> Group(IList<uint> models, IList<bool> linked, IList<Vec3> at, ICollection<uint> engineModels, float reach)
        {
            var result = new List<(int, int[])>();
            if (models == null || at == null || linked == null) return result;
            int n = Math.Min(models.Count, Math.Min(at.Count, linked.Count));
            var engines = new List<int>();
            var loose = new List<int>();
            var starts = engineModels ?? new HashSet<uint>();
            for (int i = 0; i < n; i++)
            {
                if (linked[i]) continue;
                if (starts.Contains(models[i])) engines.Add(i);
                else loose.Add(i);
            }
            var extras = new Dictionary<int, List<int>>();
            foreach (int e in engines) extras[e] = new List<int>();
            var left = new List<int>();
            foreach (int c in loose)
            {
                int best = -1;
                float bestD = reach;
                foreach (int e in engines)
                {
                    float d = Vec3.Distance(at[c], at[e]);
                    if (d <= bestD) { bestD = d; best = e; }
                }
                if (best >= 0) extras[best].Add(c);
                else left.Add(c);
            }
            foreach (int e in engines) result.Add((e, extras[e].ToArray()));
            var used = new bool[left.Count];
            for (int i = 0; i < left.Count; i++)
            {
                if (used[i]) continue;
                var cluster = new List<int>();
                var q = new Queue<int>();
                used[i] = true;
                q.Enqueue(i);
                while (q.Count > 0)
                {
                    int a = q.Dequeue();
                    cluster.Add(left[a]);
                    for (int j = 0; j < left.Count; j++)
                    {
                        if (used[j]) continue;
                        if (Vec3.Distance(at[left[a]], at[left[j]]) <= reach)
                        {
                            used[j] = true;
                            q.Enqueue(j);
                        }
                    }
                }
                result.Add((cluster[0], cluster.Skip(1).ToArray()));
            }
            return result;
        }
    }
}
