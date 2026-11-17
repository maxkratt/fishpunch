using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace FishPunch.Samples.LobbyBrowserUGUI
{
    /// <summary>
    /// One row of the lobby list: its name, member count, ping and Join button.
    /// </summary>
    public class LobbyBrowserRow : MonoBehaviour
    {
        [SerializeField]
        private Text _nameLabel;

        [SerializeField]
        private Text _membersLabel;

        [SerializeField]
        private Text _pingLabel;

        [SerializeField]
        private Button _joinButton;

        /// <summary>
        /// Fills the row and sets what its Join button does.
        /// </summary>
        public void Show(string lobbyName, string membersText, string pingText, UnityAction onJoin)
        {
            _nameLabel.text = lobbyName;
            _membersLabel.text = membersText;
            _pingLabel.text = pingText;
            _joinButton.onClick.RemoveAllListeners();
            _joinButton.onClick.AddListener(onJoin);
        }
    }
}
