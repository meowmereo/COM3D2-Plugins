using System;

namespace DcmPlay
{
    // Own maths: the converter also runs outside Unity. Conventions match Unity (q * v, column vectors).
    public struct V3
    {
        public double x, y, z;
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static V3 operator *(V3 a, double k) { return new V3(a.x * k, a.y * k, a.z * k); }
        public static double Dot(V3 a, V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        public static V3 Cross(V3 a, V3 b) { return new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
        public static V3 Lerp(V3 a, V3 b, double t) { return a + (b - a) * t; }
        public double Length { get { return Math.Sqrt(Dot(this, this)); } }
        public V3 Unit { get { double l = Length; return l < 1e-12 ? new V3(0, 0, 0) : this * (1 / l); } }
    }

    public struct Quat
    {
        public double x, y, z, w;
        public static readonly Quat Identity = new Quat(0, 0, 0, 1);
        public Quat(double x, double y, double z, double w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quat operator *(Quat a, Quat b)
        {
            return new Quat(a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                            a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
                            a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
                            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        }
        public static V3 operator *(Quat q, V3 v)
        {
            var u = new V3(q.x, q.y, q.z);
            V3 t = V3.Cross(u, v) * 2;
            return v + t * q.w + V3.Cross(u, t);
        }
        public Quat Inverse { get { return new Quat(-x, -y, -z, w); } }
        public Quat Unit
        {
            get
            {
                double l = Math.Sqrt(Dot(this, this));
                return l < 1e-12 ? Identity : new Quat(x / l, y / l, z / l, w / l);
            }
        }
        public static double Dot(Quat a, Quat b) { return a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w; }
        public static Quat AngleAxis(double rad, V3 axis)
        {
            double s = Math.Sin(rad / 2);
            return new Quat(axis.x * s, axis.y * s, axis.z * s, Math.Cos(rad / 2));
        }
        // Smallest rotation that turns a onto b
        public static Quat FromTo(V3 a, V3 b)
        {
            a = a.Unit;
            b = b.Unit;
            double d = V3.Dot(a, b);
            if (d < -0.999999)
            {
                V3 side = V3.Cross(a, Math.Abs(a.x) < 0.9 ? new V3(1, 0, 0) : new V3(0, 1, 0)).Unit;
                return AngleAxis(Math.PI, side);
            }
            V3 c = V3.Cross(a, b);
            return new Quat(c.x, c.y, c.z, 1 + d).Unit;
        }
        public static Quat Slerp(Quat a, Quat b, double t)
        {
            double d = Dot(a, b);
            if (d < 0)
            { b = new Quat(-b.x, -b.y, -b.z, -b.w); d = -d; }
            double u = 1 - t, v = t;
            if (d < 0.9995)
            {
                double o = Math.Acos(d), s = Math.Sin(o);
                u = Math.Sin(u * o) / s;
                v = Math.Sin(v * o) / s;
            }
            return new Quat(a.x * u + b.x * v, a.y * u + b.y * v, a.z * u + b.z * v, a.w * u + b.w * v).Unit;
        }
    }
}
