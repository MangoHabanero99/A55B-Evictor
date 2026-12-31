// A feature that fails gets a few more tries, a while apart, before it stays off: one bad moment (a mission closing under it) used to switch it off until the game was restarted
// (review of 2026-12-30). A run that works clears the count. The log hears of the first failure of a session only.
using UnityEngine;

namespace A55BEvictor
{
    internal sealed class A55BTries
    {
        const int Most = 5; const float Wait = 10f;      // tries in a row; s between them
        int failed; float until; bool told;
        /// <summary>Not now: just failed, or too often.</summary>
        internal bool Resting => failed > 0 && (failed >= Most || Time.unscaledTime < until);
        internal void Worked() => failed = 0;
        internal void Failed(string message) { failed++; until = Time.unscaledTime + Wait; if (!told) { told = true; Debug.LogWarning(message); } }
    }
}
