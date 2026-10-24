using System;
using UnityEngine;

namespace Platuva.CameraControl
{
    // CSS style cubic-bezier easing, curve goes from (0,0) to (1,1)
    [Serializable]
    public struct CubicBezier
    {
        public Vector2 p1;
        public Vector2 p2;

        public CubicBezier(float x1, float y1, float x2, float y2)
        {
            p1 = new Vector2(x1, y1);
            p2 = new Vector2(x2, y2);
        }

        public float Evaluate(float x)
        {
            x = Mathf.Clamp01(x);

            // Newton iterations to find t where curve.x(t) = x
            float t = x;
            for (int i = 0; i < 8; i++)
            {
                float error = Sample(p1.x, p2.x, t) - x;
                if (Mathf.Abs(error) < 1e-5f) break;
                float slope = Slope(p1.x, p2.x, t);
                if (Mathf.Abs(slope) < 1e-6f) break;
                t = Mathf.Clamp01(t - error / slope);
            }
            return Sample(p1.y, p2.y, t);
        }

        static float Sample(float a, float b, float t)
        {
            float u = 1f - t;
            return 3f * u * u * t * a + 3f * u * t * t * b + t * t * t;
        }

        static float Slope(float a, float b, float t)
        {
            float u = 1f - t;
            return 3f * u * u * a + 6f * u * t * (b - a) + 3f * t * t * (1f - b);
        }
    }
}
