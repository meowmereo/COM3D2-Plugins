using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shared
{
    // Icons and rounded corners, drawn in code: no image files, sharp on any screen.
    static class Shapes
    {
        const float Pi = Mathf.PI;
        static readonly Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();

        // Distance to a line with round ends. Everything below is in a square from -1 to 1, y up.
        static float Line(Vector2 p, float ax, float ay, float bx, float by, float width)
        {
            Vector2 a = new Vector2(ax, ay), ab = new Vector2(bx, by) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return (p - a - ab * t).magnitude - width;
        }

        static float Dot(Vector2 p, float x, float y, float r) { return (p - new Vector2(x, y)).magnitude - r; }

        // Convex, corners clockwise
        static float Area(Vector2 p, float round, params float[] c)
        {
            float d = float.MinValue, near = float.MaxValue;
            for (int i = 0; i < c.Length; i += 2)
            {
                int j = (i + 2) % c.Length;
                var e = new Vector2(c[j] - c[i], c[j + 1] - c[i + 1]).normalized;
                d = Mathf.Max(d, (p.x - c[i]) * -e.y + (p.y - c[i + 1]) * e.x);
                near = Mathf.Min(near, Line(p, c[i], c[i + 1], c[j], c[j + 1], 0));
            }
            return (d > 0 ? near : d) - round;   // outside: the real distance, which makes the corners round
        }

        static float Min(params float[] d) { return Mathf.Min(d); }

        static float Heart(Vector2 p) { return Min(Dot(p, -0.36f, 0.24f, 0.4f), Dot(p, 0.36f, 0.24f, 0.4f), Area(p, 0, -0.68f, 0, 0, 0.3f, 0.68f, 0, 0, -0.72f)); }

        static float Distance(string icon, Vector2 p)
        {
            const float w = 0.085f;
            switch (icon)
            {
                case "play":
                    return Area(p, 0.1f, -0.42f, 0.55f, 0.55f, 0, -0.42f, -0.55f);
                case "pause":
                    return Min(Line(p, -0.3f, 0.45f, -0.3f, -0.45f, 0.15f), Line(p, 0.3f, 0.45f, 0.3f, -0.45f, 0.15f));
                case "stop":
                    return Area(p, 0.12f, -0.42f, 0.42f, 0.42f, 0.42f, 0.42f, -0.42f, -0.42f, -0.42f);
                case "next":
                    return Min(Area(p, 0.06f, -0.5f, 0.5f, 0.32f, 0, -0.5f, -0.5f), Line(p, 0.52f, 0.46f, 0.52f, -0.46f, 0.1f));
                case "previous":
                    return Distance("next", new Vector2(-p.x, p.y));
                case "close":
                    return Min(Line(p, -0.42f, -0.42f, 0.42f, 0.42f, w), Line(p, -0.42f, 0.42f, 0.42f, -0.42f, w));
                case "down":
                    return Min(Line(p, -0.5f, 0.22f, 0, -0.28f, w), Line(p, 0, -0.28f, 0.5f, 0.22f, w));
                case "right":
                    return Distance("down", new Vector2(p.y, -p.x));
                case "up":
                    return Distance("down", new Vector2(p.x, -p.y));
                case "search":
                    return Min(Mathf.Abs(Dot(p, -0.12f, 0.12f, 0.42f)) - w, Line(p, 0.2f, -0.2f, 0.58f, -0.58f, w));
                case "heart":
                    return Heart(p);
                case "heartline":
                    return Mathf.Max(Heart(p), -Heart(new Vector2(p.x, p.y + 0.02f) * 1.36f) / 1.36f);
                case "note":
                    return Min(Dot(p, -0.32f, -0.45f, 0.24f), Dot(p, 0.42f, -0.3f, 0.24f), Line(p, -0.14f, -0.42f, -0.14f, 0.45f, 0.07f), Line(p, 0.6f, -0.28f, 0.6f, 0.6f, 0.07f), Line(p, -0.14f, 0.45f, 0.6f, 0.6f, 0.13f));
                case "camera":
                    return Min(Area(p, 0.12f, -0.6f, 0.3f, 0.12f, 0.3f, 0.12f, -0.3f, -0.6f, -0.3f), Area(p, 0.05f, 0.32f, 0.02f, 0.68f, 0.3f, 0.68f, -0.3f, 0.32f, -0.02f));
                case "photo":
                    return Min(Mathf.Max(Area(p, 0.14f, -0.5f, 0.28f, 0.5f, 0.28f, 0.5f, -0.4f, -0.5f, -0.4f), -Dot(p, 0, -0.06f, 0.3f)), Dot(p, 0, -0.06f, 0.17f), Line(p, -0.16f, 0.46f, 0.16f, 0.46f, 0.09f));
                case "sliders":
                    float knobs = Min(Dot(p, 0.28f, 0.45f, 0.17f), Dot(p, -0.25f, 0, 0.17f), Dot(p, 0.1f, -0.45f, 0.17f));
                    return Min(knobs, Line(p, -0.6f, 0.45f, 0.6f, 0.45f, 0.06f), Line(p, -0.6f, 0, 0.6f, 0, 0.06f), Line(p, -0.6f, -0.45f, 0.6f, -0.45f, 0.06f));
                case "adjust":   // a clock hand and a frame: time and camera
                    return Min(Line(p, -0.6f, 0.3f, -0.6f, 0.6f, w), Line(p, -0.6f, 0.6f, -0.3f, 0.6f, w), Line(p, 0.6f, 0.3f, 0.6f, 0.6f, w), Line(p, 0.6f, 0.6f, 0.3f, 0.6f, w),
                        Line(p, -0.6f, -0.3f, -0.6f, -0.6f, w), Line(p, -0.6f, -0.6f, -0.3f, -0.6f, w), Line(p, 0.6f, -0.3f, 0.6f, -0.6f, w), Line(p, 0.6f, -0.6f, 0.3f, -0.6f, w),
                        Line(p, 0, 0, 0, 0.3f, w), Line(p, 0, 0, 0.22f, 0, w));
                case "dots":
                    return Min(Dot(p, 0, 0.5f, 0.13f), Dot(p, 0, 0, 0.13f), Dot(p, 0, -0.5f, 0.13f));
                case "sort":
                    return Min(Line(p, -0.62f, 0.42f, 0.62f, 0.42f, w), Line(p, -0.62f, 0, 0.24f, 0, w), Line(p, -0.62f, -0.42f, -0.14f, -0.42f, w));
                case "again":   // round and round, with a 1
                    return Min(Line(p, -0.6f, 0.02f, -0.6f, 0.4f, w), Line(p, -0.6f, 0.4f, 0.4f, 0.4f, w), Line(p, 0.6f, -0.02f, 0.6f, -0.4f, w), Line(p, 0.6f, -0.4f, -0.4f, -0.4f, w),
                        Area(p, 0.04f, 0.34f, 0.66f, 0.66f, 0.4f, 0.34f, 0.14f), Area(p, 0.04f, -0.34f, -0.66f, -0.66f, -0.4f, -0.34f, -0.14f), Line(p, 0.02f, 0.14f, 0.02f, -0.16f, w * 0.9f));
                case "queue":
                    return Min(Line(p, -0.6f, 0.45f, 0.6f, 0.45f, w), Line(p, -0.6f, 0.05f, 0.05f, 0.05f, w), Line(p, -0.6f, -0.35f, 0.05f, -0.35f, w), Area(p, 0.06f, 0.32f, 0.08f, 0.68f, -0.16f, 0.32f, -0.4f));
                case "shuffle":
                    float a = Min(Line(p, -0.62f, -0.36f, -0.3f, -0.36f, w), Line(p, -0.3f, -0.36f, 0.2f, 0.36f, w), Line(p, 0.2f, 0.36f, 0.6f, 0.36f, w), Line(p, 0.6f, 0.36f, 0.42f, 0.54f, w), Line(p, 0.6f, 0.36f, 0.42f, 0.18f, w));
                    p.y = -p.y;
                    float b = Min(Line(p, -0.62f, -0.36f, -0.3f, -0.36f, w), Line(p, -0.3f, -0.36f, 0.2f, 0.36f, w), Line(p, 0.2f, 0.36f, 0.6f, 0.36f, w), Line(p, 0.6f, 0.36f, 0.42f, 0.54f, w), Line(p, 0.6f, 0.36f, 0.42f, 0.18f, w));
                    return Mathf.Min(a, b);
                case "refresh":
                    float angle = Mathf.Atan2(p.y, p.x), ring = Mathf.Abs(p.magnitude - 0.5f) - w;
                    if (angle > 0.1f && angle < Pi / 3.2f)
                        ring = Mathf.Min(Dot(p, 0.5f * Mathf.Cos(0.1f), 0.5f * Mathf.Sin(0.1f), w), Dot(p, 0.5f * Mathf.Cos(Pi / 3.2f), 0.5f * Mathf.Sin(Pi / 3.2f), w));
                    return Min(ring, Area(p, 0.03f, 0.22f, 0.12f, 0.5f, 0.42f, 0.78f, 0.12f));
                case "undo":
                    return Min(Line(p, -0.5f, 0.2f, 0.2f, 0.2f, w), p.x >= 0.2f ? Mathf.Abs(Dot(p, 0.2f, -0.12f, 0.32f)) - w : 9, Line(p, 0.2f, -0.44f, -0.2f, -0.44f, w), Line(p, -0.52f, 0.2f, -0.26f, 0.46f, w), Line(p, -0.52f, 0.2f, -0.26f, -0.06f, w));
                case "redo":
                    return Distance("undo", new Vector2(-p.x, p.y));
                case "eye":
                    return Min(Mathf.Abs(Mathf.Max(Dot(p, 0, -0.4f, 0.8f), Dot(p, 0, 0.4f, 0.8f))) - 0.07f, Dot(p, 0, 0, 0.19f));
                case "person":
                    return Min(Dot(p, 0, 0.5f, 0.19f), Line(p, 0, 0.14f, 0, -0.12f, 0.13f), Line(p, 0, 0.14f, -0.42f, 0.4f, w), Line(p, 0, 0.14f, 0.42f, -0.06f, w), Line(p, 0, -0.14f, -0.24f, -0.64f, w), Line(p, 0, -0.14f, 0.28f, -0.62f, w));
                case "shirt":
                    return Min(Area(p, 0.05f, -0.26f, 0.44f, 0.26f, 0.44f, 0.26f, -0.52f, -0.26f, -0.52f), Line(p, -0.24f, 0.36f, -0.55f, 0.08f, 0.13f), Line(p, 0.24f, 0.36f, 0.55f, 0.08f, 0.13f));
                case "room":
                    return Min(Line(p, -0.62f, 0.05f, 0, 0.55f, w), Line(p, 0, 0.55f, 0.62f, 0.05f, w), Line(p, -0.42f, 0.1f, -0.42f, -0.5f, w), Line(p, 0.42f, 0.1f, 0.42f, -0.5f, w), Line(p, -0.42f, -0.5f, 0.42f, -0.5f, w));
                case "grid":
                    p = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y));
                    return Area(p, 0.05f, 0.16f, 0.48f, 0.48f, 0.48f, 0.48f, 0.16f, 0.16f, 0.16f);
                case "hide":
                    return Min(Mathf.Max(Distance("eye", p), -Line(p, -0.5f, -0.5f, 0.5f, 0.5f, 0.2f)), Line(p, -0.5f, -0.5f, 0.5f, 0.5f, 0.07f));
                case "half":
                    return Min(Mathf.Abs(p.magnitude - 0.55f) - 0.07f, Mathf.Max(p.magnitude - 0.55f, p.x));
                case "globe":
                    float side = new Vector2(p.x / 0.26f, p.y / 0.56f).magnitude;
                    return Min(Mathf.Abs(p.magnitude - 0.56f) - 0.07f, Mathf.Max(Mathf.Abs(side - 1) * 0.26f - 0.055f, p.magnitude - 0.56f), Line(p, -0.52f, 0, 0.52f, 0, 0.055f));
                case "folder":
                    return Min(Area(p, 0.08f, -0.52f, 0.2f, 0.52f, 0.2f, 0.52f, -0.42f, -0.52f, -0.42f), Area(p, 0.05f, -0.55f, 0.42f, -0.12f, 0.42f, 0.02f, 0.2f, -0.55f, 0.2f));
                case "sun":
                    float spoke = Mathf.Repeat(Mathf.Atan2(p.y, p.x) + Pi / 8, Pi / 4) - Pi / 8;
                    var ray = new Vector2(p.magnitude * Mathf.Cos(spoke), p.magnitude * Mathf.Sin(spoke));
                    return Min(Mathf.Abs(p.magnitude - 0.27f) - 0.07f, Line(ray, 0.5f, 0, 0.66f, 0, 0.07f));
                case "more":
                    return Min(Dot(p, -0.45f, 0, 0.11f), Dot(p, 0, 0, 0.11f), Dot(p, 0.45f, 0, 0.11f));
                case "left":
                    return Distance("down", new Vector2(-p.y, p.x));
                case "tick":
                    return Min(Line(p, -0.45f, 0, -0.12f, -0.34f, w), Line(p, -0.12f, -0.34f, 0.48f, 0.36f, w));
                case "pose":
                    return Min(Dot(p, 0.12f, 0.62f, 0.15f), Line(p, 0.08f, 0.32f, -0.08f, -0.12f, 0.1f), Line(p, 0.08f, 0.3f, 0.52f, 0.12f, 0.07f),
                        Line(p, 0.08f, 0.3f, -0.42f, 0.22f, 0.07f), Line(p, -0.08f, -0.12f, 0.3f, -0.36f, 0.08f), Line(p, 0.3f, -0.36f, 0.22f, -0.74f, 0.08f),
                        Line(p, -0.08f, -0.12f, -0.52f, -0.66f, 0.08f));
                case "minus":
                    return Line(p, -0.5f, 0, 0.5f, 0, w);
                case "plus":
                    return Min(Line(p, -0.5f, 0, 0.5f, 0, w), Line(p, 0, -0.5f, 0, 0.5f, w));
                case "less":
                    return Min(Line(p, -0.6f, 0, 0.6f, 0, 0.24f), 9);
                case "slots":
                    return Min(Dot(p, 0, 0.5f, 0.17f), Line(p, 0, 0.14f, 0, -0.55f, 0.13f), Dot(p, -0.55f, 0.4f, 0.13f), Dot(p, -0.55f, 0, 0.13f), Dot(p, -0.55f, -0.4f, 0.13f), Dot(p, 0.55f, 0.4f, 0.13f), Dot(p, 0.55f, 0, 0.13f), Dot(p, 0.55f, -0.4f, 0.13f));
                default:
                    throw new ArgumentException(icon);
            }
        }

        static Texture2D Draw(int size, Func<Vector2, Color> at, bool small = false)
        {
            var t = new Texture2D(size, size, TextureFormat.ARGB32, small) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = small ? FilterMode.Trilinear : FilterMode.Bilinear };
            var c = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    c[y * size + x] = at(new Vector2((x + 0.5f) / size * 2 - 1, (y + 0.5f) / size * 2 - 1));
            t.SetPixels(c);
            t.Apply();
            return t;
        }

        static float Cover(float distance, int size) { return Mathf.Clamp01(0.5f - distance * size / 2); }

        // Finer drawings than code can make, side by side in icons.png, which the plugin that uses them carries
        static readonly string[] sheet = { "hair", "face", "figure", "clothes", "bra", "necklace", "hanger", "stack" };
        static Color[] drawings;

        static Texture2D FromSheet(int at, int size)
        {
            int wide = size * sheet.Length;
            if (drawings == null)
            {
                var all = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                using (var r = new System.IO.BinaryReader(typeof(Shapes).Assembly.GetManifestResourceStream("icons.png")))
                    all.LoadImage(r.ReadBytes((int)r.BaseStream.Length));
                drawings = all.GetPixels();
                UnityEngine.Object.Destroy(all);
            }
            return Draw(size, p => drawings[(int)((p.y + 1) / 2 * size) * wide + at * size + (int)((p.x + 1) / 2 * size)], true);
        }

        public static Sprite Icon(string name)
        {
            Sprite s;
            if (made.TryGetValue(name, out s) && s != null)
                return s;
            const int size = 96;
            int at = Array.IndexOf(sheet, name);
            Texture2D t = at < 0 ? Draw(size, p => new Color(1, 1, 1, Cover(Distance(name, p), size)), true) : FromSheet(at, size);   // smooth when shown small
            return made[name] = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        // A box with this corner radius at any size. blur > 0: a soft shadow instead.
        public static Sprite Box(int radius, int blur = 0)
        {
            string key = "box " + radius + " " + blur;
            Sprite s;
            if (made.TryGetValue(key, out s) && s != null)
                return s;
            int edge = (radius + blur) * 2, size = edge * 2 + 2;   // two pixels per unit
            Texture2D t = Draw(size, p =>
            {
                float half = size / 2f, r = radius * 2, b = blur * 2;
                var q = new Vector2(Mathf.Abs(p.x) * half - (half - b - r), Mathf.Abs(p.y) * half - (half - b - r));
                float d = new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - r;
                float a = blur == 0 ? Mathf.Clamp01(0.5f - d) : Mathf.Pow(Mathf.Clamp01(1 - (d + b) / (2 * b)), 2);
                return new Color(1, 1, 1, a);
            });
            return made[key] = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 200, 0, SpriteMeshType.FullRect, Vector4.one * edge);
        }

        // For the game's gear menu
        public static byte[] GearIcon()
        {
            const int size = 32;
            Texture2D t = Draw(size, p =>
            {
                var q = new Vector2(Mathf.Max(Mathf.Abs(p.x) - 0.55f, 0), Mathf.Max(Mathf.Abs(p.y) - 0.55f, 0));
                Color back = Color.Lerp(new Color(0.82f, 0.29f, 0.62f), new Color(1, 0.52f, 0.62f), (p.y + 1) / 2);
                Color c = Color.Lerp(back, Color.white, Cover(Distance("note", p * 1.25f), size));
                c.a = Cover(q.magnitude - 0.38f, size);
                return c;
            });
            byte[] png = t.EncodeToPNG();
            UnityEngine.Object.Destroy(t);
            return png;
        }
    }
}
