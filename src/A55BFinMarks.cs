// A-55B fin markings (pilot, 2026-12-16, an F-35 fin photo: "do something like this for the tail; the logo on the top part of
// the tail should be the faction logo instead. Instead of LF, do TK and do 4080 for the number"). The marks are thin sheets over
// each fin's outer face (a55b_fin_marks.py, A55BBuilderFinMarks.cs):
//   codes    the TK / 4080 lettering (our own white-on-clear texture): black or white, whichever reads better on the paint under it
//   emblems  a square on each fin tip, shipped hidden: once the aircraft's faction is known (Unit.NetworkHQ.faction) it shows that
//            faction's own logo sprite (Faction.factionColorLogo, else factionGrayscaleLogo) from the game; nothing stock ships.
//            With no faction (the hangar preview may have none) it stays hidden.
// Skins made by others (pilot, 2026-12-22: "Do both"): the ink is measured on the skin shown, at the builder's sample points under the
// lettering, once per skin a session (our own skins too: an edited copy of one may keep its texture name); where the picture cannot be
// read (no graphics) the builder's list is used. A skin maker switches our marks off with a word in the texture's name (Words).
// Polled twice a second; nothing per frame. Serialized fields: Unity objects, primitives and arrays only. Game types by reflection.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BFinMarks : MonoBehaviour
    {
        public Renderer[] codes = new Renderer[0];
        public Renderer[] emblems = new Renderer[0];
        public string[] liveries = new string[0];   // livery texture names (A55BLivery_<name>), one ink each
        public Color[] inks = new Color[0];
        public Color defaultInk = new Color(.12f, .13f, .14f, 1f);
        public Vector2[] inkPoints = new Vector2[0];   // the skin's UVs under the lettering (a55b_fin_code_uv.txt)
        public float inkSplit = .179f;                 // black ink above this mean linear luminance, white below
        // one line per word: in the skin texture's name (any case) it hides that set of marks
        const string NoLettering = "nocodes", NoLogos = "nologos";
        public float pollSeconds = .5f;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), BaseMapId = Shader.PropertyToID("_BaseMap"), BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        A55BLivery livery; Texture inkFor; bool inked, failed; static bool told; float next;
        Component unit; bool unitLooked; PropertyInfo pHQ; FieldInfo fFaction; UnityEngine.Object shownFaction;
        MaterialPropertyBlock block;

        void Awake() { A55BCompat.UnderTheHaze(codes); A55BCompat.UnderTheHaze(emblems); }

        void Update()
        {
            if (failed || Time.unscaledTime < next) return;
            next = Time.unscaledTime + pollSeconds;
            try { Ink(); Emblem(); }
            catch (Exception e) { failed = true; Debug.LogWarning("A55BFinMarks: fin markings stopped: " + e.Message); }
        }

        void Ink()
        {
            if (!livery) livery = GetComponent<A55BLivery>();
            var tex = livery ? livery.Shown : null;
            if (inked && tex == inkFor) return;
            var ink = defaultInk;
            if (tex && !Measured(tex, out ink)) { ink = defaultInk; for (int i = 0; i < liveries.Length && i < inks.Length; i++) if (liveries[i] == tex.name) { ink = inks[i]; break; } }
            bool lettering = !Says(tex, NoLettering);
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var r in codes)
            {
                if (!r) continue;
                r.GetPropertyBlock(block); block.SetColor(BaseColorId, ink); r.SetPropertyBlock(block);
                if (r.enabled != lettering) r.enabled = lettering;
            }
            bool off = Says(tex, NoLogos);
            if (off != logosOff) { logosOff = off; shownFaction = null; if (off) foreach (var r in emblems) if (r) r.enabled = false; }
            inked = true; inkFor = tex;
        }

        bool logosOff;
        static bool Says(Texture tex, string word) => tex && tex.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;

        // the ink per skin texture, measured once: a small copy of the skin is drawn and read back, since a game texture cannot be read itself
        const int InkCopy = 512;
        static readonly System.Collections.Generic.Dictionary<int, bool> DarkInk = new System.Collections.Generic.Dictionary<int, bool>();
        static bool inkFailed;
        bool Measured(Texture tex, out Color ink)
        {
            ink = defaultInk;
            if (DarkInk.TryGetValue(tex.GetInstanceID(), out var dark)) { ink = dark ? Color.black : Color.white; return true; }
            if (inkFailed || inkPoints.Length == 0 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return false;
            var prev = RenderTexture.active; RenderTexture tmp = null; Texture2D read = null;
            try
            {
                tmp = RenderTexture.GetTemporary(InkCopy, InkCopy, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(tex, tmp); RenderTexture.active = tmp;
                read = new Texture2D(InkCopy, InkCopy, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, InkCopy, InkCopy), 0, 0, false);
                var px = read.GetPixels32(); double sum = 0;
                foreach (var p in inkPoints)
                {
                    Color c = px[Mathf.Clamp((int)(p.y * InkCopy), 0, InkCopy - 1) * InkCopy + Mathf.Clamp((int)(p.x * InkCopy), 0, InkCopy - 1)]; c = c.linear;
                    sum += .2126 * c.r + .7152 * c.g + .0722 * c.b;
                }
                dark = sum / inkPoints.Length > inkSplit; DarkInk[tex.GetInstanceID()] = dark; ink = dark ? Color.black : Color.white;
                return true;
            }
            catch (Exception e) { inkFailed = true; Debug.LogWarning("A55BFinMarks: lettering keeps the listed ink: " + e.Message); return false; }
            finally { RenderTexture.active = prev; if (tmp) RenderTexture.ReleaseTemporary(tmp); if (read) Destroy(read); }
        }

        void Emblem()
        {
            if (logosOff) return;
            if (!unitLooked) { unitLooked = true; var t = Type.GetType("Unit, Assembly-CSharp"); unit = t != null ? GetComponent(t) : null; if (unit) pHQ = t.GetProperty("NetworkHQ", Any); }
            if (!unit || pHQ == null) return;
            var hq = pHQ.GetValue(unit, null) as UnityEngine.Object;
            if (!hq) return;
            if (fFaction == null) fFaction = hq.GetType().GetField("faction", Any);
            var faction = fFaction != null ? fFaction.GetValue(hq) as UnityEngine.Object : null;
            if (!faction) return;
            if (faction == shownFaction && (!shownSquare || shownSquare.IsCreated())) return;   // (a lost square is drawn again)
            var sprite = Logo(faction, "factionColorLogo") ?? Logo(faction, "factionGrayscaleLogo");
            if (!sprite) return;
            Texture tex = sprite.texture;
            Rect rect; try { rect = sprite.textureRect; } catch { rect = sprite.rect; }   // (a tightly packed sprite has no textureRect)
            var st = new Vector4(rect.width / tex.width, rect.height / tex.height, rect.x / tex.width, rect.y / tex.height);
            try { shownSquare = squareFailed ? null : Square(sprite, rect); }
            catch (Exception e) { squareFailed = true; shownSquare = null; Debug.LogWarning("A55BFinMarks: logo keeps the sprite's own rectangle: " + e.Message); }
            if (shownSquare) { tex = shownSquare; st = new Vector4(1f, 1f, 0f, 0f); }
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var r in emblems)
            {
                if (!r) continue;
                r.GetPropertyBlock(block); block.SetTexture(BaseMapId, tex); block.SetVector(BaseMapStId, st); block.SetColor(BaseColorId, Color.white); r.SetPropertyBlock(block);
                r.enabled = true;
            }
            shownFaction = faction;
            // once per session (2026-12-18, code review: it was once per aircraft, a line for every AI A-55B spawned)
            if (!told) { told = true; Debug.Log("A55BFinMarks: fin emblem shows " + sprite.name + " (" + faction.name + ")"); }
        }

        // Natural proportions (pilot, 2026-12-17: "PALA logo looks fine, but the BDF logo looks stretched. It should be its natural
        // dimensions, and since its wider than it is tall just limit its width to the max width of the circumference of the circle we
        // use for PALA"). The sheets' UVs run 0..1 over the bounding square of their disc, and the sprite's own rectangle was mapped
        // onto that square, so a logo that is not square was pulled to one. A sprite whose rectangle is not square (SquareTolerance)
        // is now copied once, unscaled and centred, onto a clear square texture of its longer side, and the sheets show that: the
        // logo keeps its shape and its longer side spans the disc's diameter. The sheets are discs, so a wide logo's corners would
        // be cut at full width: the square is made just large enough that the logo's farthest ink sits DiscFill of the radius from
        // the centre (never larger than full width). Kept per sprite for every A-55B in the session; a square sprite is shown as before
        const float SquareTolerance = .02f, DiscFill = .98f; const int SquareMaxSide = 4096; const byte InkAlpha = 16;
        static readonly System.Collections.Generic.Dictionary<int, RenderTexture> Squares = new System.Collections.Generic.Dictionary<int, RenderTexture>();
        RenderTexture shownSquare; bool squareFailed;
        static RenderTexture Square(Sprite sprite, Rect rect)
        {
            int w = Mathf.RoundToInt(rect.width), h = Mathf.RoundToInt(rect.height), longer = Mathf.Max(w, h);
            if (w < 2 || h < 2 || Mathf.Abs(w - h) <= SquareTolerance * longer) return null;
            if ((SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) == 0) return null;
            int id = sprite.GetInstanceID();
            if (Squares.TryGetValue(id, out var have) && have && have.IsCreated()) return have;
            var src = sprite.texture;
            var prev = RenderTexture.active;
            var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D read = null;
            try
            {
                // the sprite's rectangle alone, texel for texel
                Graphics.Blit(src, tmp, new Vector2(rect.width / src.width, rect.height / src.height), new Vector2(rect.x / src.width, rect.y / src.height));
                // its farthest ink from the centre, in disc radii at full width
                RenderTexture.active = tmp;
                read = new Texture2D(w, h, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                var px = read.GetPixels32(); float far2 = 0f;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    if (px[y * w + x].a < InkAlpha) continue;
                    float dx = Mathf.Abs(x + .5f - w * .5f) + .5f, dy = Mathf.Abs(y + .5f - h * .5f) + .5f;
                    far2 = Mathf.Max(far2, dx * dx + dy * dy);
                }
                float far = Mathf.Sqrt(far2) / (longer * .5f);
                int side = Mathf.CeilToInt(longer * Mathf.Max(1f, far / DiscFill));
                if (side > SquareMaxSide || side > SystemInfo.maxTextureSize) return null;
                var rt = new RenderTexture(side, side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { name = "A55B logo square " + sprite.name, useMipMap = true, autoGenerateMips = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                rt.Create();
                RenderTexture.active = rt; GL.Clear(false, true, new Color(0f, 0f, 0f, 0f));
                Graphics.CopyTexture(tmp, 0, 0, 0, 0, w, h, rt, 0, 0, (side - w) / 2, (side - h) / 2);
                rt.GenerateMips();
                if (have) Destroy(have);
                Squares[id] = rt;
                return rt;
            }
            finally
            {
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(tmp);
                if (read) Destroy(read);
            }
        }

        static Sprite Logo(UnityEngine.Object faction, string field)
        {
            var f = faction.GetType().GetField(field, Any);
            var s = f != null ? f.GetValue(faction) as Sprite : null;
            return s && s.texture ? s : null;
        }
    }
}
