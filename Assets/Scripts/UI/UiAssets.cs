using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.U2D;

namespace Platuva.UI
{
    // Art and fonts of the canvas HUDs (GreekHud, LobbyHud), shipped as Addressables:
    // one sprite atlas (all the HUD sprites, 9-slice borders come from the sprite import settings) and the fonts.
    // The group is a local one: bundles are built into the StreamingAssets folder with the player.
    // Everything is loaded once, then kept for the whole session. Set up by the editor tool Platuva > Build UI atlases.
    public static class UiAssets
    {
        // Atlases are addressed by their name: the sprites ask for them by name when they are used
        public const string HudAtlasAddress = "UIHud";
        public const string DisplayFontAddress = "UI/Font/MarcellusSC-Regular";
        public const string BodyFontAddress = "UI/Font/EBGaramond-Regular";
        public const string BodyBoldFontAddress = "UI/Font/EBGaramond-SemiBold";

        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        static readonly List<Action> waiting = new List<Action>();
        static readonly List<Action> waitingFailed = new List<Action>();
        static SpriteAtlas atlas;
        static bool loading, failed;
        static int pending;

        public static bool Ready { get; private set; }
        // The content could not be loaded (not built, missing bundle): the IMGUI panels stay
        public static bool Failed => failed;
        public static Font Display { get; private set; }
        public static Font Body { get; private set; }
        public static Font BodyBold { get; private set; }

        // Atlases kept out of the player (late binding) are asked for by name when a sprite of the scene needs one.
        // They are Addressables with their name as address (the menu atlas, used by the title menu scene)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterAtlasRequests()
        {
            SpriteAtlasManager.atlasRequested -= OnAtlasRequested;
            SpriteAtlasManager.atlasRequested += OnAtlasRequested;
        }

        static void OnAtlasRequested(string name, Action<SpriteAtlas> register)
        {
            var handle = Addressables.LoadAssetAsync<SpriteAtlas>(name);
            handle.Completed += done =>
            {
                if (done.Status == AsyncOperationStatus.Succeeded) register(done.Result);
                else Debug.LogError($"UiAssets: could not load the atlas {name}");
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            sprites.Clear();
            waiting.Clear();
            waitingFailed.Clear();
            atlas = null;
            loading = failed = Ready = false;
            pending = 0;
            Display = Body = BodyBold = null;
        }

        // Calls done now when everything is loaded, otherwise once the load ends (and starts it)
        // onFailed is called instead when the content cannot be loaded
        public static void WhenReady(Action done, Action onFailed = null)
        {
            if (Ready)
            {
                done();
                return;
            }
            if (failed)
            {
                onFailed?.Invoke();
                return;
            }
            waiting.Add(done);
            if (onFailed != null) waitingFailed.Add(onFailed);
            if (loading) return;

            loading = true;
            pending = 4;
            Request<SpriteAtlas>(HudAtlasAddress, asset => atlas = asset);
            Request<Font>(DisplayFontAddress, asset => Display = asset);
            Request<Font>(BodyFontAddress, asset => Body = asset);
            Request<Font>(BodyBoldFontAddress, asset => BodyBold = asset);
        }

        static void Request<T>(string address, Action<T> assign) where T : UnityEngine.Object
        {
            var handle = Addressables.LoadAssetAsync<T>(address);
            handle.Completed += done =>
            {
                if (done.Status == AsyncOperationStatus.Succeeded) assign(done.Result);
                else
                {
                    failed = true;
                    Debug.LogError($"UiAssets: could not load {address}, build the Addressables content (Window > Asset Management > Addressables > Groups)");
                }
                if (--pending > 0) return;

                loading = false;
                if (failed)
                {
                    var failures = waitingFailed.ToArray();
                    waiting.Clear();
                    waitingFailed.Clear();
                    foreach (var callback in failures) callback();
                    return;
                }
                Ready = true;
                waitingFailed.Clear();
                var callbacks = waiting.ToArray();
                waiting.Clear();
                foreach (var callback in callbacks) callback();
            };
        }

        // A sprite of the HUD atlas. GetSprite makes a new copy on every call, so each one is kept
        public static Sprite Sprite(string name)
        {
            if (sprites.TryGetValue(name, out var sprite)) return sprite;
            sprite = atlas ? atlas.GetSprite(name) : null;
            if (!sprite) Debug.LogWarning($"UiAssets: missing sprite {name}");
            sprites[name] = sprite;
            return sprite;
        }
    }
}
