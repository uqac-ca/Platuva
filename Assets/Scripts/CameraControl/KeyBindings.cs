using System.Runtime.InteropServices;
using UnityEngine;

namespace Platuva.CameraControl
{
    // Camera keys, chosen in the options:
    //   Layout (on): the keys at the places of W A S D and Q / E, so an AZERTY keyboard plays with Z Q S D and A / E
    //   Letters (off): the keys that type W A S D and Q / E, wherever the layout puts them
    // Unity's KeyCode letters name a physical key, the one at that letter's place on a QWERTY keyboard
    // (KeyCode.W is the key marked Z on AZERTY). So layout mode reads the plain KeyCodes, and the letter
    // shown to the player is the one the layout writes on that key. Letters mode finds the key that types the letter.
    // Reading the layout needs Windows, elsewhere both modes use the plain KeyCodes and letters
    public static class KeyBindings
    {
        // The layout can change while playing
        const float RefreshEvery = 1f;

        const string PrefKey = "Platuva.KeysFollowLayout";

        // Scan code of each letter key at its QWERTY place, the place Unity's KeyCode names
        static readonly (uint scan, KeyCode key)[] Places =
        {
            (0x10, KeyCode.Q), (0x11, KeyCode.W), (0x12, KeyCode.E), (0x13, KeyCode.R), (0x14, KeyCode.T),
            (0x15, KeyCode.Y), (0x16, KeyCode.U), (0x17, KeyCode.I), (0x18, KeyCode.O), (0x19, KeyCode.P),
            (0x1E, KeyCode.A), (0x1F, KeyCode.S), (0x20, KeyCode.D), (0x21, KeyCode.F), (0x22, KeyCode.G),
            (0x23, KeyCode.H), (0x24, KeyCode.J), (0x25, KeyCode.K), (0x26, KeyCode.L), (0x27, KeyCode.Semicolon),
            (0x2C, KeyCode.Z), (0x2D, KeyCode.X), (0x2E, KeyCode.C), (0x2F, KeyCode.V), (0x30, KeyCode.B),
            (0x31, KeyCode.N), (0x32, KeyCode.M),
        };

        static float checkedAt = -10f;
        static int followLayout = -1;
        static KeyCode forward = KeyCode.W, left = KeyCode.A, back = KeyCode.S, right = KeyCode.D;
        static KeyCode turnLeft = KeyCode.Q, turnRight = KeyCode.E;
        static string forwardLabel = "W", leftLabel = "A", backLabel = "S", rightLabel = "D";
        static string turnLeftLabel = "Q", turnRightLabel = "E";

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

        // For the on screen help: the letters written on the keys
        public static string MoveLabel { get { Refresh(); return forwardLabel + leftLabel + backLabel + rightLabel; } }
        public static string TurnLabel { get { Refresh(); return turnLeftLabel + " / " + turnRightLabel; } }

        static void Refresh()
        {
            if (Time.realtimeSinceStartup - checkedAt < RefreshEvery) return;
            checkedAt = Time.realtimeSinceStartup;

            if (FollowLayout)
            {
                // The keys at the W A S D / Q E places, named after what the layout writes on them
                forward = KeyCode.W;
                left = KeyCode.A;
                back = KeyCode.S;
                right = KeyCode.D;
                turnLeft = KeyCode.Q;
                turnRight = KeyCode.E;
                forwardLabel = LetterOn(KeyCode.W);
                leftLabel = LetterOn(KeyCode.A);
                backLabel = LetterOn(KeyCode.S);
                rightLabel = LetterOn(KeyCode.D);
                turnLeftLabel = LetterOn(KeyCode.Q);
                turnRightLabel = LetterOn(KeyCode.E);
            }
            else
            {
                // The keys that type W A S D / Q E
                forward = KeyTyping('W');
                left = KeyTyping('A');
                back = KeyTyping('S');
                right = KeyTyping('D');
                turnLeft = KeyTyping('Q');
                turnRight = KeyTyping('E');
                forwardLabel = "W";
                leftLabel = "A";
                backLabel = "S";
                rightLabel = "D";
                turnLeftLabel = "Q";
                turnRightLabel = "E";
            }
        }

        // The letter the layout writes on the key at that place, the KeyCode letter itself when unknown
        static string LetterOn(KeyCode key)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            const uint ScanToVirtualKey = 1;
            foreach (var place in Places)
            {
                if (place.key != key) continue;
                uint virtualKey = MapVirtualKey(place.scan, ScanToVirtualKey);
                if (virtualKey >= 0x41 && virtualKey <= 0x5A) return ((char)virtualKey).ToString();
                break;
            }
#endif
            return key.ToString().ToUpperInvariant();
        }

        // The key that types that capital letter with the current layout, the same KeyCode letter when unknown
        static KeyCode KeyTyping(char letter)
        {
            var fallback = (KeyCode)char.ToLowerInvariant(letter);
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            const uint VirtualKeyToScan = 0;
            uint scan = MapVirtualKey(letter, VirtualKeyToScan);
            foreach (var place in Places)
                if (place.scan == scan) return place.key;
#endif
            return fallback;
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("user32.dll")]
        static extern uint MapVirtualKey(uint code, uint mapType);
#endif
    }
}
