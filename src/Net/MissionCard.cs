// The gold card at the top of the screen. A story mission keeps its last sentence
// when a read comes back empty. A smaller job (collect a debt, any rcm_ script)
// shows the sentence the host's screen is showing, and an empty read takes it down.
using System;

namespace RDR2Coop.Net
{
    public static class MissionCard
    {
        public static bool SideScript(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith("rcm_", StringComparison.OrdinalIgnoreCase);
        }

        public static string Title(string script)
        {
            if (string.IsNullOrEmpty(script)) return "STORY";
            if (script.Equals("saloon1", StringComparison.OrdinalIgnoreCase)) return "A QUIET TIME";
            if (script.StartsWith("rcm_down", StringComparison.OrdinalIgnoreCase)) return "MONEY LENDING";
            if (script.StartsWith("rcm_", StringComparison.OrdinalIgnoreCase))
            {
                string rest = script.Substring(4);
                int end = rest.Length;
                while (end > 0 && char.IsDigit(rest[end - 1])) end--;
                rest = rest.Substring(0, end).Trim('_').Replace('_', ' ');
                return rest.Length == 0 ? "SIDE MISSION" : rest.ToUpperInvariant();
            }
            return script.ToUpperInvariant();
        }

        public static string Line(bool story, string hud, string held)
        {
            if (!string.IsNullOrEmpty(hud)) return hud;
            return story ? (held ?? "") : "";
        }

        // Story scenes joined late were rebuilt and closed the guest. A debt scene
        // is still worth starting while the host is in it.
        public static bool Join(string label, float begun)
        {
            if (begun <= 12f) return true;
            if (begun > 80f || string.IsNullOrEmpty(label)) return false;
            string s = label.ToLowerInvariant();
            return s.Contains("down") || s.Contains("debt") || s.Contains("lend");
        }

        // The guest's list finished. Stay while the host is still ahead and the
        // notice is fresh, so the beating and the choice after it still arrive.
        public static bool Stay(float hostTime, float ourTime, bool noticeFresh) =>
            noticeFresh && hostTime > ourTime + 1.5f;
    }
}
