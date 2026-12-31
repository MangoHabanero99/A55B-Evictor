// The boot video's player stands under the tac screen, as in the stock cockpits, so it is still there when the game's BootHandler lets go of it (B51: ours hung on the aircraft and
// could go first). The game switches the player's object on and off; this shows and hides our picture with it.
using UnityEngine;

namespace A55BEvictor
{
    public sealed class A55BBootPicture : MonoBehaviour
    {
        internal GameObject picture;
        void OnEnable() { if (picture) picture.SetActive(true); }
        void OnDisable() { if (picture) picture.SetActive(false); }
    }
}
