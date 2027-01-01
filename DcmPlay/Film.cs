using System;
using System.Collections.Generic;
using System.IO;

namespace DcmPlay
{
    // The camera of an MMD motion file
    public sealed class Film
    {
        sealed class Key
        {
            public int Frame;
            public double Away, Angle;
            public V3 At, Turn;     // game axes; Turn in degrees
            public byte[] Curve;    // x1,x2,y1,y2 for X, Y, Z, turn, distance and angle: how this key is reached
        }

        const double Metre = 12.5;   // MMD units
        readonly List<Key> keys = new List<Key>();

        public Film(byte[] data)
        {
            using (BinaryReader r = Vmd.Open(data))
            {
                Vmd.Skip(r, 111);
                Vmd.Skip(r, 23);
                for (uint n = Vmd.Left(r) < 4 ? 0 : r.ReadUInt32(); n > 0 && Vmd.Left(r) >= 61; n--)
                {
                    var k = new Key { Frame = (int)r.ReadUInt32(), Away = -r.ReadSingle() / Metre };
                    // MMD models look at -Z, maids at +Z: everything is turned by half a turn
                    k.At = new V3(-r.ReadSingle() / Metre, r.ReadSingle() / Metre, -r.ReadSingle() / Metre);
                    k.Turn = new V3(-r.ReadSingle() * 180 / Math.PI, 180 - r.ReadSingle() * 180 / Math.PI, -r.ReadSingle() * 180 / Math.PI);
                    k.Curve = r.ReadBytes(24);
                    k.Angle = r.ReadUInt32();
                    r.ReadByte();
                    keys.Add(k);
                }
            }
            if (keys.Count == 0)
                throw new InvalidDataException("there is no camera in this file");
            keys.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        }

        public int LastFrame { get { return keys[keys.Count - 1].Frame; } }

        public void At(double frame, out V3 position, out V3 turn, out double angle)
        {
            int at = 0;
            for (int end = keys.Count; at + 1 < end;)   // last key at or before the frame
            {
                int mid = (at + end) / 2;
                if (keys[mid].Frame <= frame)
                    at = mid;
                else
                    end = mid;
            }
            Key a = keys[at], b = at + 1 < keys.Count ? keys[at + 1] : a;
            double u = 0;
            // Keys on neighbouring frames are a cut. Between them there is no picture in MMD, so none is made up here.
            if (frame > a.Frame && b.Frame - a.Frame > 1)
                u = (frame - a.Frame) / (b.Frame - a.Frame);
            V3 way = b.At - a.At, to = a.At + new V3(way.x * Ease(b, 0, u), way.y * Ease(b, 1, u), way.z * Ease(b, 2, u));
            turn = V3.Lerp(a.Turn, b.Turn, Ease(b, 3, u));   // MMD turns by angles, also more than a full turn
            double away = a.Away + (b.Away - a.Away) * Ease(b, 4, u);
            angle = a.Angle + (b.Angle - a.Angle) * Ease(b, 5, u);
            double x = turn.x * Math.PI / 180, y = turn.y * Math.PI / 180;
            position = to - new V3(Math.Cos(x) * Math.Sin(y), -Math.Sin(x), Math.Cos(x) * Math.Cos(y)) * away;
        }

        static double Ease(Key k, int i, double u)
        {
            i *= 4;
            return u <= 0 ? 0 : Vmd.Ease(k.Curve[i] / 127.0, k.Curve[i + 2] / 127.0, k.Curve[i + 1] / 127.0, k.Curve[i + 3] / 127.0, u);
        }
    }
}
