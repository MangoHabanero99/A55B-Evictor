// Sharp cockpit pages: text and lines drawn as meshes just over a screen's glass, so they stay crisp at any distance (our screens'
// canvas is one texture of at most the game window's height). The SB-3's ScreenPage (SuperBuccaneerScreenPage.cs), so that both
// aircraft have the same look (pilot, 2026-12-21); its greens follow the player's HUD colour (A55BTheme). One page = one glass, laid out in
// millimetres from its top-left; letters are cells of our own glyph sheet (16 x 6, ASCII 32..126 and the degree sign), white on black.
//   Text / Write   a line of text, laid out again only when its words change
//   Quads, Shape   fixed boxes and shapes in one colour
//   Strokes        lines redrawn each frame (Begin / Add / End), no allocation
// Plain class built at run time; nothing here is serialized.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace A55BEvictor
{
    sealed class A55BPage
    {
        internal static readonly Color Bright = new Color(.45f, 1f, .6f), Label = new Color(.3f, .82f, .45f), Dim = new Color(.12f, .34f, .19f),
                                       Amber = new Color(1f, .75f, .2f), Red = new Color(1f, .32f, .25f);
        const int GlyphColumns = 16, GlyphRows = 6, GlyphFirst = 32, GlyphLast = 126, GlyphDegree = 95;
        const float CellPerSize = 1.37f, CellAspect = .376f, CellTop = .21f, CellBottom = .95f;     // the ink of the glyph sheet lies between .23 and .93 of a cell; a capital is .65 of the nominal size tall
        const float Emission = 1.1f;

        internal readonly Transform root, content;
        internal readonly float W, H;                   // the layout's size (mm)
        readonly Material textMaterial, lineMaterial;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<Paint> paints = new List<Paint>();

        internal sealed class Paint { public MeshRenderer r; public Color colour; }
        internal sealed class Line
        {
            public Mesh mesh; public Paint paint; public Transform t; public Vector3[] v; public Vector2[] uv;
            public float x, y, w, h, cell, z; public int align, capacity; public string text;
        }

        internal A55BPage(string name, Transform anchor, float metresPerUnit, float width, float height, Material text, Material line)
        {
            if (!text || !line) throw new Exception("no text or line material");
            W = width; H = height; textMaterial = text; lineMaterial = line;
            root = Node(name, anchor, anchor.gameObject.layer); root.localScale = new Vector3(metresPerUnit, metresPerUnit, .001f);
            content = Node("page", root, root.gameObject.layer);
        }
        static Transform Node(string name, Transform parent, int layer)
        {
            var t = new GameObject(name) { layer = layer }.transform; t.SetParent(parent, false); return t;
        }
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

        internal void Repaint() { foreach (var p in paints) if (p.r) Apply(p); }
        void Apply(Paint p)
        {
            var c = A55BTheme.Tint(p.colour).linear; block.Clear();
            block.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 1f).gamma);
            var e = c * Emission; block.SetColor("_EmissionColor", new Color(e.r, e.g, e.b, 1f).gamma);
            p.r.SetPropertyBlock(block);
        }
        internal void Colour(Paint p, Color colour) { if (p == null || p.colour == colour) return; p.colour = colour; Apply(p); }

        // page millimetres (from the top-left) to the page's own plane
        internal Vector3 At(float x, float y, float z) => new Vector3(x - W / 2f, H / 2f - y, z);

        internal void Write(Line l, string text, Color colour) { if (l == null) return; Colour(l.paint, colour); Write(l, text); }
        internal void Write(Line l, string text)
        {
            if (l.text == text) return;
            l.text = text;
            int n = Mathf.Min(text.Length, l.capacity);
            float ch = l.cell, cw = ch * CellAspect;
            if (n * cw > l.w) { float k = l.w / (n * cw); ch *= k; cw *= k; }   // too long for its box: smaller, not cut
            float left = l.align == 1 ? l.x + (l.w - n * cw) / 2f : l.align == 2 ? l.x + l.w - n * cw : l.x;
            float full = H / 2f - (l.y + l.h / 2f) + ch / 2f, top = full - ch * CellTop, bottom = full - ch * CellBottom;     // only the part of the cell with ink: its black would cover the next line
            for (int i = 0; i < l.capacity; i++)
            {
                int k = i * 4;
                if (i >= n) { l.v[k] = l.v[k + 1] = l.v[k + 2] = l.v[k + 3] = Vector3.zero; continue; }
                char c = text[i];
                int g = c == '\u00b0' ? GlyphDegree : c >= GlyphFirst && c <= GlyphLast ? c - GlyphFirst : 0;
                float x0 = left + i * cw - W / 2f, x1 = x0 + cw;
                float u0 = (g % GlyphColumns) / (float)GlyphColumns, u1 = u0 + 1f / GlyphColumns, cellTop = 1f - (g / GlyphColumns) / (float)GlyphRows, v1 = cellTop - CellTop / GlyphRows, v0 = cellTop - CellBottom / GlyphRows;
                l.v[k] = new Vector3(x0, top, l.z); l.v[k + 1] = new Vector3(x1, top, l.z); l.v[k + 2] = new Vector3(x1, bottom, l.z); l.v[k + 3] = new Vector3(x0, bottom, l.z);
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
            readonly A55BPage page; readonly Mesh mesh; readonly Vector3[] v; readonly float z; int n, last; internal readonly Paint paint;
            internal Strokes(A55BPage page, Transform parent, string name, int capacity, float z, Color colour)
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
        Mesh NewMesh(string name) { var m = new Mesh { name = "A55B screen " + name }; m.MarkDynamic(); meshes.Add(m); return m; }
        Paint Holder(Transform parent, string name, Mesh m, Material material, Color colour)
        {
            var t = Node(name, parent, root.gameObject.layer); t.gameObject.AddComponent<MeshFilter>().sharedMesh = m;
            var r = t.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var p = new Paint { r = r, colour = colour }; paints.Add(p); Apply(p); return p;
        }
        internal void Destroy() { foreach (var m in meshes) if (m) UnityEngine.Object.Destroy(m); meshes.Clear(); }
    }
}
