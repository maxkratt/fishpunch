using FishNet.Object;
using FishNet.Transporting.FishPunch;
using UnityEngine;

namespace FishPunch.Samples
{
    /// <summary>
    /// Draws the Steam name of the player who owns this object above it, and a speaking icon over the name while
    /// <see cref="IsSpeaking"/> is set.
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

        [Tooltip("The icon drawn over the name while the player is talking. Empty writes (talking) after the name instead.")]
        [SerializeField]
        private Texture2D _speakingIcon;

        [Tooltip("The size the speaking icon is drawn at, in pixels.")]
        [SerializeField]
        private float _speakingIconSize = 28f;

        /// <summary>
        /// Whether the player is talking, which the tag shows with its speaking icon. The Voice Chat sample sets it.
        /// </summary>
        public bool IsSpeaking { get; set; }

        private SteamIdSharing _sharing;
        private GUIStyle _style;

        /// <summary>
        /// The gap between the speaking icon and the name, in pixels.
        /// </summary>
        private const float SpeakingIconGap = 2f;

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
            bool isIconShown = IsSpeaking && _speakingIcon != null;

            if (IsSpeaking && !isIconShown)
                name += " (talking)";

            // GUI space grows downwards from the top, where screen space grows upwards from the bottom.
            Rect nameRect = new(screenPoint.x - 100f, Screen.height - screenPoint.y - 12f, 200f, 24f);
            GUI.Label(nameRect, name, _style);

            if (isIconShown)
                GUI.DrawTexture(new Rect(screenPoint.x - _speakingIconSize * 0.5f, nameRect.y - _speakingIconSize - SpeakingIconGap, _speakingIconSize, _speakingIconSize), _speakingIcon);
        }
    }
}
