// The screens in the player's HUD colour (A55BTheme). SetProp notes every colour given to something on our canvas as it was designed
// and puts it on tinted; when the HUD colour changes they are all put on again. The game's own widgets that were moved onto our
// canvas (dials, radar circle) follow the player's tac screen theme by themselves; their greens are tinted too, so that a changed
// HUD colour does not leave them green. Map icons keep the game's friend and foe colours (they are written with SetRaw).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace A55BEvictor
{
    public sealed partial class A55BScreens
    {
        static readonly Dictionary<Component, Color> painted = new Dictionary<Component, Color>();
        static Transform paintRoot;                                   // our canvas; colours set on anything else are left alone
        readonly Dictionary<Component, (Color designed, Color put)> stockGreens = new Dictionary<Component, (Color, Color)>();
        int themeSeen; Type graphicType;

        static object Painted(object o, object v)
        {
            if (!(v is Color c) || !(o is Component t) || !t || !paintRoot || !t.transform.IsChildOf(paintRoot)) return v;
            painted[t] = c; return A55BTheme.Tint(c);
        }

        void ThemeFrame()
        {
            A55BTheme.Poll();
            if (themeSeen == A55BTheme.Version) return;
            themeSeen = A55BTheme.Version;
            var gone = new List<Component>();
            foreach (var kv in painted) if (kv.Key) SetRaw(kv.Key, "color", A55BTheme.Tint(kv.Value)); else gone.Add(kv.Key);
            foreach (var g in gone) painted.Remove(g);
            StockGreens();
            A55BBootTerminals.Green = A55BTheme.Hex(A55BTheme.Tint(new Color(.36f, .96f, .55f)));
            A55BTfrPicture.Theme((r, g, b) => { var c = A55BTheme.Tint(new Color(r, g, b)); return (c.r, c.g, c.b); }); tfrPicture?.Clear();
            hudRetintAt = Time.time + .5f;   // our art on the 3D HUD takes the HUD's colour when it is drawn; the game has put its new one on by then
        }

        void StockGreens()
        {
            if (!canvasGo || !imageTemplate) return;
            graphicType ??= imageTemplate.GetType().Assembly.GetType("UnityEngine.UI.Graphic"); if (graphicType == null) return;
            foreach (var g in canvasGo.GetComponentsInChildren(graphicType, true))
            {
                if (!g || painted.ContainsKey(g) || (mapIcons && g.transform.IsChildOf(mapIcons)) || !(Get(g, "color") is Color now)) continue;
                // changed since we last coloured it: the game's theme has written it, so that is its colour now
                var designed = stockGreens.TryGetValue(g, out var was) && was.put == now ? was.designed : now;
                var put = A55BTheme.Tint(designed);
                if (put != now) { SetRaw(g, "color", put); put = Get(g, "color") is Color c ? c : put; }
                stockGreens[g] = (designed, put);
            }
        }
    }
}
