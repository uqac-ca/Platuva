using System;
using UnityEngine;

namespace Platuva.Map
{
    // Axial coordinates, pointy top layout
    public readonly struct Hex : IEquatable<Hex>
    {
        const float Sqrt3 = 1.7320508f;

        // Consecutive directions are neighbors of each other
        public static readonly Hex[] Directions =
        {
            new Hex(1, 0), new Hex(1, -1), new Hex(0, -1),
            new Hex(-1, 0), new Hex(-1, 1), new Hex(0, 1)
        };

        public readonly int Q;
        public readonly int R;

        public Hex(int q, int r)
        {
            Q = q;
            R = r;
        }

        public int S => -Q - R;
        public int Length => (Mathf.Abs(Q) + Mathf.Abs(R) + Mathf.Abs(S)) / 2;

        public static Hex operator +(Hex a, Hex b) => new Hex(a.Q + b.Q, a.R + b.R);

        public Vector3 ToPosition(float size) => new Vector3(size * Sqrt3 * (Q + R * 0.5f), 0f, size * 1.5f * R);

        public static Hex FromPosition(Vector3 p, float size)
        {
            float q = (Sqrt3 / 3f * p.x - p.z / 3f) / size;
            float r = 2f / 3f * p.z / size;
            return Round(q, r);
        }

        static Hex Round(float q, float r)
        {
            float s = -q - r;
            int rq = Mathf.RoundToInt(q);
            int rr = Mathf.RoundToInt(r);
            int rs = Mathf.RoundToInt(s);
            float dq = Mathf.Abs(rq - q);
            float dr = Mathf.Abs(rr - r);
            float ds = Mathf.Abs(rs - s);

            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new Hex(rq, rr);
        }

        public bool Equals(Hex other) => Q == other.Q && R == other.R;
        public override bool Equals(object obj) => obj is Hex other && Equals(other);
        public override int GetHashCode() => (Q * 397) ^ R;
        public override string ToString() => $"({Q}, {R})";
    }
}
