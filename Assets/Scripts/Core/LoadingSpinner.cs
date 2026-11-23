using UnityEngine;

namespace Platuva.Core
{
    // Simple spinner drawn with OnGUI, no art needed: a ring of fading dots that spins, tucked in a corner
    // so it never sits over where the title menu's own artwork fades in.
    // Used by Bootstrap while it reads the Addressables catalog and loads the first scene,
    // before any themed UI (GreekHud, LobbyHud, the title menu) can be on screen.
    public class LoadingSpinner : MonoBehaviour
    {
        const int Dots = 10;
        const float DotSize = 8f;
        const float Radius = 22f;
        const float Margin = 28f;
        const float TurnsPerSecond = 1.1f;

        void OnGUI()
        {
            var center = new Vector2(Screen.width - Margin - Radius, Screen.height - Margin - Radius);
            float head = Time.unscaledTime * TurnsPerSecond * 360f;

            for (int i = 0; i < Dots; i++)
            {
                float angle = (head - i * 360f / Dots) * Mathf.Deg2Rad;
                var pos = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Radius;
                float alpha = 1f - i / (float)Dots;
                GUI.color = new Color(1f, 1f, 1f, alpha * alpha);
                GUI.DrawTexture(new Rect(pos.x - DotSize * 0.5f, pos.y - DotSize * 0.5f, DotSize, DotSize), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }
    }
}
