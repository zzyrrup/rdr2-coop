// The host's join address in large letters at the top of the screen (Erekle 0.9.0-beta.24).
// Shown once when the address is listed, and again when the status key is pressed. C copies it.
using System;
using System.Drawing;
using RDR2.Native;

namespace RDR2Coop.Mod
{
    static class InviteBanner
    {
        static string _address;
        static int _until = Environment.TickCount;

        public static bool Showing => _address != null && unchecked(Environment.TickCount - _until) < 0;

        public static void Show(string address, int ms)
        {
            if (string.IsNullOrEmpty(address)) return;
            _address = address;
            _until = unchecked(Environment.TickCount + ms);
        }

        public static void Tick(bool hidden)
        {
            if (!Showing) return;
            if (hidden || MissionProbe.InMissionScene || Cutscenes.Playing || HUD.IS_PAUSE_MENU_ACTIVE() || CAM.IS_SCREEN_FADED_OUT()) return;
            Ui.Text(_address, 400f, 36f, 0.55f, Color.FromArgb(255, 235, 225, 200));
            Ui.Text("C copies this for friends", 470f, 68f, 0.32f, Color.FromArgb(220, 200, 190, 160));
        }
    }
}
