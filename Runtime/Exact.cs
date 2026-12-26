using System;
using V = System.Numerics.Vector3;

namespace Mindsea
{
    /// <summary>
    /// Vector arithmetic that gives the same bits on every machine. The methods of Vector3 do not: Unity's Mono keeps
    /// the middle of a sum in double precision, .NET rounds after every step. Each cast below is one such rounding.
    /// In this assembly every float operation has to be rounded like this. Tests~/Rounding.cs checks it.
    /// </summary>
    public static class Exact
    {
        public static float Dot(V a, V b) { return (float)((float)((float)(a.X * b.X) + (float)(a.Y * b.Y)) + (float)(a.Z * b.Z)); }
        public static float LengthSquared(V v) { return Dot(v, v); }
        public static float Length(V v) { return (float)Math.Sqrt(Dot(v, v)); }
        /// <summary>Mono subtracts from zero instead, which loses the sign of a zero.</summary>
        public static V Negate(V v) { return new V(-v.X, -v.Y, -v.Z); }
        public static V Normalize(V v) { return v / Length(v); }

        public static V Cross(V a, V b)
        {
            return new V(
                (float)((float)(a.Y * b.Z) - (float)(a.Z * b.Y)),
                (float)((float)(a.Z * b.X) - (float)(a.X * b.Z)),
                (float)((float)(a.X * b.Y) - (float)(a.Y * b.X)));
        }

        /// <summary>The sine by its series. Every system brings its own Math.Sin, and their last bits differ.</summary>
        public static float Sin(double angle)
        {
            angle -= Math.Floor(angle / (2 * Math.PI) + .5) * (2 * Math.PI);
            double term = angle, sum = angle;
            for (int n = 2; n < 40; n += 2)
            {
                term = -term * angle * angle / (n * (n + 1));
                sum += term;
            }
            return (float)sum;
        }
    }
}
