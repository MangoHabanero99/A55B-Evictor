// The lower screen while the terrain following is on (pilot, 2026-12-21): the terrain radar over the map, with the set height, our
// height over the ground and the state; the map comes back when it is switched off (after a failure, once the HUD's FAIL has gone).
// The radar's return is A55BTfrPicture's, on the canvas in the map's place; the lines and letters are A55BTfrPanel's, sharp, just over
// the glass; this file sweeps the ground for them. Only while the pilot looks from the cockpit (called from LateUpdate after that
// check): a few columns of A55BTfrPicture.Bins rays a frame at 60 frames a second.
using System;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        const float SweepSeconds = 1.5f;            // the antenna, edge to edge
        const float PageEvery = 1f / 30f, ProfileEvery = .1f, PageTextEvery = .1f;
        const int MostColumns = 8;                  // swept in one frame after a hitch
        RectTransform tfrPage; Texture2D tfrTex; Sprite tfrSprite; A55BTfrPicture tfrPicture; bool tfrPageFailed;
        A55BTfrPanel tfrPanel; GameObject tfrHolder; int tfrDrawnAt = -9, tfrTheme;
        float[] sweepGround; float sweepAt, nextPageApply, nextProfile, nextPageText; int sweepColumn, sweepWay = 1;

        /// <summary>Draws the page when the terrain following is on; true while it covers the map.</summary>
        bool TfrPage()
        {
            var state = tfr ? tfr.State : A55BTfr.Show.None;
            bool on = !tfrPageFailed && state != A55BTfr.Show.None && state != A55BTfr.Show.Off;
            if (!on) { if (tfrPage && tfrPage.gameObject.activeSelf) tfrPage.gameObject.SetActive(false); TfrPanelShown(false); return false; }
            try
            {
                if (!tfrPage) MakeTfrPage();
                if (!tfrPage.gameObject.activeSelf)
                {
                    tfrPage.gameObject.SetActive(true); tfrPage.SetAsLastSibling(); tfrPicture.Clear();
                    sweepColumn = 0; sweepWay = 1; sweepAt = 0f; nextPageApply = nextProfile = nextPageText = 0f;
                }
                tfrDrawnAt = Time.frameCount; TfrPanelShown(true);
                if (tfrTheme != A55BTheme.Version) { tfrTheme = A55BTheme.Version; tfrPanel.page.Repaint(); }     // the player's HUD colour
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
                tfrPanel.Antenna(A55BTfrPicture.Azimuth(sweepColumn));
                if (Time.time >= nextProfile) { nextProfile = Time.time + ProfileEvery; tfr.DrawProfile(tfrPicture); tfrPanel.Profile(tfrPicture); }
                if (Time.time >= nextPageApply) { nextPageApply = Time.time + PageEvery; tfrTex.LoadRawTextureData(tfrPicture.Pixels); tfrTex.Apply(false); }
                if (Time.time >= nextPageText) { nextPageText = Time.time + PageTextEvery; tfrPanel.Words(state, Mathf.RoundToInt(A55BTfr.ClearanceMetres), Mathf.RoundToInt(tfr.RadarAltitude), Time.time); }
                return true;
            }
            catch (Exception e)
            {
                tfrPageFailed = true; if (tfrPage) tfrPage.gameObject.SetActive(false); TfrPanelShown(false);
                Debug.LogWarning("A55BScreens: terrain radar page stopped, the map stays: " + e.Message);
                return false;
            }
        }

        void MakeTfrPage()
        {
            DestroyTfrPage();     // the game made its tac screen anew: the old canvas took its part of the page with it
            var look = GetComponent<A55BTelemetry>(); if (!look || !look.anchor) throw new Exception("not wired");
            // the map glass's place comes from the builder, as the other pages': a mesh in the game's build cannot be read (2026-12-22)
            if (!mapAnchor || mapSize.x <= 0f || mapSize.y <= 0f) throw new Exception("the map's glass is not wired");
            tfrHolder = new GameObject("A55B terrain radar anchor") { layer = mapAnchor.gameObject.layer };
            tfrHolder.transform.SetParent(mapAnchor, false); tfrHolder.AddComponent<A55BTfrCover>().screens = this;
            tfrPanel = new A55BTfrPanel(tfrHolder.transform, mapSize, look.textMaterial, look.lineMaterial); tfrTheme = A55BTheme.Version;
            // in the map's place on the canvas: black, and the radar's return
            var go = new GameObject("A55B terrain radar", typeof(RectTransform)); go.layer = regMap.gameObject.layer;
            var size = regMap.sizeDelta;
            tfrPage = (RectTransform)go.transform; tfrPage.SetParent(regMap, false);
            tfrPage.anchorMin = tfrPage.anchorMax = new Vector2(0, 1); tfrPage.pivot = new Vector2(0, 1); tfrPage.anchoredPosition = Vector2.zero; tfrPage.sizeDelta = size;
            tfrPicture ??= new A55BTfrPicture(); sweepGround = new float[A55BTfrPicture.Bins];
            tfrTex = new Texture2D(A55BTfrPicture.W, A55BTfrPicture.H, TextureFormat.RGBA32, false) { name = "A55B terrain radar", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tfrSprite = Sprite.Create(tfrTex, new Rect(0, 0, A55BTfrPicture.W, A55BTfrPicture.H), new Vector2(.5f, .5f), 100f);
            var s = tfrPanel.Sector; float kx = size.x / tfrPanel.page.W, ky = size.y / tfrPanel.page.H;
            if (!Picture(tfrPage, "terrain radar glass", null, Vector2.zero, size, Color.black) ||
                !Picture(tfrPage, "terrain radar return", tfrSprite, new Vector2(s.x * kx, -s.y * ky), new Vector2(s.width * kx, s.height * ky), Color.white)) throw new Exception("no picture template");
            tfrPage.gameObject.SetActive(false);     // TfrPage starts it
        }

        void TfrPanelShown(bool show) { if (tfrPanel == null || !tfrPanel.page.root) return; var g = tfrPanel.page.root.gameObject; if (g.activeSelf != show) g.SetActive(show); }
        // each frame (A55BTfrCover): the letters go when the page is no longer drawn (outside the cockpit view, the blue screen), as TfrPage is
        // not called then. After an ejection the canvas keeps its last picture (LostFrame), so they stay with it.
        internal void TfrCoverFrame() => TfrPanelShown(lost ? !broken && tfrPage && tfrPage.gameObject.activeSelf && aircraft && A55BView.CockpitView(aircraft) : Time.frameCount - tfrDrawnAt <= 1);

        void DestroyTfrPage()
        {
            if (tfrSprite) Destroy(tfrSprite); if (tfrTex) Destroy(tfrTex); if (tfrPage) Destroy(tfrPage.gameObject);
            tfrPanel?.page.Destroy(); tfrPanel = null; if (tfrHolder) Destroy(tfrHolder); tfrSprite = null; tfrTex = null; tfrPage = null; tfrHolder = null;
        }
    }

    // Added at run time only (never serialized), beside the terrain radar's sharp page: hides it when the screens stop drawing it.
    sealed class A55BTfrCover : MonoBehaviour
    {
        [NonSerialized] internal A55BScreens screens;
        void LateUpdate() { if (screens) screens.TfrCoverFrame(); }
    }
}