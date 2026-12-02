// The enRage co-op patch (0.5.0, enRage 0.9.6) already names a ped: "Full name (rank N)",
// or just the name of someone you've met. It does not send the background title or the
// grudge. Those live on the same records the patch reads (NemesisRecord.Title,
// GrudgeSummary, and a met person's Title and StoryNote). This asks that running
// script for them, so a guest's name tag can draw the line the host already sees.
// A failure here only drops the second line. Names from the patch still go out.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace RDR2Coop.Mod
{
    static class EnrageDetail
    {
        static bool _broken, _logged;
        static int _taggedAt;
        static readonly HashSet<int> _tagged = new HashSet<int>();
        static FieldInfo _activePed, _world, _named;
        static PropertyInfo _activeRecord;

        public static bool Present => Instance() != null;

        // Story gang and anyone enRage already has a card for. The host sends these ahead of townsfolk,
        // so a crowded camp does not drop Dutch to make room for a horse.
        public static bool Tagged(int handle)
        {
            if (handle == 0 || _broken) return false;
            Refresh();
            return _tagged.Contains(handle);
        }

        // A partner's Arthur is not one of enRage's people. The card was drawing on the second player.
        public static void Forget(int handle)
        {
            if (handle == 0 || _broken) return;
            try
            {
                object mod = Instance();
                if (mod == null || !Bind(mod.GetType())) return;
                if (_world.GetValue(mod) is IDictionary world && world.Contains(handle)) world.Remove(handle);
                if (_named.GetValue(mod) is IDictionary named && named.Contains(handle)) named.Remove(handle);
                _tagged.Remove(handle);
            }
            catch (Exception e)
            {
                CoopScript.Log("enRage: could not clear a player tag (" + e.Message + ")");
            }
        }

        public static string Name(int handle)
        {
            if (_broken || handle == 0) return null;
            try
            {
                object row = RowOf(handle);
                if (row == null) return null;
                string full = Text(row, "FullName");
                string name = Text(row, "Name");
                string s = string.IsNullOrWhiteSpace(full) ? name : full;
                return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            }
            catch (Exception e)
            {
                _broken = true;
                CoopScript.Log("enRage: names unavailable (" + e.Message + ")");
                return null;
            }
        }

        public static string Tag(int handle)
        {
            if (_broken || handle == 0) return null;
            try
            {
                object mod = Instance();
                if (mod == null) return null;
                if (!Bind(mod.GetType())) return null;
                object row = Row(mod, handle);
                if (row == null) return null;
                // Camp and story people: the line under the name is the temper and the note
                // ("big and angry", "a vengeful widow"), which is what enRage draws for them.
                if (Field(row, "Story") is bool story && story)
                {
                    string temper = (Text(row, "StoryTemper") ?? "").Trim();
                    string note = (Text(row, "StoryNote") ?? "").Trim();
                    if (temper.Length > 0 || note.Length > 0) return temper + "|" + note;
                }
                string title = Text(row, "Title");
                string detail = Text(row, "GrudgeSummary");
                if (string.IsNullOrWhiteSpace(detail)) detail = Text(row, "StoryNote");
                if (string.IsNullOrWhiteSpace(detail)) detail = List(row, "Quirks");
                if (string.IsNullOrWhiteSpace(detail)) detail = List(row, "Skills");
                if (string.IsNullOrWhiteSpace(detail)) detail = Text(row, "Trade");
                title = (title ?? "").Trim();
                detail = (detail ?? "").Trim();
                if (detail == title) detail = "";
                if (title.Length == 0 && detail.Length == 0) return null;
                if (!_logged && title.Length > 0)
                {
                    _logged = true;
                    CoopScript.Log("enRage: trait line from the co-op patch's records (" + title + ")");
                }
                return title + "|" + detail;
            }
            catch (Exception e)
            {
                _broken = true;
                CoopScript.Log("enRage: trait line unavailable (" + e.Message + "); names from the patch still show");
                return null;
            }
        }

        static object Instance()
        {
#if !NET48
            var domain = RDR2DN.ScriptDomain.CurrentDomain;
            if (domain == null) return null;
            foreach (var s in domain.RunningScripts)
            {
                object inst = s.ScriptInstance;
                if (s.IsRunning && inst != null && inst.GetType().Name == "NemesisMod") return inst;
            }
#endif
            return null;
        }

        static bool Bind(Type type)
        {
            if (_world != null && _world.DeclaringType == type) return true;
            _activePed = type.GetField("_activeNemesisPed", BindingFlags.Instance | BindingFlags.NonPublic);
            _world = type.GetField("_worldNemeses", BindingFlags.Instance | BindingFlags.NonPublic);
            _named = type.GetField("_named", BindingFlags.Instance | BindingFlags.NonPublic);
            _activeRecord = type.GetProperty("ActiveRecord", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (_world == null || _named == null)
            {
                _broken = true;
                CoopScript.Log("enRage: this NemesisMod has no co-op name records; names still show, the trait line does not");
                return false;
            }
            return true;
        }

        // The same three places CoopNameOf looks: the nemesis who is after you, one already in the
        // world, then someone you've met.
        static object Row(object mod, int handle)
        {
            if (_activePed != null && _activeRecord != null)
            {
                int ped = HandleOf(_activePed.GetValue(mod));
                if (ped == handle)
                {
                    object active = _activeRecord.GetValue(mod, null);
                    if (active != null) return active;
                }
            }
            if (_world.GetValue(mod) is IDictionary world && world.Contains(handle)) return world[handle];
            if (_named.GetValue(mod) is IDictionary named && named.Contains(handle)) return named[handle];
            return null;
        }

        static object RowOf(int handle)
        {
            object mod = Instance();
            if (mod == null || !Bind(mod.GetType())) return null;
            return Row(mod, handle);
        }

        static void Refresh()
        {
            int now = Environment.TickCount;
            if (_taggedAt != 0 && now - _taggedAt < 500) return;
            _taggedAt = now;
            _tagged.Clear();
            try
            {
                object mod = Instance();
                if (mod == null || !Bind(mod.GetType())) return;
                if (_activePed != null)
                {
                    int ped = HandleOf(_activePed.GetValue(mod));
                    if (ped != 0) _tagged.Add(ped);
                }
                if (_world.GetValue(mod) is IDictionary world)
                    foreach (object key in world.Keys)
                        if (key is int h && h != 0) _tagged.Add(h);
                if (_named.GetValue(mod) is IDictionary named)
                    foreach (object key in named.Keys)
                    {
                        if (!(key is int h) || h == 0) continue;
                        object row = named[key];
                        if (row == null) continue;
                        string full = Text(row, "FullName");
                        string name = Text(row, "Name");
                        if (string.IsNullOrWhiteSpace(full) && string.IsNullOrWhiteSpace(name)) continue;
                        _tagged.Add(h);
                    }
            }
            catch (Exception e)
            {
                _broken = true;
                CoopScript.Log("enRage: name list unavailable (" + e.Message + ")");
            }
        }

        static int HandleOf(object ped)
        {
            if (ped == null) return 0;
            object h = ped.GetType().GetProperty("Handle")?.GetValue(ped, null);
            return h is int n ? n : 0;
        }

        static string Text(object row, string name)
        {
            var prop = row.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop != null) return prop.GetValue(row, null) as string;
            return Field(row, name) as string;
        }

        static object Field(object row, string name) =>
            row.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(row);

        static string List(object row, string name)
        {
            object value = row.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(row, null);
            if (!(value is IEnumerable list)) return null;
            var text = new StringBuilder();
            int n = 0;
            foreach (object item in list)
            {
                string s = item as string;
                if (string.IsNullOrWhiteSpace(s)) continue;
                if (n > 0) text.Append(", ");
                text.Append(s.Trim());
                if (++n == 2) break;
            }
            return n == 0 ? null : text.ToString();
        }
    }
}
