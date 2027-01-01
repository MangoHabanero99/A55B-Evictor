// A-55B runtime performance helpers (performance pass, 2026-12-12).
//   FastRead: game fields read through one cached IL delegate per field instead of FieldInfo.GetValue, which boxes value
//             types and goes through the reflection path on every call (the SB-3's FastRead, 1.1.1 / 1.2.1).
//   A55BView: what the local camera is doing, worked out once a frame for every A-55B:
//             CockpitView(aircraft): the main camera is in cockpit mode on this aircraft (CameraStateManager.cameraMode 0 and
//             followingUnit), as A55BCockpit's near clip always read it;
//             Detail(unit): the game's Unit.displayDetail (1000 m / distance to the camera; below 1 beyond 1 km), which stock
//             effects use to slow down far away.
// Only drawn detail may ask these. Never gate simulation, damage, controls, physics or breakaway on them.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace A55BEvictor
{
    static class FastRead
    {
        static readonly Dictionary<FieldInfo, Delegate> cache = new Dictionary<FieldInfo, Delegate>();

        internal static float Float(FieldInfo f, object o, float fallback = 0f)
        {
            if (f == null || (o == null && !f.IsStatic)) return fallback;
            var get = Get<float>(f); return get != null ? get(o) : f.GetValue(o) is float v ? v : fallback;
        }
        internal static bool Bool(FieldInfo f, object o, bool fallback = false)
        {
            if (f == null || (o == null && !f.IsStatic)) return fallback;
            var get = Get<bool>(f); return get != null ? get(o) : f.GetValue(o) is bool v ? v : fallback;
        }
        internal static int Int(FieldInfo f, object o, int fallback = 0)
        {
            if (f == null || (o == null && !f.IsStatic)) return fallback;
            var t = f.FieldType.IsEnum ? Enum.GetUnderlyingType(f.FieldType) : f.FieldType;
            if (t == typeof(int)) { var get = Get<int>(f); if (get != null) return get(o); }
            var v = f.GetValue(o); return v == null ? fallback : Convert.ToInt32(v);
        }
        internal static object Object(FieldInfo f, object o)
        {
            if (f == null || (o == null && !f.IsStatic)) return null;
            if (f.FieldType.IsValueType) return f.GetValue(o);
            var get = Get<object>(f); return get != null ? get(o) : f.GetValue(o);
        }

        static Func<object, T> Get<T>(FieldInfo f)
        {
            if (cache.TryGetValue(f, out var d)) return d as Func<object, T>;
            Func<object, T> get = null;
            try
            {
                bool fits = typeof(T) == typeof(object) ? !f.FieldType.IsValueType : f.FieldType == typeof(T) || (f.FieldType.IsEnum && Enum.GetUnderlyingType(f.FieldType) == typeof(T));
                var owner = f.DeclaringType;
                if (fits && owner != null && !owner.IsValueType)
                {
                    var m = new DynamicMethod("a55b_get_" + f.Name, typeof(T), new[] { typeof(object) }, typeof(FastRead).Module, true);
                    var il = m.GetILGenerator();
                    if (f.IsStatic) il.Emit(OpCodes.Ldsfld, f);
                    else { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass, owner); il.Emit(OpCodes.Ldfld, f); }
                    il.Emit(OpCodes.Ret);
                    get = (Func<object, T>)m.CreateDelegate(typeof(Func<object, T>));
                }
            }
            catch (Exception) { get = null; }
            cache[f] = get;
            return get;
        }

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static FieldInfo Up(Type t, string n)
        {
            for (var x = t; x != null; x = x.BaseType) { var f = x.GetField(n, Any | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }
    }

    // Review fixes (2026-12-18): cached IL accessors FastRead lacks, for per-frame code. Each is built once per field.
    //   Value<T>:        a struct field (Vector3 ...) without boxing
    //   FieldProperty:   a property of a struct field read in place (AeroPart.JobFields.IsCreated)
    //   WriteFloat:      a float field written without boxing (ControlInputs.pitch ...)
    static class A55BFast
    {
        static readonly Dictionary<FieldInfo, Delegate> values = new Dictionary<FieldInfo, Delegate>(), writers = new Dictionary<FieldInfo, Delegate>();
        static readonly Dictionary<(FieldInfo, PropertyInfo), Delegate> props = new Dictionary<(FieldInfo, PropertyInfo), Delegate>();

        internal static T Value<T>(FieldInfo f, object o, T fallback = default(T)) where T : struct
        {
            if (f == null || o == null || f.IsStatic || f.FieldType != typeof(T)) return fallback;
            if (!values.TryGetValue(f, out var d))
            {
                try
                {
                    var m = new DynamicMethod("a55b_val_" + f.Name, typeof(T), new[] { typeof(object) }, typeof(A55BFast).Module, true);
                    var il = m.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass, f.DeclaringType); il.Emit(OpCodes.Ldfld, f); il.Emit(OpCodes.Ret);
                    d = m.CreateDelegate(typeof(Func<object, T>));
                }
                catch (Exception) { d = null; }
                values[f] = d;
            }
            return d is Func<object, T> get ? get(o) : f.GetValue(o) is T v ? v : fallback;
        }

        /// <summary>Reads property `p` of the struct held in field `f` of `o`, in place (no copy, no boxing); fallback when it cannot.</summary>
        internal static TResult FieldProperty<TResult>(FieldInfo f, PropertyInfo p, object o, TResult fallback = default(TResult))
        {
            if (f == null || p == null || o == null || f.IsStatic || f.DeclaringType == null || f.DeclaringType.IsValueType) return fallback;
            if (!props.TryGetValue((f, p), out var d))
            {
                try
                {
                    var getter = p.GetGetMethod(true);
                    if (getter == null || getter.IsStatic || p.PropertyType != typeof(TResult)) d = null;
                    else
                    {
                        var m = new DynamicMethod("a55b_prop_" + f.Name + "_" + p.Name, typeof(TResult), new[] { typeof(object) }, typeof(A55BFast).Module, true);
                        var il = m.GetILGenerator();
                        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass, f.DeclaringType);
                        if (f.FieldType.IsValueType) { il.Emit(OpCodes.Ldflda, f); il.Emit(OpCodes.Call, getter); }
                        else { il.Emit(OpCodes.Ldfld, f); il.Emit(OpCodes.Callvirt, getter); }
                        il.Emit(OpCodes.Ret);
                        d = m.CreateDelegate(typeof(Func<object, TResult>));
                    }
                }
                catch (Exception) { d = null; }
                props[(f, p)] = d;
            }
            if (d is Func<object, TResult> get) return get(o);
            try { return p.GetValue(f.GetValue(o), null) is TResult v ? v : fallback; } catch (Exception) { return fallback; }
        }

        internal static void WriteFloat(FieldInfo f, object o, float value)
        {
            if (f == null || o == null || f.IsStatic || f.FieldType != typeof(float)) return;
            if (!writers.TryGetValue(f, out var d))
            {
                try
                {
                    if (f.DeclaringType == null || f.DeclaringType.IsValueType || f.IsInitOnly) d = null;
                    else
                    {
                        var m = new DynamicMethod("a55b_set_" + f.Name, typeof(void), new[] { typeof(object), typeof(float) }, typeof(A55BFast).Module, true);
                        var il = m.GetILGenerator();
                        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass, f.DeclaringType); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Stfld, f); il.Emit(OpCodes.Ret);
                        d = m.CreateDelegate(typeof(Action<object, float>));
                    }
                }
                catch (Exception) { d = null; }
                writers[f] = d;
            }
            if (d is Action<object, float> set) set(o, value); else f.SetValue(o, value);
        }
    }

    static class A55BView
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static bool looked; static FieldInfo fInstance, fMode, fFollowing, fMain, fDetail;
        static int frame = -1; static UnityEngine.Object following; static bool cockpitMode; static Camera main;

        static void Look(Component any)
        {
            if (looked || !any) return;
            looked = true;
            try
            {
                var asm = any.GetType().Assembly; var manager = asm.GetType("CameraStateManager", false); var singleton = asm.GetType("SceneSingleton`1", false);
                if (manager != null && singleton != null)
                {
                    fInstance = singleton.MakeGenericType(manager).GetField("i", Static);
                    fMode = manager.GetField("cameraMode", Static | Any); fFollowing = manager.GetField("followingUnit", Any); fMain = manager.GetField("mainCamera", Any);
                }
                var unit = asm.GetType("Unit", false); if (unit != null) fDetail = FastRead.Up(unit, "displayDetail");
            }
            catch (Exception) { fInstance = null; }
        }

        static void Refresh(Component any)
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount; following = null; cockpitMode = false; main = null;
            Look(any);
            if (fInstance == null || fMode == null || fFollowing == null) return;
            var mgr = FastRead.Object(fInstance, null) as UnityEngine.Object;
            if (!mgr) return;
            cockpitMode = FastRead.Int(fMode, fMode.IsStatic ? null : mgr, -1) == 0;
            following = FastRead.Object(fFollowing, mgr) as UnityEngine.Object;
            main = fMain != null ? FastRead.Object(fMain, mgr) as Camera : null;
        }

        // the main camera is in cockpit mode on this aircraft
        internal static bool CockpitView(Component aircraft) { Refresh(aircraft); return aircraft && cockpitMode && following == aircraft; }
        // the camera follows this aircraft in any mode (the local pilot's own aircraft, or one being spectated)
        internal static bool Followed(Component aircraft) { Refresh(aircraft); return aircraft && following == aircraft; }
        internal static Camera MainCamera(Component any) { Refresh(any); return main; }
        // GameManager.IsLocalAircraft(Unit or Aircraft), as a delegate on the aircraft object
        internal static Func<object, bool> LocalTest(Component aircraft)
        {
            if (localTestFor != aircraft.GetType()) { localTest = MakeLocalTest(aircraft); localTestFor = aircraft.GetType(); }      // compiled once, not for every plane
            return localTest;
        }
        static Func<object, bool> localTest; static Type localTestFor;
        static Func<object, bool> MakeLocalTest(Component aircraft)
        {
            var all = aircraft.GetType().Assembly.GetType("GameManager")?.GetMethods(Static);
            var m = all == null ? null : Array.Find(all, x => x.Name == "IsLocalAircraft" && x.ReturnType == typeof(bool) && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.IsInstanceOfType(aircraft));
            if (m == null) return null;
            try
            {
                var p = System.Linq.Expressions.Expression.Parameter(typeof(object), "a");
                var call = System.Linq.Expressions.Expression.Call(m, System.Linq.Expressions.Expression.Convert(p, m.GetParameters()[0].ParameterType));
                return System.Linq.Expressions.Expression.Lambda<Func<object, bool>>(call, p).Compile();
            }
            catch (Exception) { return null; }
        }
        // Unit.displayDetail: 1000 m / distance to the camera (1 and more within 1 km); 1 when it cannot be read
        internal static float Detail(Component unit) { Look(unit); return fDetail != null && unit ? FastRead.Float(fDetail, unit, 1f) : 1f; }

        // ---- planes somebody else flies (2026-12-31). As stock (BayDoor, Canopy, LandingGear), a component with nothing to do there switches itself off.
        // The game never turns such a plane into a locally flown one after its spawn (0.35 IL: Aircraft.SetLocalSim); our own plane and this machine's AI never rest.
        static FieldInfo fRemote;
        /// <summary>Another machine flies it (Unit.remoteSim, set at the network spawn).</summary>
        internal static bool Remote(Component aircraft) => aircraft && FastRead.Bool(fRemote ??= FastRead.Up(aircraft.GetType(), "<remoteSim>k__BackingField"), aircraft);

        /// <summary>A server without a screen (the game's own GameManager.IsHeadless test; its grass switches itself off there too, DetailRenderer.Awake).</summary>
        internal static readonly bool Headless = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
        /// <summary>Nobody here flies it or sees it: another machine's plane, or any plane on such a server.</summary>
        internal static bool Unattended(Component aircraft) => aircraft && (Headless || Remote(aircraft));

        // what only its own pilot or a spectator sees (cockpit, screens): off until the camera follows the plane or it is the local player's. One look a frame for all of them (Wake)
        static readonly List<(Behaviour script, Component aircraft)> resting = new List<(Behaviour, Component)>();
        static Func<UnityEngine.Object> localAircraft; static bool localLooked, rested; static UnityEngine.Object seenFollowing, seenLocal; static int wakeFrame = -9;
        static UnityEngine.Object FollowingNow() => FastRead.Object(fInstance, null) is UnityEngine.Object mgr && mgr ? FastRead.Object(fFollowing, mgr) as UnityEngine.Object : null;     // not Refresh: its once-a-frame answer must not be taken earlier than before

        /// <summary>The local player's own plane, asked once a frame for all of them. True for every plane when the game cannot be asked.</summary>
        internal static bool Mine(Component aircraft)
        {
            if (!aircraft) return true;
            if (mineFrame != Time.frameCount)
            {
                mineFrame = Time.frameCount; if (!localLooked) { localLooked = true; localAircraft = LocalAircraft(aircraft.GetType().Assembly); }
                mine = localAircraft?.Invoke();
            }
            return localAircraft == null || mine == aircraft;
        }
        static int mineFrame = -1; static UnityEngine.Object mine;
        /// <summary>Switches the script off and returns true when nobody here flies the plane (Unattended) or follows it. False, and nothing done, whenever that cannot be told.</summary>
        internal static bool Rest(Behaviour script, Component aircraft)
        {
            if (Time.frameCount - wakeFrame > 1 || !Unattended(aircraft)) return false;
            Look(aircraft);
            if (!localLooked) { localLooked = true; localAircraft = LocalAircraft(aircraft.GetType().Assembly); }
            if (localAircraft == null || fInstance == null || fFollowing == null || FollowingNow() == aircraft || localAircraft() == aircraft) return false;
            resting.RemoveAll(r => !r.script);
            resting.Add((script, aircraft)); rested = true; script.enabled = false; return true;
        }
        /// <summary>Every frame, from the plugin: wakes what rests on the plane now followed or flown from here.</summary>
        internal static void Wake()
        {
            wakeFrame = Time.frameCount;
            if (resting.Count == 0) return;
            try
            {
                var f = FollowingNow(); var l = localAircraft();
                if (!rested && ReferenceEquals(f, seenFollowing) && ReferenceEquals(l, seenLocal)) return;
                rested = false; seenFollowing = f; seenLocal = l;
                for (int i = resting.Count - 1; i >= 0; i--) if (resting[i].aircraft == f || resting[i].aircraft == l) { var s = resting[i].script; resting.RemoveAt(i); if (s) s.enabled = true; }
            }
            catch (Exception e)
            {
                localAircraft = null; foreach (var r in resting) if (r.script) r.script.enabled = true;
                resting.Clear(); Debug.LogWarning("A-55B: the cockpits of others' planes are kept running: " + e.Message);
            }
        }
        // GameManager.GetLocalAircraft(out Aircraft) as a delegate; null when nobody here flies
        static Func<UnityEngine.Object> LocalAircraft(Assembly game)
        {
            try
            {
                var m = game.GetType("GameManager").GetMethod("GetLocalAircraft", Static); var v = System.Linq.Expressions.Expression.Variable(m.GetParameters()[0].ParameterType.GetElementType());
                return System.Linq.Expressions.Expression.Lambda<Func<UnityEngine.Object>>(System.Linq.Expressions.Expression.Block(new[] { v }, System.Linq.Expressions.Expression.Call(m, v), System.Linq.Expressions.Expression.Convert(v, typeof(UnityEngine.Object)))).Compile();
            }
            catch (Exception) { return null; }
        }

        /// <summary>Has a game event (Action or Action of one thing) switch the script on again; false when there is no such event.</summary>
        internal static bool WakeOn(Behaviour script, Component source, string name)
        {
            var ev = source ? source.GetType().GetEvent(name, Any) : null; if (ev == null) return false;
            Action wake = () => { if (script) script.enabled = true; }; var t = ev.EventHandlerType;
            ev.GetAddMethod(true).Invoke(source, new object[] { t == typeof(Action) ? wake : typeof(A55BView).GetMethod(nameof(OfOne), Static).MakeGenericMethod(t.GetGenericArguments()).Invoke(null, new object[] { wake }) });
            return true;
        }
        static Action<T> OfOne<T>(Action wake) => _ => wake();

        // up to max of the largest renderers under these transforms: what a visual-only component watches for "on screen"
        internal static Renderer[] Watch(IEnumerable<Transform> roots, int max = 12)
        {
            var all = new HashSet<Renderer>();
            foreach (var t in roots) if (t) foreach (var r in t.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) all.Add(r);
            var list = new List<Renderer>(all);
            list.Sort((a, b) => b.bounds.size.sqrMagnitude.CompareTo(a.bounds.size.sqrMagnitude));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list.ToArray();
        }

        // drawn detail: every frame while one of these renderers is on screen within 1 km, else once per slowSeconds
        internal static bool Due(Renderer[] watch, Component unit, ref float next, float slowSeconds = .5f)
        {
            bool seen = false;
            if (watch != null) foreach (var r in watch) if (r && r.isVisible) { seen = true; break; }
            if (seen && Detail(unit) >= 1f) return true;
            if (Time.time < next) return false;
            next = Time.time + slowSeconds; return true;
        }
    }

    // Review fixes (2026-12-18, wing hold / flex / rigid drawing): a drawn node (a hold, flex or rigid node between a part and its
    // drawing) "carries physics" when anything under it is read or hit by the game: a hardpoint (its stores' colliders, launch
    // point), a lift node (AeroPart.liftNormal, ControlSurface drivers), a joint anchor, a collider, a body or a joint. Such a node
    // must be posed the same on every copy whatever the camera does; only nodes carrying drawing alone may follow the camera.
    static class A55BPhysicsNodes
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>The aircraft is in Simple Physics (0.35 IL: SetSimplePhysics merges every part into one body at its build pose, no joints): every
        /// other player's plane, and AI far from the camera.</summary>
        internal static bool Simple(Component aircraft) => aircraft && FastRead.Bool(simple ??= FastRead.Up(aircraft.GetType(), "simplePhysics"), aircraft);
        static FieldInfo simple;

        /// <summary>Joint give is hidden only on the plane the player here flies (pilot, 2026-12-31: "We should only hide the A55 joint wobble on the plane we fly"; no stock plane hides it): on
        /// every other plane, and without joints on any, the holds rest and each part is drawn where it is.</summary>
        internal static bool HoldsRest(Component aircraft) => Simple(aircraft) || !A55BView.Mine(aircraft);

        /// <summary>For a script with nothing to do without joints, on a plane nobody here flies: off until the game changes the plane's physics (Aircraft.onSetPhysicsLod).</summary>
        internal static void Sleep(Behaviour script, Component aircraft, ref bool hooked)
        {
            if (A55BView.Unattended(aircraft) && (hooked || (hooked = A55BView.WakeOn(script, aircraft, "onSetPhysicsLod")))) script.enabled = false;
        }

        /// <summary>Every hardpoint transform of the aircraft's weapon manager (Aircraft.weaponManager.hardpointSets[].hardpoints[].transform).</summary>
        internal static HashSet<Transform> Hardpoints(Component aircraft)
        {
            var found = new HashSet<Transform>();
            if (!aircraft) return found;
            try
            {
                var wm = FastRead.Up(aircraft.GetType(), "weaponManager")?.GetValue(aircraft);
                var sets = wm == null ? null : FastRead.Up(wm.GetType(), "hardpointSets")?.GetValue(wm) as System.Collections.IEnumerable;
                if (sets == null) return found;
                foreach (var set in sets)
                {
                    var list = set == null ? null : FastRead.Up(set.GetType(), "hardpoints")?.GetValue(set) as System.Collections.IEnumerable;
                    if (list == null) continue;
                    foreach (var hp in list) if (hp != null && FastRead.Up(hp.GetType(), "transform")?.GetValue(hp) is Transform t && t) found.Add(t);
                }
            }
            catch (Exception) { }
            return found;
        }

        /// <summary>True when anything under the drawn node (not the node itself) belongs to the physics (see above).</summary>
        internal static bool Carries(Transform node, HashSet<Transform> hardpoints)
        {
            if (!node) return false;
            foreach (var t in node.GetComponentsInChildren<Transform>(true))
            {
                if (t == node) continue;
                if (hardpoints != null && hardpoints.Contains(t)) return true;
                var n = t.name;
                if (n.EndsWith("liftNormal") || n.Contains(" anchor ") || n.StartsWith("wingSweepAnchor")) return true;
                if (t.GetComponent<Collider>() || t.GetComponent<Rigidbody>() || t.GetComponent<Joint>()) return true;
            }
            return false;
        }
    }
}
