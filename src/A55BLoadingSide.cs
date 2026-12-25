// Which side of our loading pictures the screen keeps (pilot, 2026-12-25: "trim #1 so the right is kept, trim #2 so the left is kept"). The game's frame is 2:1 and fills the screen, so a
// 16:10 screen loses a fifth of the width, both sides alike. AspectRatioFitter (game IL) sets the picture's anchors, position and size but leaves its pivot: 1 lines the right edges up, 0 the left.
// LoadingScreen.ShowLoadingScreen sets the picture first and switches the object on after it, so OnEnable is the moment. The game's and other mods' pictures get the middle back.
using System;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BLoadingSide : MonoBehaviour
    {
        // one line a picture: its name, the side kept (0 left, .5 middle, 1 right)
        static readonly (string name, float side)[] Sides = { ("A55BLoadingScreen", 1f), ("A55BLoadingScreen2", 0f) };

        void OnEnable()
        {
            var screen = GetComponent("LoadingScreen"); var image = screen ? A55BCompat.Fld(screen.GetType(), "loadingImage")?.GetValue(screen) as Component : null; if (!image) return;
            var sprite = image.GetType().GetProperty("sprite")?.GetValue(image, null) as Sprite; float side = .5f;
            foreach (var s in Sides) if (sprite && sprite.name == s.name) side = s.side;
            var rect = (RectTransform)image.transform; if (rect.pivot.x != side) rect.pivot = new Vector2(side, rect.pivot.y);
        }

        /// <summary>On the game's loading screen, the prefab and the one already made. True when nothing is left to do (a plugin job).</summary>
        internal static bool Put()
        {
            if (A55BCompat.EncyclopediaInstance() == null) return false;      // the game's assets are loaded with it
            const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; var type = Type.GetType("GameAssets, Assembly-CSharp", true);
            var assets = type.GetProperty("i", any).GetValue(null, null); if (assets == null) return false;
            var prefab = (Component)A55BCompat.Fld(type, "loadingScreenPrefab").GetValue(assets);
            foreach (var c in new[] { prefab, prefab.GetType().GetField("i", any)?.GetValue(null) as Component }) if (c && !c.GetComponent<A55BLoadingSide>()) c.gameObject.AddComponent<A55BLoadingSide>();
            return true;
        }
    }
}
