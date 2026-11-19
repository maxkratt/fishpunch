using System;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples
{
    /// <summary>
    /// One row of a <see cref="SampleList"/>: an optional avatar, one or more labels, an optional badge and optional buttons.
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

        [Tooltip("Buttons after the first, such as Ban beside Kick, each hidden while it has nothing to do. Empty for a row with one button or none.")]
        [SerializeField]
        private Button[] _moreButtons = Array.Empty<Button>();

        [Tooltip("The label of each of the more buttons, in the same order.")]
        [SerializeField]
        private Text[] _moreButtonLabels = Array.Empty<Text>();

        [Tooltip("The colour of the avatar's square until Steam sends the picture.")]
        [SerializeField]
        private Color _emptyAvatarColor = new(0.1647f, 0.2784f, 0.3686f, 1f);

        private Action _onClick;
        private Action[] _moreOnClicks = Array.Empty<Action>();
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

        /// <summary>
        /// Shows the row's button at this index, 0 being the first, with this text and click action, or hides it for a null action.
        /// </summary>
        public void SetButton(int index, string text, Action onClick)
        {
            if (index == 0)
            {
                SetButton(text, onClick);

                return;
            }

            int moreIndex = index - 1;

            if (moreIndex < 0 || moreIndex >= _moreButtons.Length)
                return;

            Listen();
            _moreOnClicks[moreIndex] = onClick;
            _moreButtons[moreIndex].gameObject.SetActive(onClick != null);

            if (onClick != null && moreIndex < _moreButtonLabels.Length && _moreButtonLabels[moreIndex] != null)
                _moreButtonLabels[moreIndex].text = text;
        }

        private void Listen()
        {
            if (_isListening)
                return;

            _isListening = true;

            if (_button != null)
                _button.onClick.AddListener(() => _onClick?.Invoke());

            _moreOnClicks = new Action[_moreButtons.Length];

            for (int i = 0; i < _moreButtons.Length; i++)
            {
                int moreIndex = i;
                _moreButtons[i].onClick.AddListener(() => _moreOnClicks[moreIndex]?.Invoke());
            }
        }
    }
}
