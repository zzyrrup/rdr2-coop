// A truce between the two players (a session-menu row, never a reaction to a shot).
// It lasts 60 seconds, it ends when a story mission starts, and it never stops an NPC.
using System;

namespace RDR2Coop.Mod
{
    static class PlayerTruce
    {
        public const int ParleyMs = 60000;
        public static bool FriendlyFire = true;   // free roam only; a story mission forces it off
        static int _until;

        public static bool HoldFire => _until != 0 && unchecked(Environment.TickCount - _until) < 0;

        // Players may hurt each other only in free roam, with the row left on, and outside a parley.
        public static bool AllowHit => FriendlyFire && !HoldFire && !MissionProbe.StoryMission;

        public static void Start() => StartFor(ParleyMs);

        // A white flag holds longer than a parley. A story mission still clears it.
        public static void StartFor(int ms)
        {
            if (ms < 1000) ms = ParleyMs;
            _until = Environment.TickCount + ms;
        }

        // A lowered white flag. The truce ends now.
        public static void Stop() { _until = 0; }

        public static void ClearIfStory() { if (MissionProbe.StoryMission) _until = 0; }

        public static string FireLabel => FriendlyFire ? "Friendly fire: on in free roam" : "Friendly fire: off";

        public static string ParleyLabel => HoldFire ? "Parley: holding fire" : "Parley (60s truce)";
    }
}
