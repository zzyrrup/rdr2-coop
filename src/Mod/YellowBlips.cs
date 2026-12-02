// The host's yellow mission objectives, shared with guests while a story mission
// is running. Listing them with GET_FIRST_BLIP_INFO_ID (0x1BEDE233E6CD2A1F) is
// not possible here: ScriptHookRDR2 from Feb 2023 does not have that native, and
// calling it closes the game. DOES_BLIP_EXIST on a handle the game did not hand
// out closed it before, so handles are never guessed.
//
// Instead the host makes two tiny friendly markers of its own (not the mission
// destination style: that one stays on her map as an extra destination pin),
// asks the hook where those two handles live, and from that pair learns the
// marker array. The two markers are removed on the next read. Reading the array
// copies memory and does not call into the game. A build that does not lay out
// this way logs once and shares nothing.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class YellowBlips
    {
        const int MaxSlots = 2048;
        static bool _ready, _failed, _failLogged, _routeOnly;
        static int _zeros, _nulls, _bad, _failAt, _slotKind, _posStep;
        static int _stride, _posAt, _markAt, _ptrAt = -1, _slots = MaxSlots;
        static float _ox, _oy, _oz;
        static long _basis;
        static bool _useSprite;
        static uint[] _styles, _sprites;
        static Vec3 _probeA, _probeB;
        static int _waitA, _waitB;   // made last read; the game fills their position a tick later
        static Vector3 _waitPa, _waitPb;
        // The yellow line, including one stuck to a companion (Dutch) rather than a map dot.
        static readonly uint[] GoldMods =
        {
            0x900A4D0A,   // BLIP_MODIFIER_FORCE_GPS
            0xDF69E371,   // BLIP_MODIFIER_COMPANION_OBJECTIVE
            0xE80A86F4,   // BLIP_MODIFIER_OBJECTIVE
            0xC586CF7A,   // BLIP_MODIFIER_FRIENDLY_OBJECTIVE
            0x00DC7BE1,   // BLIP_MODIFIER_COMPASS_OBJECTIVE
        };
        // Story camps. A plain dot within 30 m of one is camp, not the mission.
        static readonly Vec3[] Camps =
        {
            new Vec3(-129f, -24f, 95f),       // Horseshoe Overlook
            new Vec3(686f, -1252f, 44f),      // Clemens Point
            new Vec3(1890f, -1850f, 43f),     // Shady Belle
            new Vec3(2252f, -768f, 42f),      // Lakay
            new Vec3(2354f, 1371f, 106f),     // Beaver Hollow
            new Vec3(-1346f, 2404f, 307f),    // Colter
            new Vec3(-2565f, 348f, 151f),     // Pronghorn Ranch
            new Vec3(-1642f, -1362f, 84f),    // Beecher's Hope
        };
        static bool _actorLogged;
        static uint _objectiveStyle;
        static readonly byte[] _target = new byte[0x400];

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = false)]
        static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out int read);

        [DllImport("ScriptHookRDR2.dll", ExactSpelling = true, EntryPoint = "?getScriptHandleBaseAddress@@YAPEAEH@Z")]
        static extern IntPtr ScriptHandleAddress(int handle);

        public static List<Objective> Read(Vec3 near, float radius)
        {
            // A story scene, or the seconds after it: drop any probe pins. Leaving them
            // up is how she got a stack of destination blips on her own map.
            if (MissionProbe.SceneSettling || MissionProbe.InMissionScene || MissionProbe.HostQuiet
                || MissionProbe.RestartHold || MissionProbe.EntityHold || MissionProbe.ReleaseTick)
            {
                Delete(ref _waitA);
                Delete(ref _waitB);
                return new List<Objective>();
            }
            var seen = new List<MissionBlips.Seen>();
            if (Ensure())
            {
                foreach (var s in Collect())
                {
                    if (MissionBlips.CampDot(s.Position, s.Route, Camps)) continue;
                    seen.Add(s);
                }
            }
            // A ride objective is a blip on the person or the horse, not a coord pin.
            // The blip-list native is not in this hook, so each live ped and vehicle
            // is asked for the blip the game already gave it.
            try { Actors(seen); }
            catch (Exception e)
            {
                if (!_actorLogged) { _actorLogged = true; CoopScript.Log("yellow line on a person: " + e.Message); }
            }
            return MissionBlips.Choose(seen, near, radius, true);
        }

        static bool Ensure()
        {
            if (_ready) return true;
            // A miss used to be permanent, so the whole mission had no yellow line.
            // Try again once the map has had a moment.
            if (_failed && unchecked(Environment.TickCount - _failAt) < 20000) return false;
            _failed = false;
            _bad = _nulls = _zeros = 0;
            try { return Calibrate(); }
            catch (Exception e)
            {
                Fail(e.Message);
                return false;
            }
        }

        static bool Calibrate()
        {
            if (_waitA != 0)
            {
                int a = _waitA, b = _waitB;
                var pa = _waitPa;
                var pb = _waitPb;
                _waitA = _waitB = 0;
                try { return Measure(a, b, pa, pb); }
                finally { Delete(ref a); Delete(ref b); }
            }
            int n = 0, m = 0;
            try
            {
                var pa = new Vector3(80f, 120f, 40f);
                var pb = new Vector3(80f, 180f, 40f);
                // Not the mission-destination style. That one stays on her map as an
                // extra "destination" pin, and a second try adds another.
                uint style = MISC.GET_HASH_KEY("BLIP_STYLE_FRIENDLY");
                if (style == 0) { Fail("the probe style has no hash"); return false; }
                n = MAP.BLIP_ADD_FOR_COORDS(style, pa);
                m = MAP.BLIP_ADD_FOR_COORDS(style, pb);
                if (n != 0) MAP.SET_BLIP_SCALE(n, 0.01f);
                if (m != 0) MAP.SET_BLIP_SCALE(m, 0.01f);
                if (n == 0 || m == 0)
                {
                    if (++_zeros >= 8) Fail("the game did not make a marker to measure");
                    return false;
                }
                _waitA = n;
                _waitB = m;
                _waitPa = pa;
                _waitPb = pb;
                n = m = 0;
                return false;
            }
            finally
            {
                Delete(ref n);
                Delete(ref m);
            }
        }

        static bool Measure(int a, int b, Vector3 pa, Vector3 pb)
        {
            uint style = MISC.GET_HASH_KEY("BLIP_STYLE_FRIENDLY");
            // The game moves the probe (ground, a road). The bytes hold where it
            // actually put the pin, which is not the point we asked for.
            Vector3 ga = pa, gb = pb;
            try
            {
                var ra = MAP.GET_BLIP_COORDS(a);
                var rb = MAP.GET_BLIP_COORDS(b);
                if (ra.X != 0f || ra.Y != 0f) ga = ra;
                if (rb.X != 0f || rb.Y != 0f) gb = rb;
            }
            catch (Exception e) { CoopScript.Log("yellow mission blips: " + e.Message); }
            long p1 = ScriptHandleAddress(a).ToInt64();
            long p2 = ScriptHandleAddress(b).ToInt64();
            if (p1 == 0 || p2 == 0)
            {
                if (++_nulls >= 4) Fail("a marker handle does not point at the marker");
                return false;
            }
            int won = -1;
            for (int kind = 0; kind < 4; kind++)
            {
                _slotKind = kind;
                if (!Layout(p1, SlotOf(a), ga, p2, SlotOf(b), gb, pa, pb, style)) continue;
                won = kind;
                if (!_routeOnly) break;
            }
            if (won < 0)
            {
                if (++_bad >= 3)
                    Fail("the marker's position is not in a form this build can read (game has them at "
                         + ga.X.ToString("0.#") + " " + ga.Y.ToString("0.#") + " and "
                         + gb.X.ToString("0.#") + " " + gb.Y.ToString("0.#") + ")");
                return false;
            }
            _slotKind = won;
            _probeA = new Vec3(ga.X, ga.Y, ga.Z);
            _probeB = new Vec3(gb.X, gb.Y, gb.Z);
            int top = SlotOf(a) > SlotOf(b) ? SlotOf(a) : SlotOf(b);
            _slots = top + 256 > MaxSlots ? top + 256 : MaxSlots;
            if (_slots > 8192) _slots = 8192;
            _ready = true;
            CoopScript.Log("yellow mission blips: sharing the host's objective markers (stride 0x" + _stride.ToString("X")
                           + ", position +" + _posAt + (_routeOnly ? ", the yellow line only" : ", mark +" + _markAt) + ")");
            return true;
        }

        // 0: index in the high byte, as entity handles. The others are the layouts this build may use instead.
        static int SlotOf(int handle)
        {
            if (handle == 0) return -1;
            uint h = (uint)handle;
            if (_slotKind == 1) return (int)(h & 0xFFFF);
            if (_slotKind == 2) return (int)(h >> 16);
            if (_slotKind == 3) return (int)(h & 0xFF);
            return (int)(h >> 8);
        }

        static bool Layout(long p1, int s1, Vector3 ga, long p2, int s2, Vector3 gb, Vector3 pa, Vector3 pb, uint style)
        {
            var head1 = new byte[0x100];
            var head2 = new byte[0x100];
            if (!ReadBytes(p1, head1) || !ReadBytes(p2, head2)) return false;
            var c1 = Pointers(p1, head1);
            var c2 = Pointers(p2, head2);
            var buf1 = new byte[0xC00];
            var buf2 = new byte[0xC00];
            var sprites = new uint[] { MISC.GET_HASH_KEY("blip_objective"), MISC.GET_HASH_KEY("blip_objective_minor") };
            int headerStride;
            bool held = false;
            if (MissionBlips.TryStride(p1, s1, p2, s2, out headerStride)
                && HeaderPos(p1, p2, s1, headerStride, ga, gb, pa, pb, style, sprites))
                return true;
            for (int i = 0; i < c1.Count; i++)
            {
                if (!ReadBytes(c1[i], buf1)) continue;
                for (int j = 0; j < c2.Count; j++)
                {
                    int stride;
                    if (!MissionBlips.TryStride(c1[i], s1, c2[j], s2, out stride)) continue;
                    if (!ReadBytes(c2[j], buf2)) continue;
                    int pos, step;
                    bool shifted;
                    var wa = ga;
                    var wb = gb;
                    bool got = MissionBlips.TryPos(buf1, ga.X, ga.Y, ga.Z, buf2, gb.X, gb.Y, gb.Z, 2f, out pos, out step, out shifted);
                    if (!got)
                    {
                        got = MissionBlips.TryPos(buf1, pa.X, pa.Y, pa.Z, buf2, pb.X, pb.Y, pb.Z, 2f, out pos, out step, out shifted);
                        wa = pa;
                        wb = pb;
                    }
                    if (!got || pos < 0 || pos + step + 4 > stride) continue;
                    float ox = 0f, oy = 0f, oz = 0f;
                    if (shifted && !SameOrigin(buf1, buf2, pos, step, wa, wb, out ox, out oy, out oz)) continue;
                    int mark = MissionBlips.SharedU32(buf1, buf2, style);
                    bool sprite = false;
                    if (mark < 0)
                    {
                        for (int k = 0; k < sprites.Length && mark < 0; k++)
                            if (sprites[k] != 0) mark = MissionBlips.SharedU32(buf1, buf2, sprites[k]);
                        sprite = mark >= 0;
                    }
                    bool routeOnly = mark < 0;
                    if (routeOnly && held) continue;
                    int span = step + 4;
                    if (!routeOnly && (mark + 4 > stride || Overlap(pos, span, mark, 4))) continue;
                    _basis = c1[i] - (long)s1 * stride;
                    _stride = stride;
                    _posAt = pos;
                    _posStep = step;
                    _markAt = routeOnly ? -1 : mark;
                    _routeOnly = routeOnly;
                    _useSprite = sprite;
                    _ox = ox;
                    _oy = oy;
                    _oz = oz;
                    _ptrAt = -1;
                    _styles = Hashes(MissionBlips.YellowStyles);
                    _sprites = sprites;
                    if (!routeOnly) return true;
                    held = true;
                }
            }
            return held;
        }

        // Both probes must say the same origin, or this offset is a coincidence.
        static bool SameOrigin(byte[] a, byte[] b, int pos, int step, Vector3 ga, Vector3 gb, out float ox, out float oy, out float oz)
        {
            ox = oy = oz = 0f;
            if (pos < 0 || pos + step + 4 > a.Length || pos + step + 4 > b.Length) return false;
            float ax = BitConverter.ToSingle(a, pos), ay = BitConverter.ToSingle(a, pos + step);
            float bx = BitConverter.ToSingle(b, pos), by = BitConverter.ToSingle(b, pos + step);
            ox = ga.X - ax;
            oy = ga.Y - ay;
            float ox2 = gb.X - bx, oy2 = gb.Y - by;
            if (ox - ox2 > 1f || ox2 - ox > 1f || oy - oy2 > 1f || oy2 - oy > 1f) return false;
            int zAt = pos + step * 2;
            if (zAt + 4 <= a.Length && zAt + 4 <= b.Length)
            {
                float az = ga.Z - BitConverter.ToSingle(a, zAt);
                float bz = gb.Z - BitConverter.ToSingle(b, zAt);
                if (az - bz <= 1f && bz - az <= 1f) oz = az;
            }
            return true;
        }

        // The two probe handles sit in one array, and the position is either in that
        // object or behind one pointer both of them share. Heap copies of the position
        // are not a stride apart, which is why the old search never saw them.
        static bool HeaderPos(long p1, long p2, int s1, int stride, Vector3 ga, Vector3 gb, Vector3 pa, Vector3 pb, uint style, uint[] sprites)
        {
            if (stride < 0x20 || stride > 0xC00) return false;
            var a = new byte[stride];
            var b = new byte[stride];
            if (!ReadBytes(p1, a, stride) || !ReadBytes(p2, b, stride)) return false;
            if (Pointed(a, b, -1, p1, s1, stride, ga, gb, pa, pb, style, sprites)) return true;
            int slots = stride < 0x80 ? stride : 0x80;
            for (int off = 0; off + 8 <= slots; off += 8)
            {
                long c1 = BitConverter.ToInt64(a, off);
                long c2 = BitConverter.ToInt64(b, off);
                if (c1 < 0x10000 || c2 < 0x10000 || c1 == p1 || c2 == p2) continue;
                if (!ReadBytes(c1, _target)) continue;
                var other = new byte[0x400];
                if (!ReadBytes(c2, other)) continue;
                if (Pointed(_target, other, off, p1, s1, stride, ga, gb, pa, pb, style, sprites)) return true;
            }
            return false;
        }

        static bool Pointed(byte[] a, byte[] b, int ptrAt, long basis, int s1, int stride, Vector3 ga, Vector3 gb, Vector3 pa, Vector3 pb, uint style, uint[] sprites)
        {
            int pos, step;
            bool shifted;
            var wa = ga;
            var wb = gb;
            bool got = MissionBlips.TryPos(a, ga.X, ga.Y, ga.Z, b, gb.X, gb.Y, gb.Z, 2f, out pos, out step, out shifted);
            if (!got)
            {
                got = MissionBlips.TryPos(a, pa.X, pa.Y, pa.Z, b, pb.X, pb.Y, pb.Z, 2f, out pos, out step, out shifted);
                wa = pa;
                wb = pb;
            }
            if (!got || pos < 0 || pos + step + 4 > a.Length) return false;
            float ox, oy, oz;
            if (shifted)
            {
                if (!SameOrigin(a, b, pos, step, wa, wb, out ox, out oy, out oz)) return false;
            }
            else ox = oy = oz = 0f;
            int mark = MissionBlips.SharedU32(a, b, style);
            bool sprite = false;
            if (mark < 0 && sprites != null)
            {
                for (int k = 0; k < sprites.Length && mark < 0; k++)
                    if (sprites[k] != 0) mark = MissionBlips.SharedU32(a, b, sprites[k]);
                sprite = mark >= 0;
            }
            bool routeOnly = mark < 0;
            // A shared origin with no style hash is too easy to invent from two random numbers.
            if (shifted && routeOnly) return false;
            if (!routeOnly && (mark + 4 > a.Length || Overlap(pos, step + 4, mark, 4))) return false;
            _basis = basis - (long)s1 * stride;
            _stride = stride;
            _posAt = pos;
            _posStep = step;
            _markAt = routeOnly ? -1 : mark;
            _routeOnly = routeOnly;
            _useSprite = sprite;
            _ptrAt = ptrAt;
            _ox = ox;
            _oy = oy;
            _oz = oz;
            _styles = Hashes(MissionBlips.YellowStyles);
            _sprites = sprites;
            return true;
        }

        static List<MissionBlips.Seen> Collect()
        {
            var seen = new List<MissionBlips.Seen>();
            var skip = new HashSet<int>();
            foreach (int h in Blips.Mine)
            {
                int s = SlotOf(h);
                if (s >= 0) skip.Add(s);
            }
            int stride = _stride;
            int batch = 65536 / stride;
            if (batch < 1) batch = 1;
            var buf = new byte[batch * stride];
            var one = new byte[stride];
            for (int start = 0; start < _slots;)
            {
                int n = _slots - start;
                if (n > batch) n = batch;
                int bytes = n * stride;
                long at = _basis + (long)start * stride;
                if (!ReadBytes(at, buf, bytes))
                {
                    for (int i = 0; i < n; i++)
                    {
                        if (!ReadBytes(_basis + (long)(start + i) * stride, one, stride)) return seen;
                        Take(seen, skip, start + i, one, 0);
                    }
                    return seen;
                }
                for (int i = 0; i < n; i++) Take(seen, skip, start + i, buf, i * stride);
                start += n;
            }
            return seen;
        }

        static void Take(List<MissionBlips.Seen> seen, HashSet<int> skip, int slot, byte[] buf, int origin)
        {
            if (skip.Contains(slot)) return;
            byte[] body = buf;
            int at = origin;
            int span = _stride;
            if (_ptrAt >= 0)
            {
                if (origin + _ptrAt + 8 > buf.Length) return;
                long p = BitConverter.ToInt64(buf, origin + _ptrAt);
                if (p < 0x10000 || !ReadBytes(p, _target)) return;
                body = _target;
                at = 0;
                span = _target.Length;
            }
            int step = _posStep < 4 ? 4 : _posStep;
            if (at + _posAt + step + 4 > body.Length) return;
            bool styleHit = false;
            if (!_routeOnly && _markAt >= 0 && at + _markAt + 4 <= body.Length)
            {
                uint mark = BitConverter.ToUInt32(body, at + _markAt);
                styleHit = Listed(mark, _useSprite ? _sprites : _styles);
            }
            bool route = MarkedSpan(body, at, span);
            if (!route && !styleHit) route = ChildMarked(body, at);
            if (!route && !styleHit) return;
            if (styleHit) route = true;
            float z = 0f;
            int zAt = at + _posAt + step * 2;
            if (zAt + 4 <= body.Length) z = BitConverter.ToSingle(body, zAt) + _oz;
            var pos = new Vec3(
                BitConverter.ToSingle(body, at + _posAt) + _ox,
                BitConverter.ToSingle(body, at + _posAt + step) + _oy,
                z);
            if (Vec3.Distance(pos, _probeA) <= 5f || Vec3.Distance(pos, _probeB) <= 5f) return;
            seen.Add(new MissionBlips.Seen { Handle = slot + 1, Position = pos, Route = route });
        }

        // People and vehicles the game has already handed us. A story ride puts the
        // yellow line on the companion, so the blip lives on that ped.
        static void Actors(List<MissionBlips.Seen> seen)
        {
            var me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            var ids = EntityScan.Peds(new[] { me.Position }, 200f);
            ids.AddRange(EntityScan.Vehicles(new[] { me.Position }, 200f));
            int self = me.Handle;
            int n = 0;
            for (int i = 0; i < ids.Count && n < 48; i++)
            {
                int ent = ids[i];
                if (ent == 0 || ent == self) continue;
                n++;
                int blip = MAP.GET_BLIP_FROM_ENTITY(ent);
                if (blip == 0 || !BlipIsYellow(blip)) continue;
                var c = MAP.GET_BLIP_COORDS(blip);
                var pos = new Vec3(c.X, c.Y, c.Z);
                if (!MissionBlips.Usable(pos)) continue;
                seen.Add(new MissionBlips.Seen { Handle = blip, Position = pos, Route = true });
                if (!_actorLogged)
                {
                    _actorLogged = true;
                    CoopScript.Log("yellow line is on a person or a vehicle at " + c.X.ToString("0.#") + " " + c.Y.ToString("0.#") + " " + c.Z.ToString("0.#"));
                }
            }
        }

        static bool BlipIsYellow(int blip)
        {
            long p = ScriptHandleAddress(blip).ToInt64();
            if (p == 0 || !ReadBytes(p, _target)) return false;
            if (_objectiveStyle == 0) _objectiveStyle = MISC.GET_HASH_KEY("BLIP_STYLE_OBJECTIVE");
            if (Marked(_target, 0, _target.Length)) return true;
            for (int i = 0; i + 8 <= 0x80; i += 8)
            {
                long c = BitConverter.ToInt64(_target, i);
                if (c < 0x10000 || c > 0x7FFFFFFFFFFFL || (c & 7) != 0) continue;
                var child = new byte[0x180];
                if (ReadBytes(c, child) && Marked(child, 0, child.Length)) return true;
            }
            return false;
        }

        // A gold modifier, or the objective style itself. The ride line is often the
        // style on the pin and not one of the modifier hashes.
        static bool Marked(byte[] buf, int origin, int length) => MarkedSpan(buf, origin, length);

        static uint[] _markWords;

        // Objective styles and the objective sprite. A "go to" pin is often the
        // round volume style, not BLIP_STYLE_OBJECTIVE, so that one hash missed
        // Carmody Dell.
        static uint[] MarkWords()
        {
            if (_markWords != null) return _markWords;
            var list = new List<uint>();
            string[] names =
            {
                "BLIP_STYLE_OBJECTIVE", "BLIP_STYLE_OBJECTIVE_MINOR",
                "BLIP_STYLE_OBJECTIVE_VOL_ROUND", "BLIP_STYLE_OBJECTIVE_VOL_BOX",
                "BLIP_STYLE_UPCOMING_OBJECTIVE", "BLIP_STYLE_LOOT_OBJECTIVE",
                "BLIP_STYLE_CHALLENGE_OBJECTIVE", "BLIP_STYLE_NEUTRAL_OBJECTIVE",
                "blip_objective", "blip_objective_minor"
            };
            for (int i = 0; i < names.Length; i++)
            {
                uint h = MISC.GET_HASH_KEY(names[i]);
                if (h != 0) list.Add(h);
            }
            _markWords = list.ToArray();
            return _markWords;
        }

        static bool MarkedSpan(byte[] buf, int origin, int length)
        {
            if (HasGold(buf, origin, length)) return true;
            var words = MarkWords();
            for (int w = 0; w < words.Length; w++)
                if (HasWord(buf, origin, length, words[w])) return true;
            return false;
        }

        // The style often sits one pointer past the position. A bad pointer is skipped.
        static bool ChildMarked(byte[] body, int at)
        {
            int end = body.Length;
            var child = new byte[0x180];
            int followed = 0;
            for (int i = at; i + 8 <= end && followed < 4; i += 8)
            {
                long c = BitConverter.ToInt64(body, i);
                if (c < 0x10000 || c > 0x7FFFFFFFFFFFL || (c & 7) != 0) continue;
                followed++;
                if (ReadBytes(c, child) && MarkedSpan(child, 0, child.Length)) return true;
            }
            return false;
        }

        static bool HasWord(byte[] buf, int origin, int length, uint word)
        {
            var want = BitConverter.GetBytes(word);
            int end = origin + length;
            if (end > buf.Length) end = buf.Length;
            for (int i = origin; i + 4 <= end; i++)
                if (buf[i] == want[0] && buf[i + 1] == want[1] && buf[i + 2] == want[2] && buf[i + 3] == want[3])
                    return true;
            return false;
        }

        // The yellow line stores one of these modifiers on the pin. A dot that does not
        // (someone standing in camp) is not the line. No game call: the bytes are already read.
        static bool HasGold(byte[] buf, int origin, int length)
        {
            int end = origin + length;
            if (end > buf.Length) end = buf.Length;
            for (int g = 0; g < GoldMods.Length; g++)
            {
                var want = BitConverter.GetBytes(GoldMods[g]);
                for (int i = origin; i + 4 <= end; i++)
                    if (buf[i] == want[0] && buf[i + 1] == want[1] && buf[i + 2] == want[2] && buf[i + 3] == want[3])
                        return true;
            }
            return false;
        }

        static uint[] Hashes(string[] names)
        {
            var h = new uint[names.Length];
            for (int i = 0; i < names.Length; i++) h[i] = MISC.GET_HASH_KEY(names[i]);
            return h;
        }

        static bool Listed(uint value, uint[] list)
        {
            if (value == 0 || list == null) return false;
            for (int i = 0; i < list.Length; i++) if (list[i] == value) return true;
            return false;
        }

        static List<long> Pointers(long self, byte[] head)
        {
            var list = new List<long> { self };
            AddPointers(list, self, head, 12);
            int first = list.Count;
            var child = new byte[0x40];
            for (int n = 1; n < first && list.Count < 16; n++)
                if (ReadBytes(list[n], child)) AddPointers(list, list[n], child, 16);
            return list;
        }

        static void AddPointers(List<long> list, long self, byte[] head, int cap)
        {
            for (int i = 0; i + 8 <= head.Length && list.Count < cap; i += 8)
            {
                long p = BitConverter.ToInt64(head, i);
                if (p == self || p < 0x10000 || p > 0x7FFFFFFFFFFFL || (p & 7) != 0) continue;
                bool dup = false;
                for (int k = 0; k < list.Count; k++) if (list[k] == p) dup = true;
                if (!dup) list.Add(p);
            }
        }

        static bool Overlap(int a, int aLen, int b, int bLen) => a < b + bLen && b < a + aLen;

        static bool ReadBytes(long address, byte[] buf) => ReadBytes(address, buf, buf.Length);

        static bool ReadBytes(long address, byte[] buf, int count)
        {
            if (buf == null || count <= 0 || count > buf.Length || address < 0x10000) return false;
            int got;
            return ReadProcessMemory(GetCurrentProcess(), new IntPtr(address), buf, count, out got) && got == count;
        }

        static unsafe void Delete(ref int blip)
        {
            if (blip == 0) return;
            int b = blip;
            blip = 0;
            // This handle was just returned by BLIP_ADD. A guessed handle is not checked: that closed the game.
            if (MAP.DOES_BLIP_EXIST(b)) MAP.REMOVE_BLIP(&b);
        }

        static bool _gpsLogged;

        // The yellow line on her map is the game's GPS route. Its far end is the
        // objective. Blip memory never classified that pin (Carmody Dell, the horse),
        // and this does not guess a blip handle.
        static Vector3 _cachedEnd, _cachedFrom;
        static int _cachedAt;

        public static bool GpsEnd(Vector3 from, out Vector3 end)
        {
            end = default;
            try
            {
                if (_cachedAt != 0 && unchecked(Environment.TickCount - _cachedAt) < 4000 && Flat(from, _cachedFrom) < 40f)
                {
                    end = _cachedEnd;
                    return true;
                }
                if (!PATHFIND.GET_GPS_BLIP_ROUTE_FOUND()) return false;
                if (!Closest(from.X, from.Y, from.Z, out var origin)) return false;
                var blocked = new List<Vector3> { origin };
                var first = new List<Vector3>();
                Collect(origin, 75f, blocked, first);
                if (first.Count == 0) Collect(origin, 160f, blocked, first);
                Vector3 best = origin;
                float bestD = Flat(from, origin);
                int n = first.Count > 2 ? 2 : first.Count;
                for (int i = 0; i < n; i++)
                {
                    var reached = Walk(origin, first[i]);
                    float d = Flat(from, reached);
                    if (d > bestD) { bestD = d; best = reached; }
                }
                if (bestD < 8f) return false;
                if (!MissionBlips.Usable(new Vec3(best.X, best.Y, best.Z))) return false;
                _cachedEnd = best;
                _cachedFrom = from;
                _cachedAt = Environment.TickCount;
                end = best;
                return true;
            }
            catch (Exception e)
            {
                if (!_gpsLogged) { _gpsLogged = true; CoopScript.Log("yellow line: " + e.Message); }
                return false;
            }
        }

        static Vector3 Walk(Vector3 origin, Vector3 first)
        {
            var recent = new List<Vector3>(24) { origin, first };
            var cur = first;
            for (int step = 0; step < 90; step++)
            {
                Vector3 next;
                if (!Step(cur, 75f, recent, out next) && !Step(cur, 160f, recent, out next)) break;
                cur = next;
                recent.Add(cur);
                if (recent.Count > 24) recent.RemoveAt(0);
            }
            return cur;
        }

        static void Collect(Vector3 cur, float reach, List<Vector3> recent, List<Vector3> into)
        {
            for (int a = 0; a < 16 && into.Count < 2; a++)
            {
                double ang = a * (Math.PI * 2.0 / 16.0);
                float px = cur.X + (float)Math.Cos(ang) * reach;
                float py = cur.Y + (float)Math.Sin(ang) * reach;
                if (!Closest(px, py, cur.Z, out var snap)) continue;
                if (!Forward(cur, reach, recent, px, py, snap)) continue;
                bool dup = false;
                for (int i = 0; i < into.Count; i++)
                    if (Flat(into[i], snap) < 18f) dup = true;
                if (!dup) into.Add(snap);
            }
        }

        static unsafe bool Closest(float x, float y, float z, out Vector3 at)
        {
            at = default;
            Vector3 o;
            if (!MAP._FIND_CLOSEST_GPS_POSITION(x, y, z, &o)) return false;
            if (float.IsNaN(o.X) || float.IsNaN(o.Y) || float.IsInfinity(o.X) || float.IsInfinity(o.Y)) return false;
            at = o;
            return true;
        }

        // One step along the route. A probe off the road snaps back to it; a probe
        // past the end snaps back to the end and does not count as progress.
        static bool Step(Vector3 cur, float reach, List<Vector3> recent, out Vector3 next)
        {
            next = cur;
            float best = 0f;
            bool any = false;
            for (int a = 0; a < 16; a++)
            {
                double ang = a * (Math.PI * 2.0 / 16.0);
                float px = cur.X + (float)Math.Cos(ang) * reach;
                float py = cur.Y + (float)Math.Sin(ang) * reach;
                if (!Closest(px, py, cur.Z, out var snap)) continue;
                if (!Forward(cur, reach, recent, px, py, snap)) continue;
                float moved = Flat(cur, snap);
                if (any && moved <= best) continue;
                best = moved;
                next = snap;
                any = true;
            }
            return any;
        }

        static bool Forward(Vector3 cur, float reach, List<Vector3> recent, float px, float py, Vector3 snap)
        {
            float moved = Flat(cur, snap);
            if (moved < reach * 0.25f) return false;
            if (Flat(new Vector3(px, py, snap.Z), snap) > reach * 2.5f) return false;
            for (int r = 0; r < recent.Count; r++)
                if (Flat(recent[r], snap) < 18f) return false;
            return true;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        static ulong[] _stack;
        static bool _scriptLogged;

        // The mission script keeps the handle of the pin it put on the map.
        // Reading that handle is how a "go to" objective becomes a coordinate
        // when the marker array did not classify the pin. A handle is only
        // asked for its position after its own bytes are an objective blip.
        public static List<Objective> ScriptPins(string script, Vec3 near, float radius)
        {
            var seen = new List<MissionBlips.Seen>();
            try
            {
                if (!ScriptMemory.Check(ScriptMemory.GameDir())) return new List<Objective>();
                int budget = 1500;
                if (!string.IsNullOrEmpty(script)) CollectScript(MISC.GET_HASH_KEY(script), seen, ref budget);
                if (seen.Count == 0)
                {
                    int extra = 400;
                    CollectOtherScripts(script, seen, ref extra);
                }
            }
            catch (Exception e)
            {
                if (!_scriptLogged) { _scriptLogged = true; CoopScript.Log("yellow line: " + e.Message); }
            }
            return MissionBlips.Choose(seen, near, radius, true);
        }

        static HashSet<uint> _missionHashes;

        static bool MissionScript(uint hash)
        {
            if (hash == 0) return false;
            if (_missionHashes == null)
            {
                _missionHashes = new HashSet<uint>();
                foreach (var n in MissionMap.Scripts())
                {
                    uint h = MISC.GET_HASH_KEY(n);
                    if (h != 0) _missionHashes.Add(h);
                }
            }
            return _missionHashes.Contains(hash);
        }

        // Another mission script that is actually running. Not an ambient script:
        // those also keep yellow icons, and one of them is not the objective.
        static void CollectOtherScripts(string skip, List<MissionBlips.Seen> seen, ref int budget)
        {
            var ids = new uint[128];
            var hashes = new uint[128];
            int n = ScriptMemory.Threads(ids, hashes);
            if (n <= 0) return;
            uint skipHash = string.IsNullOrEmpty(skip) ? 0 : MISC.GET_HASH_KEY(skip);
            if (n > ids.Length) n = ids.Length;
            int scanned = 0;
            for (int i = 0; i < n && seen.Count == 0 && budget > 0 && scanned < 6; i++)
            {
                if (hashes[i] == 0 || hashes[i] == skipHash || !MissionScript(hashes[i])) continue;
                scanned++;
                CollectScript(hashes[i], seen, ref budget);
            }
        }

        static void CollectScript(uint hash, List<MissionBlips.Seen> seen, ref int budget)
        {
            if (hash == 0 || budget <= 0 || seen.Count >= 4) return;
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) return;
            int count = sp > 0 && sp <= size ? sp : size;
            if (count > 8192) count = 8192;
            if (count <= 0) return;
            if (_stack == null || _stack.Length < count) _stack = new ulong[count];
            for (int at = 0; at < count; at += 2048)
                if (ScriptMemory.Read(hash, at, _stack, at, Math.Min(2048, count - at)) <= 0) return;
            for (int i = 0; i < count && seen.Count < 4 && budget > 0; i++)
            {
                ulong v = _stack[i];
                if ((v >> 32) != 0) continue;
                int handle = (int)(uint)v;
                if (handle < 256) continue;
                int slot = (int)((uint)handle >> 8);
                if (slot <= 0 || slot > 8192) continue;
                budget--;
                if (!BlipIsYellow(handle)) continue;
                Vector3 c;
                try { c = MAP.GET_BLIP_COORDS(handle); }
                catch (Exception) { continue; }
                var pos = new Vec3(c.X, c.Y, c.Z);
                if (!MissionBlips.Usable(pos)) continue;
                seen.Add(new MissionBlips.Seen { Handle = handle, Position = pos, Route = true });
            }
        }

        static void Fail(string why)
        {
            Delete(ref _waitA);
            Delete(ref _waitB);
            _failed = true;
            _failAt = Environment.TickCount;
            if (_failLogged) return;
            _failLogged = true;
            CoopScript.Log("yellow mission blips: " + why + ", so they are not shared");
        }
    }
}
