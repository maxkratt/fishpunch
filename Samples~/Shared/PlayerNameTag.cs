using FishNet.Object;
using FishNet.Transporting.FishPunch;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples
{
    /// <summary>
    /// Shows the Steam name of the player who owns this object above it, and a speaking icon over the name while
    /// <see cref="IsSpeaking"/> is set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The owner's SteamID comes from <see cref="FishPunchTransport.SharedSteamIds"/>, which the server fills from the link Steam authenticated, so a client
    /// cannot claim another player's name. Each peer turns the SteamID into a name through its own Steam.
    /// </para>
    /// <para>
    /// Each tag is a uGUI text and image on one overlay canvas that every tag in the scene shares, drawn under the sample panels and
    /// moved over its object each frame.
    /// </para>
    /// </remarks>
    public class PlayerNameTag : NetworkBehaviour
    {
        [Tooltip("How far above the object's origin the name is shown, in metres.")]
        [SerializeField]
        private float _height = 1.4f;

        [Tooltip("The icon shown over the name while the player is talking. Empty writes (talking) after the name instead.")]
        [SerializeField]
        private Sprite _speakingIcon;

        [Tooltip("The size the speaking icon is shown at, in pixels.")]
        [SerializeField]
        private float _speakingIconSize = 28f;

        /// <summary>
        /// Whether the player is talking, which the tag shows with its speaking icon. The Voice Chat sample sets it.
        /// </summary>
        public bool IsSpeaking { get; set; }

        private SharedSteamIds _sharing;
        private RectTransform _tag;
        private Text _nameLabel;
        private Image _speakingImage;
        private ulong _shownSteamId;
        private bool _shownIsSpeaking;
        private float _nextRefreshTime;

        /// <summary>
        /// The canvas every tag in the scene sits on, made with the first tag.
        /// </summary>
        private static Canvas _tagCanvas;

        private const float NameWidth = 240f;
        private const float NameHeight = 24f;
        /// <summary>
        /// The gap between the speaking icon and the name, in pixels.
        /// </summary>
        private const float SpeakingIconGap = 2f;
        /// <summary>
        /// Below the sample panels, which sit on sort order 0.
        /// </summary>
        private const int TagSortingOrder = -10;
        /// <summary>
        /// How often the name is read again, since Steam sends a player's name some time after they join.
        /// </summary>
        private const float RefreshIntervalSeconds = 1f;
        /// <summary>
        /// Unity's built-in font, which the sample panels use too.
        /// </summary>
        private const string BuiltinFontName = "LegacyRuntime.ttf";

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _sharing = NetworkManager.TransportManager.GetTransport<FishPunchTransport>()?.SharedSteamIds;
        }

        private void OnDestroy()
        {
            if (_tag != null)
                Destroy(_tag.gameObject);
        }

        private void LateUpdate()
        {
            Camera camera = Camera.main;
            ulong steamId = 0;
            bool isShown = camera != null && _sharing != null && Owner.IsValid && _sharing.TryGetSteamId(Owner, out steamId);
            Vector3 screenPoint = isShown ? camera.WorldToScreenPoint(transform.position + Vector3.up * _height) : default;

            // Behind the camera.
            if (screenPoint.z <= 0f)
                isShown = false;

            if (!isShown)
            {
                if (_tag != null && _tag.gameObject.activeSelf)
                    _tag.gameObject.SetActive(false);

                return;
            }

            if (_tag == null)
                MakeTag();

            if (!_tag.gameObject.activeSelf)
                _tag.gameObject.SetActive(true);

            if (steamId != _shownSteamId || IsSpeaking != _shownIsSpeaking || Time.unscaledTime >= _nextRefreshTime)
                RefreshTag(steamId);

            RectTransform canvasTransform = (RectTransform)_tagCanvas.transform;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasTransform, screenPoint, null, out Vector2 localPoint))
                _tag.anchoredPosition = localPoint;
        }

        private void RefreshTag(ulong steamId)
        {
            _shownSteamId = steamId;
            _shownIsSpeaking = IsSpeaking;
            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;

            string name = IsOwner ? $"{SteamAvatars.GetName(steamId)} (you)" : SteamAvatars.GetName(steamId);
            bool isIconShown = IsSpeaking && _speakingIcon != null;

            if (IsSpeaking && !isIconShown)
                name += " (talking)";

            _nameLabel.text = name;
            _speakingImage.gameObject.SetActive(isIconShown);
        }

        private void MakeTag()
        {
            if (_tagCanvas == null)
            {
                GameObject canvasObject = new("Name Tags", typeof(RectTransform), typeof(Canvas));
                _tagCanvas = canvasObject.GetComponent<Canvas>();
                _tagCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _tagCanvas.sortingOrder = TagSortingOrder;
            }

            // Centred on the canvas, so the anchored position is the offset from the screen's centre.
            _tag = new GameObject($"{name} Tag", typeof(RectTransform)).GetComponent<RectTransform>();
            _tag.SetParent(_tagCanvas.transform, false);
            _tag.sizeDelta = new Vector2(NameWidth, NameHeight);

            _nameLabel = new GameObject("Name", typeof(RectTransform), typeof(Text), typeof(Shadow)).GetComponent<Text>();
            _nameLabel.rectTransform.SetParent(_tag, false);
            _nameLabel.rectTransform.anchorMin = Vector2.zero;
            _nameLabel.rectTransform.anchorMax = Vector2.one;
            _nameLabel.rectTransform.sizeDelta = Vector2.zero;
            _nameLabel.font = Resources.GetBuiltinResource<Font>(BuiltinFontName);
            _nameLabel.fontSize = 14;
            _nameLabel.fontStyle = FontStyle.Bold;
            _nameLabel.alignment = TextAnchor.MiddleCenter;
            _nameLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            _nameLabel.color = Color.white;
            _nameLabel.raycastTarget = false;

            _speakingImage = new GameObject("Speaking", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            _speakingImage.rectTransform.SetParent(_tag, false);
            _speakingImage.rectTransform.anchorMin = _speakingImage.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _speakingImage.rectTransform.pivot = new Vector2(0.5f, 0f);
            _speakingImage.rectTransform.anchoredPosition = new Vector2(0f, SpeakingIconGap);
            _speakingImage.rectTransform.sizeDelta = new Vector2(_speakingIconSize, _speakingIconSize);
            _speakingImage.sprite = _speakingIcon;
            _speakingImage.preserveAspect = true;
            _speakingImage.raycastTarget = false;
            _speakingImage.gameObject.SetActive(false);

            _shownSteamId = 0;
        }

    }
}
