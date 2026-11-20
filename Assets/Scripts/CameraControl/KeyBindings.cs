using System.Runtime.InteropServices;
using UnityEngine;

namespace Platuva.CameraControl
{
    // Camera keys, chosen in the main menu:
    //   Letters (default): W A S D move, Q / E turn the view
    //   Layout: the physical positions of those keys, so
    //           AZERTY gives Z Q S D and A / E
    // Layout mode needs Windows, other cases fall back to the letters
    public static class KeyBindings
    {
        // Scan codes of the physical keys
        const uint ScanQ = 0x10, ScanW = 0x11, ScanE = 0x12, ScanA = 0x1E, ScanS = 0x1F, ScanD = 0x20;
        // The layout can change while playing
        const float RefreshEvery = 1f;

        const string PrefKey = "Platuva.KeysFollowLayout";

        static float checkedAt = -10f;
        static int followLayout = -1;
        static KeyCode forward = KeyCode.W, left = KeyCode.A, back = KeyCode.S, right = KeyCode.D;
        static KeyCode turnLeft = KeyCode.Q, turnRight = KeyCode.E;

        // True follows the physical positions, false uses the letters
        public static bool FollowLayout
        {
            get
            {
                if (followLayout < 0) followLayout = PlayerPrefs.GetInt(PrefKey, 0);
                return followLayout == 1;
            }
            set
            {
                followLayout = value ? 1 : 0;
                PlayerPrefs.SetInt(PrefKey, followLayout);
                checkedAt = -10f;
            }
        }

        public static KeyCode Forward { get { Refresh(); return forward; } }
        public static KeyCode Left { get { Refresh(); return left; } }
        public static KeyCode Back { get { Refresh(); return back; } }
        public static KeyCode Right { get { Refresh(); return right; } }
        public static KeyCode TurnLeft { get { Refresh(); return turnLeft; } }
        public static KeyCode TurnRight { get { Refresh(); return turnRight; } }

        // For the on screen help
        public static string MoveLabel => Label(Forward) + Label(Left) + Label(Back) + Label(Right);
        public static string TurnLabel => Label(TurnLeft) + " / " + Label(TurnRight);

        static string Label(KeyCode key) => key.ToString().ToUpperInvariant();

        static void Refresh()
        {
            if (Time.realtimeSinceStartup - checkedAt < RefreshEvery) return;
            checkedAt = Time.realtimeSinceStartup;

            if (!FollowLayout)
            {
                forward = KeyCode.W;
                left = KeyCode.A;
                back = KeyCode.S;
                right = KeyCode.D;
                turnLeft = KeyCode.Q;
                turnRight = KeyCode.E;
                return;
            }

            forward = At(ScanW, KeyCode.W);
            left = At(ScanA, KeyCode.A);
            back = At(ScanS, KeyCode.S);
            right = At(ScanD, KeyCode.D);
            turnLeft = At(ScanQ, KeyCode.Q);
            turnRight = At(ScanE, KeyCode.E);
        }

        // The letter the layout puts on that key
        static KeyCode At(uint scanCode, KeyCode fallback)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            const uint ScanToVirtualKey = 1;
            uint virtualKey = MapVirtualKey(scanCode, ScanToVirtualKey);
            // Virtual keys are capitals, KeyCode letters are lower case
            if (virtualKey >= 0x41 && virtualKey <= 0x5A) return (KeyCode)(virtualKey + 32);
#endif
            return fallback;
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("user32.dll")]
        static extern uint MapVirtualKey(uint code, uint mapType);
#endif
    }
}
