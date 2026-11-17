using FishNet.Object;
using FishNet.Transporting.FishPunch;
using UnityEngine;

namespace FishPunch.Samples
{
    /// <summary>
    /// Draws the Steam name of the player who owns this object above it.
    /// </summary>
    /// <remarks>
    /// The owner's SteamID comes from <see cref="SteamIdSharing"/>, which the server fills from the link Steam authenticated, so a client
    /// cannot claim another player's name. Each peer turns the SteamID into a name through its own Steam.
    /// </remarks>
    public class PlayerNameTag : NetworkBehaviour
    {
        [Tooltip("How far above the object's origin the name is drawn, in metres.")]
        [SerializeField]
        private float _height = 1.4f;

        /// <summary>
        /// Whether the player is talking, which the tag shows beside the name. The Voice Chat sample sets it.
        /// </summary>
        public bool IsSpeaking { get; set; }

        private SteamIdSharing _sharing;
        private GUIStyle _style;

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _sharing = NetworkManager.GetComponent<SteamIdSharing>();
        }

        private void OnGUI()
        {
            Camera camera = Camera.main;

            if (camera == null || _sharing == null || !Owner.IsValid || !_sharing.TryGetSteamId(Owner, out ulong steamId))
                return;

            Vector3 screenPoint = camera.WorldToScreenPoint(transform.position + Vector3.up * _height);

            if (screenPoint.z <= 0f)
                return;

            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

            string name = IsOwner ? $"{SteamAvatars.GetName(steamId)} (you)" : SteamAvatars.GetName(steamId);
            if (IsSpeaking)
                name += " (talking)";

            GUI.Label(new Rect(screenPoint.x - 100f, Screen.height - screenPoint.y - 12f, 200f, 24f), name, _style);
        }
    }
}
