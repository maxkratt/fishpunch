using System;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples
{
    /// <summary>
    /// A row of toggles in one toggle group, drawn as tabs: one is always picked, and its label turns white.
    /// </summary>
    public class SampleTabs : MonoBehaviour
    {
        [Tooltip("One toggle per tab, in order.")]
        [SerializeField]
        private Toggle[] _toggles = Array.Empty<Toggle>();

        [Tooltip("The label of each tab, in the same order, recoloured when its tab is picked.")]
        [SerializeField]
        private Text[] _labels = Array.Empty<Text>();

        [SerializeField]
        private Color _labelColor = new(0.7216f, 0.7686f, 0.8118f, 1f);

        [SerializeField]
        private Color _selectedLabelColor = Color.white;

        /// <summary>
        /// Raised with the tab's index when the player picks a tab. Setting <see cref="Selected"/> does not raise it.
        /// </summary>
        public event Action<int> SelectedChanged;

        private int _selected;
        private bool _isListening;

        /// <summary>
        /// The index of the picked tab.
        /// </summary>
        public int Selected
        {
            get => _selected;
            set
            {
                _selected = Mathf.Clamp(value, 0, Mathf.Max(0, _toggles.Length - 1));

                for (int i = 0; i < _toggles.Length; i++)
                    _toggles[i].SetIsOnWithoutNotify(i == _selected);

                RefreshLabels();
            }
        }

        private void Awake()
        {
            if (_isListening)
                return;

            _isListening = true;

            for (int i = 0; i < _toggles.Length; i++)
            {
                int index = i;
                _toggles[i].onValueChanged.AddListener(isOn => OnToggleChanged(index, isOn));
            }

            RefreshLabels();
        }

        private void OnToggleChanged(int index, bool isOn)
        {
            if (isOn && index != _selected)
            {
                _selected = index;
                SelectedChanged?.Invoke(index);
            }

            RefreshLabels();
        }

        private void RefreshLabels()
        {
            for (int i = 0; i < _labels.Length && i < _toggles.Length; i++)
                _labels[i].color = i == _selected ? _selectedLabelColor : _labelColor;
        }
    }
}
