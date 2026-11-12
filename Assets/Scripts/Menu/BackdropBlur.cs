using UnityEngine;

namespace Platuva.Menu
{
    // Blurs what its camera renders (the sea and sky), Amount 0 is sharp, 1 fully blurred
    [RequireComponent(typeof(Camera))]
    public class BackdropBlur : MonoBehaviour
    {
        [SerializeField] Shader shader;
        [Tooltip("Resolution divider of the blurred image, higher is softer and cheaper")]
        [SerializeField] int downsample = 4;
        [SerializeField] int iterations = 3;
        [SerializeField] float spread = 1.6f;

        Material material;

        [Range(0f, 1f)] public float Amount;

        public Shader Shader
        {
            get => shader;
            set => shader = value;
        }

        void OnDestroy()
        {
            if (material) Destroy(material);
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (Amount <= 0.001f || !shader || !shader.isSupported)
            {
                Graphics.Blit(source, destination);
                return;
            }
            if (!material) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

            int width = Mathf.Max(1, source.width / downsample);
            int height = Mathf.Max(1, source.height / downsample);
            var a = RenderTexture.GetTemporary(width, height, 0, source.format);
            var b = RenderTexture.GetTemporary(width, height, 0, source.format);
            a.filterMode = b.filterMode = FilterMode.Bilinear;

            Graphics.Blit(source, a);
            for (int i = 0; i < iterations; i++)
            {
                material.SetFloat("_Offset", 1f + i * spread);
                Graphics.Blit(a, b, material, 0);
                Graphics.Blit(b, a, material, 1);
            }

            // Fades in from the sharp image so the blur grows smoothly
            material.SetTexture("_BlurTex", a);
            material.SetFloat("_Amount", Amount);
            Graphics.Blit(source, destination, material, 2);

            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(b);
        }
    }
}
