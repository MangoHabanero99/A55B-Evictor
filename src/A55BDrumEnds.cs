// The combined bay's rotaries that are not ours (the x20 drum of Aryx's weapon pack, hung by name) held at both ends like our own (pilot, 2026-12-24: "ensure ALL rotary bomb bays for the
// combined bomb bay options are connected to the front and back of the bomb bay walls"). On the bay's hardpoint: when such a drum is hung there, its axle gives way to ours, which reaches
// from wall to wall with a bearing on each (`ends`, built by the editor's A55BRotaryEnds.cs). It hangs on the drum, so it goes with it.
// Serialized fields: Unity objects, primitives and arrays of them only.
using System;
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BDrumEnds : MonoBehaviour
    {
        public string[] drums = new string[0];      // their prefabs' names
        public GameObject ends;                     // axle and bearings in this hardpoint's frame
        Transform seen; float next;

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + .25f;
            var last = transform.childCount > 0 ? transform.GetChild(transform.childCount - 1) : null;
            if (last == seen) return;
            seen = last;
            if (!last || !ends || Array.IndexOf(drums, last.name.Replace("(Clone)", "")) < 0) return;
            var axle = last.Find("axle1"); var theirs = axle ? axle.GetComponent<MeshRenderer>() : null;
            if (!theirs) return;                    // the pack has changed its drum: leave it as it is
            theirs.enabled = false;
            Instantiate(ends, last, false).name = "bay axle";
        }
    }
}
