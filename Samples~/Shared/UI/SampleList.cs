using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples
{
    /// <summary>
    /// A framed list with a header line and a scroll view of rows, copied from a hidden template row. It grows with its rows up to
    /// its visible row count, then scrolls.
    /// </summary>
    public class SampleList : MonoBehaviour
    {
        [SerializeField]
        private Text _headerLabel;

        [Tooltip("The scroll view, sized to the rows up to the visible row count.")]
        [SerializeField]
        private LayoutElement _viewport;

        [Tooltip("Where rows are added.")]
        [SerializeField]
        private RectTransform _content;

        [Tooltip("An inactive row copied for each entry.")]
        [SerializeField]
        private SampleListRow _rowTemplate;

        [Tooltip("Most rows shown before the list scrolls.")]
        [Min(1)]
        [SerializeField]
        private int _visibleRowCount = 6;

        [Tooltip("Hides the whole list, frame and header included, while it has no rows.")]
        [SerializeField]
        private bool _isHiddenWhenEmpty = true;

        private readonly List<SampleListRow> _rows = new();
        private int _count = -1;

        /// <summary>
        /// How many rows the list shows.
        /// </summary>
        public int Count => Mathf.Max(0, _count);

        /// <summary>
        /// Sets the header line's text.
        /// </summary>
        public void SetHeader(string text) => _headerLabel.text = text;

        /// <summary>
        /// Shows this many rows, copying the template for any the list does not have yet. Fill them with <see cref="GetRow"/>.
        /// </summary>
        public void SetCount(int count)
        {
            count = Mathf.Max(0, count);

            if (_rowTemplate.gameObject.activeSelf)
                _rowTemplate.gameObject.SetActive(false);

            while (_rows.Count < count)
                _rows.Add(Instantiate(_rowTemplate, _content));

            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].gameObject.activeSelf != i < count)
                    _rows[i].gameObject.SetActive(i < count);
            }

            if (_isHiddenWhenEmpty && gameObject.activeSelf != count > 0)
                gameObject.SetActive(count > 0);

            if (count == _count)
                return;

            _count = count;
            _viewport.preferredHeight = RowHeight * Mathf.Min(count, _visibleRowCount);
        }

        /// <summary>
        /// The row at this index, below the count last passed to <see cref="SetCount"/>.
        /// </summary>
        public SampleListRow GetRow(int index) => _rows[index];

        private float RowHeight
        {
            get
            {
                // The template is inactive, so no layout pass has sized it; its layout element says how tall a row is.
                LayoutElement layoutElement = _rowTemplate.GetComponent<LayoutElement>();

                return layoutElement != null && layoutElement.preferredHeight > 0f ? layoutElement.preferredHeight : ((RectTransform)_rowTemplate.transform).rect.height;
            }
        }
    }
}
