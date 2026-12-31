// Loads of Aryx's weapon pack that the pack itself does not have (pilot, 2026-12-24: "add agm76x4 to the rear bay but stack them on each other if possible"; its own x4 is two rounds long
// and does not fit there). Made in the player's memory when the game has loaded its weapons, from the pack's own load of the same missile, set in rows one above the other; without the
// pack there is nothing to make it from and no option. Nothing of the pack ships: only its names are here, and the ladder rack is ours.
//  - A55BPackStack, one a load, sits on the bay's hardpoint in the aircraft prefab (the editor's A55BPackStack.cs); A55BPackStacks.Make is a plugin job, before any spawn.
//  - The game sends a mount over the network as its place in Encyclopedia.IndexLookup (DefinitionWriters, IL), so ours go to the end of that list: the same place for everybody with the
//    same mods. Missions and saved loadouts find it by its jsonKey (Encyclopedia.WeaponLookup).
// Serialized fields: Unity objects and primitives only.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BPackStack : MonoBehaviour
    {
        public string from = "", key = "", set = "";      // the pack's load; ours; the hardpoint set that offers it
        public Vector3[] places = new Vector3[0];         // one a round, in the hardpoint's frame, in the order they leave (lowest row first)
        public GameObject rack;                           // in the hardpoint's frame
        public bool whole;                                // the load as it is, everything in it moved by places[0] (a gun pod under the bay doors)
    }

    public static class A55BPackStacks
    {
        static readonly BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>True when nothing is left to do (a plugin job).</summary>
        internal static bool Make()
        {
            var aircraft = A55BCompat.AircraftBy("jsonKey", A55BCompat.JsonKey); var prefab = aircraft ? Value(aircraft, "unitPrefab") as GameObject : null; if (!prefab) return false;
            var game = A55BCompat.EncyclopediaInstance(); var mounts = game?.GetType().GetField("WeaponLookup", AnyStatic)?.GetValue(null) as IDictionary; var index = Value(game, "IndexLookup") as IList;
            return mounts != null && index != null && Make(prefab, mounts, index);
        }

        /// <summary>On an aircraft prefab, with the game's two lists of weapon mounts.</summary>
        public static bool Make(GameObject prefab, IDictionary mounts, IList index)
        {
            var type = Type.GetType("WeaponManager, Assembly-CSharp", true); var manager = prefab.GetComponentInChildren(type, true);
            if (!manager || !(Value(manager, "hardpointSets") is IEnumerable sets)) throw new Exception("no hardpoint sets");
            foreach (var stack in prefab.GetComponentsInChildren<A55BPackStack>(true))
            {
                IList options = null; foreach (var s in sets) if (Value(s, "name") as string == stack.set) options = Value(s, "weaponOptions") as IList;
                if (options == null) throw new Exception("no hardpoint set " + stack.set);
                if (!options.Cast<object>().Any(o => o is UnityEngine.Object m && m && mounts.Contains(Value(m, "jsonKey") as string ?? ""))) return false;   // the game has not listed its weapons yet
                if (!mounts.Contains(stack.from)) continue;                                                                                                   // no pack
                if (!mounts.Contains(stack.key))
                {
                    var made = Build(stack, (ScriptableObject)mounts[stack.from]);
                    var place = made.GetType().GetInterface("INetworkDefinition").GetProperty("LookupIndex"); place.SetValue(made, index.Count, null);
                    index.Add(made); mounts.Add(stack.key, made);
                }
                if (!options.Contains(mounts[stack.key])) options.Add(mounts[stack.key]);
            }
            return true;
        }

        static ScriptableObject Build(A55BPackStack stack, ScriptableObject source)
        {
            if (stack.whole) return Hang(stack, source);
            var weapon = Type.GetType("Weapon, Assembly-CSharp", true);
            var root = UnityEngine.Object.Instantiate((GameObject)Value(source, "prefab"), A55BHud.Shelf(), false); root.name = stack.key;
            var rounds = root.GetComponentsInChildren(weapon, true).Select(w => w.transform).ToList();
            if (rounds.Count == 0 || rounds.Any(t => t.parent != root.transform)) throw new Exception(stack.from + " is not laid out as expected");
            for (int i = 1; i < rounds.Count; i++) UnityEngine.Object.DestroyImmediate(rounds[i].gameObject);      // one round of theirs, set at each of our places
            int n = stack.places.Length;
            for (int i = 0; i < n; i++)
            {
                var r = i == n - 1 ? rounds[0] : UnityEngine.Object.Instantiate(rounds[0].gameObject, root.transform, false).transform;
                r.localPosition = stack.places[i]; Set(r.GetComponent(weapon), "priority", i);
            }
            if (stack.rack) UnityEngine.Object.Instantiate(stack.rack, root.transform, false);
            var mount = UnityEngine.Object.Instantiate(source); mount.name = stack.key; mount.hideFlags = HideFlags.DontUnloadUnusedAsset;
            int had = Mathf.Max(1, (int)Value(source, "ammo")); float empty = (float)Value(source, "emptyMass"); string name = (Value(Value(source, "info"), "weaponName") as string) ?? "AGM";
            Set(mount, "jsonKey", stack.key); Set(mount, "prefab", root); Set(mount, "ammo", n); Set(mount, "mountName", name + " x" + n); Set(mount, "sortWeapons", false);      // in priority order: the game's own sorting ignores height
            Set(mount, "mass", empty + ((float)Value(source, "mass") - empty) / had * n);
            return mount;
        }

        // the parts move, not the top object: the game sets that one on the hardpoint and looks for its own components there
        static ScriptableObject Hang(A55BPackStack stack, ScriptableObject source)
        {
            var root = UnityEngine.Object.Instantiate((GameObject)Value(source, "prefab"), A55BHud.Shelf(), false); root.name = stack.key;
            if (root.GetComponent<Renderer>() || root.GetComponent<Collider>() || root.transform.childCount == 0) throw new Exception(stack.from + " is not laid out as expected");
            foreach (Transform part in root.transform) part.localPosition += stack.places[0];
            var mount = UnityEngine.Object.Instantiate(source); mount.name = stack.key; mount.hideFlags = HideFlags.DontUnloadUnusedAsset; Set(mount, "jsonKey", stack.key); Set(mount, "prefab", root); return mount;
        }

        static object Value(object o, string field) => o == null ? null : A55BCompat.Fld(o.GetType(), field)?.GetValue(o);
        static void Set(object o, string field, object value) => (A55BCompat.Fld(o.GetType(), field) ?? throw new Exception(o.GetType().Name + " has no " + field)).SetValue(o, value);
    }
}
