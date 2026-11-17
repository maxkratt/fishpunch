using System;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples
{
    /// <summary>
    /// One row of a <see cref="SampleList"/>: an optional avatar, one or more labels, an optional badge and an optional button.
    /// </summary>
    /// <remarks>Each setter skips work when the row already shows the value, so a panel can refill its rows often.</remarks>
    public class SampleListRow : MonoBehaviour
    {
        [Tooltip("The avatar, or empty for a row without one.")]
        [SerializeField]
        private RawImage _avatar;

        [Tooltip("The row's texts, the name first.")]
        [SerializeField]
        private Text[] _labels = Array.Empty<Text>();

        [Tooltip("A short tag such as YOU or HOST, hidden while unset. Empty for a row without one.")]
        [SerializeField]
        private Text _badge;

        [Tooltip("The row's button, hidden while it has nothing to do. Empty for a row without one.")]
        [SerializeField]
        private Button _button;

        [SerializeField]
        private Text _buttonLabel;

        [Tooltip("The colour of the avatar's square until Steam sends the picture.")]
        [SerializeField]
        private Color _emptyAvatarColor = new(0.1647f, 0.2784f, 0.3686f, 1f);

        private Action _onClick;
        private bool _isListening;

        private void Awake() => Listen();

        /// <summary>
        /// Sets the text of one of the row's labels, the name being 0.
        /// </summary>
        public void SetLabel(int index, string text)
        {
            if (index >= 0 && index < _labels.Length)
                _labels[index].text = text;
        }

        /// <summary>
        /// Sets the avatar, or shows an empty square for null.
        /// </summary>
        public void SetAvatar(Texture texture)
        {
            if (_avatar == null)
                return;

            _avatar.texture = texture;
            _avatar.color = texture != null ? Color.white : _emptyAvatarColor;
        }

        /// <summary>
        /// Shows the badge with this text, or hides it for null or empty.
        /// </summary>
        public void SetBadge(string text)
        {
            if (_badge == null)
                return;

            bool isShown = !string.IsNullOrEmpty(text);
            _badge.gameObject.SetActive(isShown);

            if (isShown)
                _badge.text = text;
        }

        /// <summary>
        /// Shows the button with this text and click action, or hides it for a null action.
        /// </summary>
        public void SetButton(string text, Action onClick)
        {
            if (_button == null)
                return;

            Listen();
            _onClick = onClick;
            _button.gameObject.SetActive(onClick != null);

            if (onClick != null && _buttonLabel != null)
                _buttonLabel.text = text;
        }

        private void Listen()
        {
            if (_isListening || _button == null)
                return;

            _isListening = true;
            _button.onClick.AddListener(() => _onClick?.Invoke());
        }
    }
}
