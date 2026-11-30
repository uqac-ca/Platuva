using System.Collections.Generic;
using Platuva.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Accessibility: "Grand" text size. Every uGUI text of the menus and the HUD may grow by Scale,
    // through best fit: a text only grows as far as its frame allows and never gets smaller than before.
    // Normal puts back the sizes the texts had. Runs in every scene
    public class TextSizer : MonoBehaviour
    {
        const float Scale = 1.25f;
        const float ScanEvery = 0.4f;

        struct Original
        {
            public bool Skipped;
            public bool BestFit;
            public int Min, Max;
            public VerticalWrapMode Vertical;
        }

        static TextSizer instance;
        readonly Dictionary<Text, Original> originals = new Dictionary<Text, Original>();
        readonly List<Text> dead = new List<Text>();
        float scannedAt = -10f;
        bool applied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance) return;
            var go = new GameObject("TextSizer");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<TextSizer>();
            GameSettings.Changed += instance.Refresh;
        }

        void OnDestroy()
        {
            GameSettings.Changed -= Refresh;
            if (instance == this) instance = null;
        }

        void Refresh() => scannedAt = -10f;

        void Update()
        {
            if (Time.unscaledTime - scannedAt < ScanEvery) return;
            scannedAt = Time.unscaledTime;
            bool large = GameSettings.LargeText;
            if (!large && !applied) return;
            applied = large;

            dead.Clear();
            foreach (var text in originals.Keys)
                if (!text) dead.Add(text);
            foreach (var text in dead) originals.Remove(text);

            if (large)
            {
                foreach (var text in FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (!originals.ContainsKey(text)) Grow(text);
            }
            else
            {
                foreach (var pair in originals) Restore(pair.Key, pair.Value);
                originals.Clear();
            }
        }

        void Grow(Text text)
        {
            var original = new Original
            {
                BestFit = text.resizeTextForBestFit, Min = text.resizeTextMinSize, Max = text.resizeTextMaxSize,
                Vertical = text.verticalOverflow,
            };
            // Best fit only measures a wrapped text against its frame: single line labels that overflow on purpose,
            // and texts already taller than their frame, keep their size
            var rect = text.rectTransform.rect;
            if (text.horizontalOverflow != HorizontalWrapMode.Wrap || rect.height < 1f ||
                (!original.BestFit && text.preferredHeight > rect.height + 1f))
            {
                original.Skipped = true;
                originals[text] = original;
                return;
            }
            originals[text] = original;
            int max = original.BestFit ? original.Max : text.fontSize;
            int min = original.BestFit ? original.Min : Mathf.Max(8, Mathf.RoundToInt(text.fontSize * 0.85f));
            text.resizeTextMaxSize = Mathf.RoundToInt(max * Scale);
            text.resizeTextMinSize = min;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
        }

        static void Restore(Text text, Original original)
        {
            if (!text || original.Skipped) return;
            text.verticalOverflow = original.Vertical;
            text.resizeTextForBestFit = original.BestFit;
            text.resizeTextMinSize = original.Min;
            text.resizeTextMaxSize = original.Max;
        }
    }
}
