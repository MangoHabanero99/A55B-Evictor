// The A-55B's one Harmony patch (approved by the pilot, 2026-12-21, for the terrain following): a prefix on ControlsFilter.Filter,
// which every aircraft calls each physics step between reading the stick and the fly-by-wire. It returns at once unless the
// terrain following is on and this is the local pilot's own A-55B's filter, or it is the filter of an A-55B the AI flies (A55BAiLow,
// same day: "we should make AI fly it very fast and low"); the game's method always runs after it, unchanged.
// Installed when the first A-55B spawns. If the method is not there or has changed (a game update), Install throws
// and the terrain following alone is not available. Game copy only (A55B_RELEASE): the editor copy has no Harmony.
#if A55B_RELEASE
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace A55BEvictor
{
    internal static class A55BTfrPatch
    {
        static bool installed;
        internal static void Install()
        {
            if (installed) return;
            var filter = Type.GetType("ControlsFilter, Assembly-CSharp")?.GetMethod("Filter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var p = filter?.GetParameters();
            if (p == null || p.Length < 3 || p[0].ParameterType.Name != "ControlInputs" || p[2].ParameterType != typeof(Rigidbody))
                throw new Exception("ControlsFilter.Filter not found as expected");
            new Harmony("evictor.a55b.tfr").Patch(filter, prefix: new HarmonyMethod(typeof(A55BTfrPatch).GetMethod(nameof(Before), BindingFlags.Static | BindingFlags.NonPublic)));
            installed = true;
        }

        static void Before(object __instance, object __0, Rigidbody __2)
        {
            var tfr = A55BTfr.Active;
            if ((object)tfr != null && ReferenceEquals(tfr.Filter, __instance)) { tfr.Steer(__0, __2); return; }
            if (A55BAiLow.ByFilter.TryGetValue(__instance, out var ai)) ai.Steer(__0, __2);
        }
    }
}
#endif
