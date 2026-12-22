// The lower screen while the terrain following is on (pilot, 2026-12-21): the terrain radar over the map, with the set height, our
// height over the ground and the state; the map comes back when it is switched off (after a failure, once the HUD's FAIL has gone).
// The picture is A55BTfrPicture's; this file sweeps the ground for it and writes the lettering. Only while the pilot looks from the
// cockpit (called from LateUpdate after that check): SweepColumns columns of A55BTfrPicture.Bins rays a frame at 60 frames a second.
using System;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        const float SweepSeconds = 1.5f;            // the antenna, edge to edge
        const float PageEvery = 1f / 30f, ProfileEvery = .1f, PageTextEvery = .1f;
        const int MostColumns = 8;                  // swept in one frame after a hitch
        static readonly Color PageLabel = new Color(.3f, .82f, .45f), PageBright = new Color(.6f, 1f, .74f), PageSet = new Color(.45f, .95f, 1f);
        RectTransform tfrPage, sweepLine; Texture2D tfrTex; Sprite tfrSprite; A55BTfrPicture tfrPicture; bool tfrPageFailed;
        Component tSet, tAlt, tState; float[] sweepGround; float sweepAt, nextPageApply, nextProfile, nextPageText; int sweepColumn, sweepWay = 1;
        int shownSet = int.MinValue, shownAlt = int.MinValue;

        /// <summary>Draws the page when the terrain following is on; true while it covers the map.</summary>
        bool TfrPage()
        {
            var state = tfr ? tfr.State : A55BTfr.Show.None;
            bool on = !tfrPageFailed && state != A55BTfr.Show.None && state != A55BTfr.Show.Off;
            if (!on) { if (tfrPage && tfrPage.gameObject.activeSelf) tfrPage.gameObject.SetActive(false); return false; }
            try
            {
                if (!tfrPage) MakeTfrPage();
                if (!tfrPage.gameObject.activeSelf)
                {
                    tfrPage.gameObject.SetActive(true); tfrPage.SetAsLastSibling(); tfrPicture.Clear();
                    sweepColumn = 0; sweepWay = 1; sweepAt = 0f; nextPageApply = nextProfile = nextPageText = 0f;
                }
                // the sweep, back and forth
                const float columnTime = SweepSeconds / A55BTfrPicture.Columns;
                sweepAt = Mathf.Min(sweepAt + Time.deltaTime, columnTime * MostColumns);
                while (sweepAt >= columnTime)
                {
                    sweepAt -= columnTime;
                    if (tfr.Slice(A55BTfrPicture.Azimuth(sweepColumn), sweepGround, out float own)) tfrPicture.Column(sweepColumn, sweepGround, own, A55BTfr.ClearanceMetres);
                    sweepColumn += sweepWay;
                    if (sweepColumn >= A55BTfrPicture.Columns || sweepColumn < 0) { sweepWay = -sweepWay; sweepColumn += 2 * sweepWay; }
                }
                sweepLine.localRotation = Quaternion.Euler(0f, 0f, -A55BTfrPicture.Azimuth(sweepColumn));
                if (Time.time >= nextProfile) { nextProfile = Time.time + ProfileEvery; tfr.DrawProfile(tfrPicture); }
                if (Time.time >= nextPageApply) { nextPageApply = Time.time + PageEvery; tfrTex.LoadRawTextureData(tfrPicture.Pixels); tfrTex.Apply(false); }
                if (Time.time >= nextPageText) { nextPageText = Time.time + PageTextEvery; PageText(state); }
                return true;
            }
            catch (Exception e)
            {
                tfrPageFailed = true; if (tfrPage) tfrPage.gameObject.SetActive(false);
                Debug.LogWarning("A55BScreens: terrain radar page stopped, the map stays: " + e.Message);
                return false;
            }
        }

        void MakeTfrPage()
        {
            var go = new GameObject("A55B terrain radar", typeof(RectTransform)); go.layer = regMap.gameObject.layer;
            var size = regMap.sizeDelta;
            tfrPage = (RectTransform)go.transform; tfrPage.SetParent(regMap, false);
            tfrPage.anchorMin = tfrPage.anchorMax = new Vector2(0, 1); tfrPage.pivot = new Vector2(0, 1); tfrPage.anchoredPosition = Vector2.zero; tfrPage.sizeDelta = size;
            tfrPicture ??= new A55BTfrPicture(); sweepGround = new float[A55BTfrPicture.Bins];
            tfrTex = new Texture2D(A55BTfrPicture.W, A55BTfrPicture.H, TextureFormat.RGBA32, false) { name = "A55B terrain radar", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tfrSprite = Sprite.Create(tfrTex, new Rect(0, 0, A55BTfrPicture.W, A55BTfrPicture.H), new Vector2(.5f, .5f), 100f);
            Picture(tfrPage, "terrain radar picture", tfrSprite, Vector2.zero, size, Color.white);
            // the antenna's line, turned about the sector's point
            float kx = size.x / A55BTfrPicture.W, ky = size.y / A55BTfrPicture.H;
            var line = Picture(tfrPage, "terrain radar sweep", null, Vector2.zero, new Vector2(3f, A55BTfrPicture.Radius * ky), new Color(.6f, 1f, .75f, .55f));
            if (!line) throw new Exception("no picture template");
            sweepLine = (RectTransform)line.transform; sweepLine.pivot = new Vector2(.5f, 0f);
            sweepLine.anchoredPosition = new Vector2(A55BTfrPicture.ApexX * kx, -A55BTfrPicture.ApexY * ky);
            // the lettering: one line each: left, top, width, height as shares of the page; text; size; colour
            Component Put(float x, float y, float w, float h, string text, float scale, Color colour) { var t = Text(tfrPage, new Rect(x, y, w, h), text, scale); SetProp(t, "color", colour); return t; }
            Put(.02f, .012f, .32f, .075f, "TERRAIN RADAR", 1.3f, PageLabel);
            tState = Put(.68f, .012f, .30f, .075f, "", 1.3f, PageBright);
            Put(.02f, .50f, .24f, .06f, "SET HEIGHT", 1.2f, PageLabel); tSet = Put(.02f, .56f, .24f, .12f, "", 1.6f, PageSet);
            Put(.74f, .50f, .24f, .06f, "RADAR ALT", 1.2f, PageLabel); tAlt = Put(.74f, .56f, .24f, .12f, "", 1.6f, PageBright);
            // the range arcs, beside the right-hand edge of the sector
            for (int i = 1; i <= 2; i++)
            {
                float r = A55BTfrPicture.Radius * i / 2f, a = A55BTfrPicture.HalfAngle * Mathf.Deg2Rad;
                float x = (A55BTfrPicture.ApexX + r * Mathf.Sin(a)) / A55BTfrPicture.W, y = (A55BTfrPicture.ApexY - r * Mathf.Cos(a)) / A55BTfrPicture.H;
                Put(x + .005f, y - .02f, .1f, .05f, (A55BTfrPicture.Range / 2000f * i).ToString("0") + " km", 1.1f, PageLabel);
            }
            shownSet = shownAlt = int.MinValue;
        }

        void PageText(A55BTfr.Show state)
        {
            int set = Mathf.RoundToInt(A55BTfr.ClearanceMetres), alt = Mathf.RoundToInt(tfr.RadarAltitude);
            if (set != shownSet) { shownSet = set; SetProp(tSet, "text", set + " m"); }
            if (alt != shownAlt) { shownAlt = alt; SetProp(tAlt, "text", alt + " m"); SetProp(tAlt, "color", alt < set * .6f ? TfrAmber : PageBright); }
            var (text, colour) = Look(state, PageBright);
            SetProp(tState, "text", state == A55BTfr.Show.On ? "TFR ON" : text); SetProp(tState, "color", colour);
        }

        void DestroyTfrPage() { if (tfrSprite) Destroy(tfrSprite); if (tfrTex) Destroy(tfrTex); }
    }
}
