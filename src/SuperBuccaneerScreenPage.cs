// Sharp cockpit pages (1.3.5): text and lines drawn as meshes just over a screen's glass, so they stay crisp at any distance (the
// game's tac screen draws both lower windows into about 195 x 155 pixels each). Taken out of Telemetry on 2026-12-21, when the
// left screen and the navball became pages too. One page = one glass, laid out in millimetres from its top-left; letters are cells
// of our own glyph sheet (16 x 6, ASCII 32..126 and the degree sign), white on black.
//   Text / Write      a line of text, laid out again only when its words change
//   Quads             fixed boxes in one colour
//   Strokes           lines redrawn each frame (Begin / Add / End), no allocation
//   Level             the whole page's brightness (0..1): the boot flicker
//   BootTerminal      "screens that have nothing going on flicker slowly on while having terminal text load on them quickly"
//                     (pilot): black until the ignition, a slow uneven fade-in, its lines typed quickly, then the page
// Plain classes built at run time; nothing here is serialized.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    // The screens' green follows the player's HUD colour (pilot, 2026-12-21: "make it so the green color of the cockpit can change if the
    // user changes the HUD color"). Game 0.35: ThemeManager.Active.HudTheme's first text style, the main HUD text, which the settings'
    // "Primary" colour sets; pure green by default. Every green of ours turns by the same hue and scales in saturation and brightness, so
    // the default leaves them as drawn. Amber and red stay: they mean something.
    static class CockpitColour
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static float hue = 1f / 3f, saturation = 1f, brightness = 1f, next; static bool failed; static MethodInfo active; static PropertyInfo hudTheme; static FieldInfo styles, style, colour;
        internal static readonly List<ScreenPage> Pages = new List<ScreenPage>();
        internal static Color Of(Color c)
        {
            if (c.g <= c.r || c.g <= c.b) return c;
            Color.RGBToHSV(c, out float h, out float s, out float v); return Color.HSVToRGB(Mathf.Repeat(h + hue - 1f / 3f, 1f), Mathf.Clamp01(s * saturation), v * brightness);
        }
        internal static void Set(Color main)
        {
            Color.RGBToHSV(main, out float h, out float s, out float v); v = Mathf.Max(.4f, v);
            if (Mathf.Abs(h - hue) + Mathf.Abs(s - saturation) + Mathf.Abs(v - brightness) < .002f) return;
            hue = h; saturation = s; brightness = v; for (int i = 0; i < Pages.Count; i++) Pages[i].Repaint();
        }
        // once a second while a page is drawn
        internal static void Poll(Component aircraft)
        {
            if (failed || Time.unscaledTime < next && next - Time.unscaledTime < 2f || !aircraft) return; next = Time.unscaledTime + 1f;
            try
            {
                if (active == null) active = aircraft.GetType().Assembly.GetType("NuclearOption.UIStyleSystem.ThemeManager")?.GetProperty("Active", Any)?.GetGetMethod(true);
                var group = active?.Invoke(null, null); if (group == null) return;
                if (hudTheme == null) hudTheme = group.GetType().GetProperty("HudTheme", Any);
                var theme = hudTheme?.GetValue(group); if (theme == null) return;
                if (styles == null) styles = theme.GetType().GetField("TextStyles", Any);
                if (!(styles?.GetValue(theme) is System.Collections.IList list) || list.Count == 0 || list[0] == null) return;
                if (style == null) { style = list[0].GetType().GetField("Style", Any); colour = style?.FieldType.GetField("Color", Any); }
                var look = style?.GetValue(list[0]); if (look != null && colour?.GetValue(look) is Color main) Set(main);
            }
            catch (Exception e) { failed = true; Debug.LogWarning("[Buccaneer] HUD colour not followed: " + e.Message); }
        }
    }

    sealed class ScreenPage
    {
        internal static readonly Color Bright = new Color(.45f, 1f, .6f), Label = new Color(.3f, .82f, .45f), Dim = new Color(.12f, .34f, .19f),
                                       Amber = new Color(1f, .75f, .2f), Red = new Color(1f, .32f, .25f);
        const int GlyphColumns = 16, GlyphRows = 6, GlyphFirst = 32, GlyphLast = 126, GlyphDegree = 95;
        const float CellPerSize = 1.37f, CellAspect = .376f;
        const float Emission = 1.1f;

        internal readonly Transform root, content;      // content: everything but the boot terminal
        internal readonly float W, H;                   // the layout's size (mm)
        readonly Material textMaterial, lineMaterial;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<Paint> paints = new List<Paint>();
        float level = 1f;

        internal sealed class Paint { public MeshRenderer r; public Color colour; public Texture picture; public Mesh mesh; public Vector4 box; }
        internal sealed class Line
        {
            public Mesh mesh; public Paint paint; public Transform t; public Vector3[] v; public Vector2[] uv;
            public float x, y, w, h, cell, z; public int align, capacity; public string text;
        }

        internal ScreenPage(string name, Transform anchor, float metresPerUnit, float width, float height, Material text, Material line)
        {
            if (!text || !line) throw new Exception("no text or line material");
            W = width; H = height; textMaterial = text; lineMaterial = line;
            CockpitColour.Pages.Add(this); root = Node(name, anchor, anchor.gameObject.layer); root.localScale = new Vector3(metresPerUnit, metresPerUnit, .001f);
            content = Node("page", root, root.gameObject.layer);
        }
        static Transform Node(string name, Transform parent, int layer)
        {
            var t = new GameObject(name) { layer = layer }.transform; t.SetParent(parent, false); return t;
        }
        internal Transform Group(string name) => Node(name, root, root.gameObject.layer);
        internal Transform Part(string name) => Node(name, content, root.gameObject.layer);      // a part of the page that shows and hides on its own

        // digits as strokes: a glyph cell is opaque black and would show as a patch over anything drawn. at: the digit's centre;
        // along, up: the reading direction and its up (page axes, y down); size 1 = 2 x 4 mm
        static readonly int[] Lit = { 0x3f, 0x06, 0x5b, 0x4f, 0x66, 0x6d, 0x7d, 0x07, 0x7f, 0x6f };      // bars a..g of 0..9
        static readonly Vector4[] Bars7 = { new Vector4(-1, -2, 1, -2), new Vector4(1, -2, 1, 0), new Vector4(1, 0, 1, 2), new Vector4(-1, 2, 1, 2), new Vector4(-1, 0, -1, 2), new Vector4(-1, -2, -1, 0), new Vector4(-1, 0, 1, 0) };
        internal static void Digit(Strokes to, int n, Vector2 at, Vector2 along, Vector2 up, float size = 1f, float width = .6f)
        {
            along *= size; up *= size;
            for (int i = 0; i < 7; i++) if ((Lit[n] >> i & 1) != 0) to.Add(at + along * Bars7[i].x - up * Bars7[i].y, at + along * Bars7[i].z - up * Bars7[i].w, width);
        }

        internal float Level
        {
            get => level;
            set { value = Mathf.Clamp01(value); if (Mathf.Abs(value - level) < .004f) return; level = value; foreach (var p in paints) Apply(p); }
        }
        internal void Repaint() { foreach (var p in paints) if (p.r) Apply(p); }
        void Apply(Paint p)
        {
            var c = CockpitColour.Of(p.colour).linear * level; block.Clear(); if (p.picture) { block.SetTexture("_BaseMap", p.picture); block.SetTexture("_EmissionMap", p.picture); }
            block.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 1f).gamma);
            var e = c * Emission; block.SetColor("_EmissionColor", new Color(e.r, e.g, e.b, 1f).gamma);
            p.r.SetPropertyBlock(block);
        }
        internal void Colour(Paint p, Color colour) { if (p == null || p.colour == colour) return; p.colour = colour; Apply(p); }

        // page millimetres (from the top-left) to the page's own plane
        internal float Lean;      // sideways per unit up the page: a glass that slants away across the view needs a leaning page to look upright
        internal Vector3 At(float x, float y, float z) => new Vector3(x - W / 2f + Lean * (H / 2f - y), H / 2f - y, z);

        internal void Write(Line l, string text, Color colour) { if (l == null) return; Colour(l.paint, colour); Write(l, text); }
        internal void Write(Line l, string text)
        {
            if (l.text == text) return;
            l.text = text;
            int n = Mathf.Min(text.Length, l.capacity);
            float ch = l.cell, cw = ch * CellAspect;
            if (n * cw > l.w) { float k = l.w / (n * cw); ch *= k; cw *= k; }   // too long for its box: smaller, not cut
            float left = l.align == 1 ? l.x + (l.w - n * cw) / 2f : l.align == 2 ? l.x + l.w - n * cw : l.x;
            float top = H / 2f - (l.y + l.h / 2f) + ch / 2f, bottom = top - ch;
            for (int i = 0; i < l.capacity; i++)
            {
                int k = i * 4;
                if (i >= n) { l.v[k] = l.v[k + 1] = l.v[k + 2] = l.v[k + 3] = Vector3.zero; continue; }
                char c = text[i];
                int g = c == '\u00b0' ? GlyphDegree : c >= GlyphFirst && c <= GlyphLast ? c - GlyphFirst : 0;
                float x0 = left + i * cw - W / 2f, x1 = x0 + cw;
                float u0 = (g % GlyphColumns) / (float)GlyphColumns, u1 = u0 + 1f / GlyphColumns, v1 = 1f - (g / GlyphColumns) / (float)GlyphRows, v0 = v1 - 1f / GlyphRows;
                float lt = Lean * top, lb = Lean * bottom;
                l.v[k] = new Vector3(x0 + lt, top, l.z); l.v[k + 1] = new Vector3(x1 + lt, top, l.z); l.v[k + 2] = new Vector3(x1 + lb, bottom, l.z); l.v[k + 3] = new Vector3(x0 + lb, bottom, l.z);
                l.uv[k] = new Vector2(u0, v1); l.uv[k + 1] = new Vector2(u1, v1); l.uv[k + 2] = new Vector2(u1, v0); l.uv[k + 3] = new Vector2(u0, v0);
            }
            l.mesh.vertices = l.v; l.mesh.uv = l.uv;
        }

        static int[] Both(int quads)       // each quad from both sides
        {
            var tri = new int[quads * 12];
            for (int i = 0; i < quads; i++)
            {
                int k = i * 4, o = i * 12;
                tri[o] = k; tri[o + 1] = k + 1; tri[o + 2] = k + 2; tri[o + 3] = k; tri[o + 4] = k + 2; tri[o + 5] = k + 3;
                tri[o + 6] = k; tri[o + 7] = k + 2; tri[o + 8] = k + 1; tri[o + 9] = k; tri[o + 10] = k + 3; tri[o + 11] = k + 2;
            }
            return tri;
        }
        static Vector3[] Backs(int n) { var a = new Vector3[n]; for (int i = 0; i < n; i++) a[i] = Vector3.back; return a; }

        // a text box: x, y from the page's top-left, its size (mm); align 0 left, 1 centre, 2 right; `size` is the text's nominal
        // height. Letters are opaque cells of the glyph sheet (black round the letter, as the glass is)
        internal Line Text(Transform parent, string name, float x, float y, float w, float h, int align, Color colour, string text, float size, float z = -.5f, int capacity = 30)
        {
            var l = new Line { x = x, y = y, w = w, h = h, align = align, cell = size * CellPerSize, z = z, capacity = capacity, v = new Vector3[capacity * 4], uv = new Vector2[capacity * 4] };
            var m = NewMesh(name); m.vertices = l.v; m.normals = Backs(capacity * 4); m.uv = l.uv; m.triangles = Both(capacity);
            m.bounds = new Bounds(At(x + w / 2f, y + h / 2f, z), new Vector3(w, Mathf.Max(h, l.cell), 1f));
            l.mesh = m; l.paint = Holder(parent, name, m, textMaterial, colour); l.t = l.paint.r.transform;
            Write(l, text);
            return l;
        }
        // a text whose own node sits at its centre, to be moved and turned (ladder and compass numbers)
        internal Line Label2(Transform parent, string name, float w, float size, Color colour, float z, int capacity)
        {
            var l = Text(parent, name, W / 2f - w / 2f, H / 2f - size / 2f, w, size, 1, colour, "", size, z, capacity); return l;
        }
        // a picture in a box (x0, y0, x1, y1), its own shape kept; light on black, as the game's weapon pictures are. Hidden until Show gives it one
        internal Paint Picture(Transform parent, string name, Vector4 box, float z, Color colour)
        {
            var m = NewMesh(name); m.vertices = new Vector3[4]; m.normals = Backs(4); m.triangles = Both(1); m.bounds = new Bounds(At((box.x + box.z) / 2f, (box.y + box.w) / 2f, z), new Vector3(box.z - box.x, box.w - box.y, 1f));
            var p = Holder(parent, name, m, textMaterial, colour); p.mesh = m; p.box = box; p.r.enabled = false; p.r.transform.localPosition = new Vector3(0, 0, z); return p;
        }
        internal void Show(Paint p, Sprite s)
        {
            p.r.enabled = s; p.picture = s ? s.texture : null; if (!s) return;
            var b = p.box; float w = b.z - b.x, h = b.w - b.y, k = Mathf.Min(w / s.rect.width, h / s.rect.height); w = s.rect.width * k / 2f; h = s.rect.height * k / 2f; float x = (b.x + b.z) / 2f, y = (b.y + b.w) / 2f;
            p.mesh.vertices = new[] { At(x - w, y - h, 0), At(x + w, y - h, 0), At(x + w, y + h, 0), At(x - w, y + h, 0) };
            var r = s.packed ? new Rect(0, 0, s.texture.width, s.texture.height) : s.rect; float tw = s.texture.width, th = s.texture.height;
            p.mesh.uv = new[] { new Vector2(r.xMin / tw, r.yMax / th), new Vector2(r.xMax / tw, r.yMax / th), new Vector2(r.xMax / tw, r.yMin / th), new Vector2(r.xMin / tw, r.yMin / th) }; Apply(p);
        }
        // a flat shape: page points and its triangles
        internal Paint Shape(Transform parent, string name, Vector2[] points, int[] triangles, float z, Color colour)
        {
            var v = new Vector3[points.Length]; for (int i = 0; i < v.Length; i++) v[i] = At(points[i].x, points[i].y, z);
            var both = new int[triangles.Length * 2]; for (int i = 0; i < triangles.Length; i += 3) { both[2 * i] = both[2 * i + 3] = triangles[i]; both[2 * i + 1] = both[2 * i + 5] = triangles[i + 1]; both[2 * i + 2] = both[2 * i + 4] = triangles[i + 2]; }
            var m = NewMesh(name); m.vertices = v; m.normals = Backs(v.Length); m.triangles = both; m.RecalculateBounds(); return Holder(parent, name, m, lineMaterial, colour);
        }
        // flat boxes (x0, y0, x1, y1) in one colour
        internal Paint Quads(Transform parent, string name, List<Vector4> boxes, float z, Color colour)
        {
            var v = new Vector3[boxes.Count * 4];
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i]; int k = i * 4;
                v[k] = At(b.x, b.y, z); v[k + 1] = At(b.z, b.y, z); v[k + 2] = At(b.z, b.w, z); v[k + 3] = At(b.x, b.w, z);
            }
            var m = NewMesh(name); m.vertices = v; m.normals = Backs(v.Length); m.triangles = Both(boxes.Count); m.RecalculateBounds();
            return Holder(parent, name, m, lineMaterial, colour);
        }
        internal static void Frame(List<Vector4> to, float x0, float y0, float x1, float y1, float t)
        {
            to.Add(new Vector4(x0, y0, x1, y0 + t)); to.Add(new Vector4(x0, y1 - t, x1, y1)); to.Add(new Vector4(x0, y0, x0 + t, y1)); to.Add(new Vector4(x1 - t, y0, x1, y1));
        }

        // lines drawn anew each frame, in page millimetres
        internal sealed class Strokes
        {
            readonly ScreenPage page; readonly Mesh mesh; readonly Vector3[] v; readonly float z; int n, last; internal readonly Paint paint;
            internal Strokes(ScreenPage page, Transform parent, string name, int capacity, float z, Color colour)
            {
                this.page = page; this.z = z; v = new Vector3[capacity * 4];
                mesh = page.NewMesh(name); mesh.vertices = v; mesh.normals = Backs(v.Length); mesh.triangles = Both(capacity);
                mesh.bounds = new Bounds(Vector3.zero, new Vector3(page.W, page.H, 1f));
                paint = page.Holder(parent, name, mesh, page.lineMaterial, colour);
            }
            internal void Begin() { n = 0; }
            internal void Add(Vector2 a, Vector2 b, float width)
            {
                if ((n + 1) * 4 > v.Length) return;
                var d = b - a; float len = d.magnitude; if (len < 1e-4f) return;
                var s = new Vector2(-d.y, d.x) * (width / 2f / len); int k = n++ * 4;
                v[k] = page.At(a.x + s.x, a.y + s.y, z); v[k + 1] = page.At(b.x + s.x, b.y + s.y, z); v[k + 2] = page.At(b.x - s.x, b.y - s.y, z); v[k + 3] = page.At(a.x - s.x, a.y - s.y, z);
            }
            internal void End() { for (int k = n * 4; k < last * 4; k++) v[k] = Vector3.zero; last = n; mesh.vertices = v; }
        }
        // the part of a disc below a chord (the navball's ground): direction s points to the sky, d is the chord's distance along it
        internal sealed class Segment
        {
            const int Steps = 48; readonly ScreenPage page; readonly Mesh mesh; readonly Vector3[] v = new Vector3[Steps + 1];
            readonly float cx, cy, r, z;
            internal Segment(ScreenPage page, Transform parent, string name, float cx, float cy, float r, float z, Color colour)
            {
                this.page = page; this.cx = cx; this.cy = cy; this.r = r; this.z = z;
                var tri = new int[(Steps - 1) * 6];
                for (int i = 0; i < Steps - 1; i++) { int o = i * 6; tri[o] = 0; tri[o + 1] = i + 1; tri[o + 2] = i + 2; tri[o + 3] = 0; tri[o + 4] = i + 2; tri[o + 5] = i + 1; }
                mesh = page.NewMesh(name); mesh.vertices = v; mesh.normals = Backs(v.Length); mesh.triangles = tri;
                mesh.bounds = new Bounds(page.At(cx, cy, z), new Vector3(2 * r, 2 * r, 1f));
                page.Holder(parent, name, mesh, page.lineMaterial, colour);
            }
            internal void Set(Vector2 sky, float d)     // sky: unit, page axes (y down)
            {
                float a0 = Mathf.Atan2(sky.y, sky.x), half = Mathf.Acos(Mathf.Clamp(d / r, -1f, 1f)), sweep = 2f * Mathf.PI - 2f * half;
                for (int i = 0; i <= Steps; i++) { float a = a0 + half + sweep * i / Steps; v[i] = page.At(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a), z); }
                mesh.vertices = v;
            }
        }

        Mesh NewMesh(string name) { var m = new Mesh { name = "SB-3 screen " + name }; m.MarkDynamic(); meshes.Add(m); return m; }
        Paint Holder(Transform parent, string name, Mesh m, Material material, Color colour)
        {
            var t = Node(name, parent, root.gameObject.layer); t.gameObject.AddComponent<MeshFilter>().sharedMesh = m;
            var r = t.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var p = new Paint { r = r, colour = colour }; paints.Add(p); Apply(p); return p;
        }
        internal void Destroy() { CockpitColour.Pages.Remove(this); foreach (var m in meshes) if (m) UnityEngine.Object.Destroy(m); meshes.Clear(); }
    }

    // One idle screen's start-up, following the game's own boot (Systems.BootSeconds). Step returns true while it owns the screen.
    sealed class BootTerminal
    {
        const float FadeSeconds = 2.4f, LettersPerSecond = 260f, LineSize = 4.6f, LinePitch = 6.6f, Margin = 8f, PopSeconds = .5f;
        readonly ScreenPage page; readonly Transform group; readonly ScreenPage.Line[] rows; readonly string[] script; readonly float delay; readonly int seed;
        bool booted; float popAt = -1f; int shownLetters = -1;

        internal BootTerminal(ScreenPage page, string[] script, float delay, int seed)
        {
            this.page = page; this.script = script; this.delay = delay; this.seed = seed;
            group = page.Group("boot terminal"); rows = new ScreenPage.Line[script.Length == 0 ? 0 : Mathf.FloorToInt((page.H - 2 * Margin) / LinePitch)];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = page.Text(group, "row " + i, Margin, Margin + i * LinePitch, page.W - 2 * Margin, LinePitch, 0, ScreenPage.Bright, "", LineSize, -1.1f, 44);
            group.gameObject.SetActive(false);
        }

        // seconds: since the ignition came on; negative while the aircraft is cold; NaN when no boot runs
        internal bool Step(float seconds)
        {
            if (float.IsNaN(seconds))
            {
                if (booted) { booted = false; popAt = Time.time; group.gameObject.SetActive(false); page.content.gameObject.SetActive(true); }
                if (popAt < 0f) return false;
                float p = (Time.time - popAt) / PopSeconds;
                if (p >= 1f) { popAt = -1f; page.Level = 1f; } else page.Level = Flicker(p, 60f);
                return false;
            }
            if (!booted) { booted = true; shownLetters = -1; page.content.gameObject.SetActive(false); group.gameObject.SetActive(true); }
            float t = seconds - delay;
            page.Level = t <= 0f ? 0f : Flicker(t / FadeSeconds, 14f);
            Type(t <= 0f ? 0 : Mathf.FloorToInt((t - .3f) * LettersPerSecond), t);
            return true;
        }

        // a slow rise broken by dips that get rarer and shallower; `rate`: noise steps per second
        float Flicker(float k, float rate)
        {
            if (k >= 1f) return 1f;
            float n = Mathf.PerlinNoise(Time.time * rate, seed * 7.3f), rise = k * k * (3f - 2f * k);
            return n < Mathf.Lerp(.62f, .2f, k) ? rise * .12f : Mathf.Lerp(.15f, 1f, rise);
        }

        void Type(int letters, float t)
        {
            bool blink = t > 0f && Mathf.Repeat(t, .8f) < .4f;
            if (script.Length == 0) return;      // a screen that only fades in
            letters = Mathf.Max(0, letters); int key = letters * 2 + (blink ? 1 : 0); if (key == shownLetters) return; shownLetters = key;
            int line = 0; while (line < script.Length && letters >= script[line].Length) { letters -= script[line].Length + 1; if (letters < 0) letters = 0; line++; }
            int count = Mathf.Min(line + 1, script.Length), first = Mathf.Max(0, count - rows.Length + 1);     // the last row stays free for the cursor
            for (int i = 0; i < rows.Length; i++)
            {
                int s = first + i; string text = "";
                if (s < line && s < script.Length) text = script[s];
                else if (s == line && line < script.Length) text = script[s].Substring(0, Mathf.Min(letters, script[s].Length)) + "_";
                else if (s == script.Length && line >= script.Length) text = blink ? "> _" : "> ";
                page.Write(rows[i], text);
            }
        }
    }
}
