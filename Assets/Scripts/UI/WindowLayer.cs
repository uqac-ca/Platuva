using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Canvas of the modal windows of the current scene (options, rules, confirmations), stacked:
    // Escape closes the window on top. The pause menu reads Count to keep the board locked under them.
    // In a game scene the pause menu owns the Escape key and asks this layer first (see PauseMenu)
    public class WindowLayer : MonoBehaviour
    {
        static WindowLayer instance;
        readonly List<GameObject> stack = new List<GameObject>();
        RectTransform canvas;

        public static int Count => instance ? instance.Prune() : 0;
        // The pause menu handles Escape itself in a game scene
        public static bool EscapeHandledElsewhere { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            EscapeHandledElsewhere = false;
        }

        static WindowLayer Get()
        {
            if (instance) return instance;
            var canvas = UiKit.Canvas("Windows", 450);
            instance = canvas.gameObject.AddComponent<WindowLayer>();
            instance.canvas = canvas;
            return instance;
        }

        // A new window root on the layer, with its veil; the window is closed with Close or Escape
        public static RectTransform Open(string name, float veil = 0.6f)
        {
            var layer = Get();
            var root = UiKit.Node(name, layer.canvas);
            UiKit.Stretch(root);
            UiKit.Veil(root, veil);
            layer.stack.Add(root.gameObject);
            return root;
        }

        public static void Close(GameObject window)
        {
            if (!instance || !window) return;
            instance.stack.Remove(window);
            Destroy(window);
        }

        public static bool CloseTop()
        {
            if (!instance || instance.Prune() == 0) return false;
            Close(instance.stack[instance.stack.Count - 1]);
            return true;
        }

        int Prune()
        {
            stack.RemoveAll(window => !window);
            return stack.Count;
        }

        void Update()
        {
            if (!EscapeHandledElsewhere && Input.GetKeyDown(KeyCode.Escape)) CloseTop();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        // Yes / no question; yes runs the action, both close the window
        public static void Confirm(string question, string yes, Action action)
        {
            UiAssets.WhenReady(() => BuildConfirm(question, yes, action), () => BuildConfirm(question, yes, action));
        }

        static void BuildConfirm(string question, string yes, Action action)
        {
            var root = Open("Confirm", 0.45f);
            var content = UiKit.Window(root, "Confirmation", 640f, 300f, out _);
            var text = UiKit.Label("Question", content, UiKit.Body, 24, UiKit.Ink, TextAnchor.MiddleCenter, question);
            UiKit.Size(text, -1f, 90f);
            UiKit.Fill(content);
            var row = UiKit.Row("Buttons", content, UiKit.ButtonHeight, 20f);
            UiKit.Button(row, "Annuler", -1f, () => Close(root.gameObject));
            UiKit.Button(row, yes, -1f, () =>
            {
                Close(root.gameObject);
                action?.Invoke();
            }, out var label);
            label.color = UiKit.Gold;
        }
    }
}
