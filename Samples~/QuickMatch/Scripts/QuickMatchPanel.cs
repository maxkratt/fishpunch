using System.Collections.Generic;
using System.Threading.Tasks;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FishPunch.Samples.QuickMatch
{
    /// <summary>
    /// The matchmaking menu: one Find Match button that searches open lobbies at widening distances and joins the first with room, or
    /// creates an invisible lobby and waits. Once the lobby is full, every member loads the game scene, where the match starts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// No server runs while matchmaking, and this scene has no NetworkManager. Two players who search at the same moment both find nothing
    /// and both create a lobby, so a lone owner keeps searching and moves into any waiting lobby with a lower lobby ID, which only one of
    /// the two can do.
    /// </para>
    /// <para>
    /// The panel is a canvas in the scene; this script fills its texts, shows or hides its parts and listens to its buttons.
    /// </para>
    /// </remarks>
    public class QuickMatchPanel : MonoBehaviour
    {
        #region Serialized.
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("How many players start a match, this peer included.")]
        [Range(2, 16)]
        [SerializeField]
        private int _targetPlayerCount = 2;

        [Header("Panel")]
        [Tooltip("The status line under the title.")]
        [SerializeField]
        private Text _statusLabel;

        [Tooltip("The member count line, shown while waiting in a lobby.")]
        [SerializeField]
        private Text _playerCountLabel;

        [SerializeField]
        private Button _findMatchButton;

        [SerializeField]
        private Button _cancelButton;
        #endregion

        #region Private.
        private bool _isReady;
        private MatchState _matchState = MatchState.Idle;
        private Lobby? _lobby;
        private int _lobbyMemberCount;
        /// <summary>
        /// Counts matchmaking starts and cancels, so an async step that resumes after the player cancelled, and perhaps searched again,
        /// knows to stand down.
        /// </summary>
        private uint _matchCount;
        /// <summary>
        /// When a lone owner next looks for a lobby to merge into, or <see cref="NoMergeSearch"/>.
        /// </summary>
        private float _nextMergeSearchTime = NoMergeSearch;
        private bool _isMergeSearching;
        private string _statusText = "Press Find Match.";

        /// <summary>
        /// The distances searched, nearest first. Default is Steam's own, used when a query sets no distance filter.
        /// </summary>
        private static readonly LobbyDistance[] SearchDistances = { LobbyDistance.Close, LobbyDistance.Default, LobbyDistance.Far, LobbyDistance.Worldwide };

        /// <summary>
        /// The lobby data key marking a lobby as this sample's, since App ID 480 is shared by every developer testing on it.
        /// </summary>
        private const string SampleKey = "fishpunch_quick_match";
        private const string SampleValue = "1";
        /// <summary>
        /// The lobby data key holding the game version, so only matching builds meet.
        /// </summary>
        private const string VersionKey = "version";
        private const string StateKey = "state";
        /// <summary>
        /// The state of a lobby still waiting for players.
        /// </summary>
        private const string OpenState = "open";
        /// <summary>
        /// The state of a full lobby whose members are loading the game.
        /// </summary>
        private const string StartingState = "starting";
        private const float MinimumMergeDelaySeconds = 2f;
        private const float MaximumMergeDelaySeconds = 5f;
        private const float NoMergeSearch = -1f;
        #endregion

        private void Awake()
        {
            if (_steamBootstrap == null)
            {
                Debug.LogError($"[{nameof(QuickMatchPanel)}] needs its SteamBootstrap set.");
                enabled = false;

                return;
            }

            // Reaching the menu means any earlier match is over.
            QuickMatchSession.LobbyId = 0;

            _findMatchButton.onClick.AddListener(FindMatch);
            _cancelButton.onClick.AddListener(Cancel);

            // The bootstrap wakes first, so Steam is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized)
                return;

            _isReady = true;
            _steamBootstrap.SteamShutdownStarted += LeaveLobby;
            SteamMatchmaking.OnLobbyMemberJoined += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberLeave += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDisconnected += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyDataChanged += OnLobbyDataChanged;
        }

        /// <summary>
        /// Drops the subscriptions, and leaves the lobby unless the game scene is loading to play from it.
        /// </summary>
        private void OnDestroy()
        {
            if (!_isReady)
                return;

            _steamBootstrap.SteamShutdownStarted -= LeaveLobby;
            SteamMatchmaking.OnLobbyMemberJoined -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberLeave -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDisconnected -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyDataChanged -= OnLobbyDataChanged;

            if (_matchState != MatchState.Loading)
                LeaveLobby();
        }

        #region Panel.
        /// <summary>
        /// Copies the matchmaking state onto the panel, and starts a lone owner's merge search when its wait is over.
        /// </summary>
        private void Update()
        {
            if (!_isReady)
            {
                _statusLabel.text = "Steam is not running, so this peer cannot find a match.";
                SetActive(_playerCountLabel.gameObject, false);
                SetActive(_findMatchButton.gameObject, false);
                SetActive(_cancelButton.gameObject, false);

                return;
            }

            _statusLabel.text = _statusText;
            _playerCountLabel.text = $"PLAYERS {_lobbyMemberCount} / {_targetPlayerCount}";
            SetActive(_playerCountLabel.gameObject, _matchState == MatchState.Waiting);
            SetActive(_findMatchButton.gameObject, _matchState == MatchState.Idle);
            SetActive(_cancelButton.gameObject, _matchState is MatchState.Searching or MatchState.Waiting);

            if (_matchState == MatchState.Waiting && _nextMergeSearchTime != NoMergeSearch && Time.unscaledTime >= _nextMergeSearchTime)
            {
                _nextMergeSearchTime = NoMergeSearch;
                SearchForMerge();
            }
        }

        private static void SetActive(GameObject gameObject, bool isActive)
        {
            if (gameObject.activeSelf != isActive)
                gameObject.SetActive(isActive);
        }
        #endregion

        #region Matchmaking.
        /// <summary>
        /// Searches each distance in turn and joins the first open lobby that takes this peer, or creates a lobby once the widest search
        /// found none.
        /// </summary>
        private async void FindMatch()
        {
            uint matchCount = ++_matchCount;
            _matchState = MatchState.Searching;
            _statusText = "Searching for a match.";

            foreach (LobbyDistance distance in SearchDistances)
            {
                // Facepunch answers null both when nothing matched and when the request failed.
                Lobby[] lobbies = await CreateLobbyQuery(distance).RequestAsync();

                if (IsStale(matchCount))
                    return;

                Debug.Log($"[{nameof(QuickMatchPanel)}] a [{distance}] search found [{lobbies?.Length ?? 0}] lobbies.");

                if (lobbies is not null && await TryJoinAny(lobbies, matchCount))
                    return;

                if (IsStale(matchCount))
                    return;
            }

            await CreateLobbyAndWait(matchCount);
        }

        /// <summary>
        /// Stops matchmaking and leaves any lobby.
        /// </summary>
        private void Cancel()
        {
            _matchCount++;
            _matchState = MatchState.Idle;
            _nextMergeSearchTime = NoMergeSearch;
            LeaveLobby();
            _statusText = "Cancelled.";
        }

        /// <summary>
        /// Lobbies of this sample and version that are open and have a free slot, at a distance.
        /// </summary>
        private static LobbyQuery CreateLobbyQuery(LobbyDistance distance)
        {
            LobbyQuery lobbyQuery = SteamMatchmaking.LobbyList
                .WithKeyValue(SampleKey, SampleValue)
                .WithKeyValue(VersionKey, Application.version)
                .WithKeyValue(StateKey, OpenState)
                .WithSlotsAvailable(1);

            // Steam's default distance applies when no distance filter is set, so Default adds none.
            return distance switch
            {
                LobbyDistance.Close => lobbyQuery.FilterDistanceClose(),
                LobbyDistance.Far => lobbyQuery.FilterDistanceFar(),
                LobbyDistance.Worldwide => lobbyQuery.FilterDistanceWorldwide(),
                _ => lobbyQuery
            };
        }

        /// <summary>
        /// Tries each lobby in turn until one takes this peer.
        /// </summary>
        /// <returns>True when this peer entered one, or when matchmaking was cancelled meanwhile, so the caller stops either way.</returns>
        private async Task<bool> TryJoinAny(IEnumerable<Lobby> lobbies, uint matchCount)
        {
            foreach (Lobby lobby in lobbies)
            {
                _statusText = "Joining a match.";
                RoomEnter roomEnter = await lobby.Join();

                if (IsStale(matchCount))
                {
                    if (roomEnter == RoomEnter.Success)
                        lobby.Leave();

                    return true;
                }

                if (roomEnter == RoomEnter.Success)
                {
                    EnterLobby(lobby);

                    return true;
                }

                // Full, closed or gone since the search: a lobby that starts its match stops being joinable.
                Debug.Log($"[{nameof(QuickMatchPanel)}] could not enter lobby [{lobby.Id.Value}]: [{roomEnter}].");
            }

            return false;
        }

        /// <summary>
        /// Creates an invisible lobby marked open for this sample's searches, and waits in it.
        /// </summary>
        /// <remarks>Steam's searches return an invisible lobby, but friends lists do not show it.</remarks>
        private async Task CreateLobbyAndWait(uint matchCount)
        {
            _statusText = "Creating a lobby.";
            Lobby? createdLobby = await SteamMatchmaking.CreateLobbyAsync(_targetPlayerCount);

            if (IsStale(matchCount))
            {
                createdLobby?.Leave();

                return;
            }

            if (createdLobby is not Lobby lobby)
            {
                _matchState = MatchState.Idle;
                _statusText = "Steam refused the lobby. Try again.";

                return;
            }

            lobby.SetInvisible();
            lobby.SetData(SampleKey, SampleValue);
            lobby.SetData(VersionKey, Application.version);
            lobby.SetData(StateKey, OpenState);
            lobby.SetJoinable(true);
            Debug.Log($"[{nameof(QuickMatchPanel)}] created lobby [{lobby.Id.Value}].");

            EnterLobby(lobby);
        }

        private void EnterLobby(Lobby lobby)
        {
            _lobby = lobby;
            _matchState = MatchState.Waiting;
            ReadLobby();
        }

        /// <summary>
        /// Rereads the lobby: loads the game if it is starting, starts it if this peer owns it and it is full, and otherwise keeps a lone
        /// owner looking for a lobby to merge into.
        /// </summary>
        /// <remarks>The owner is read every time because Steam hands the lobby on when its owner leaves.</remarks>
        private void ReadLobby()
        {
            if (_lobby is not Lobby lobby)
                return;

            if (lobby.GetData(StateKey) == StartingState)
            {
                LoadGame(lobby);

                return;
            }

            bool isOwner = lobby.IsOwnedBy(SteamClient.SteamId);
            _lobbyMemberCount = lobby.MemberCount;

            if (isOwner && _lobbyMemberCount >= _targetPlayerCount)
            {
                _nextMergeSearchTime = NoMergeSearch;
                lobby.SetJoinable(false);
                lobby.SetData(QuickMatchSession.HostKey, SteamClient.SteamId.Value.ToString());

                // Set last: this is the value every member, this one included, loads the game on.
                lobby.SetData(StateKey, StartingState);

                return;
            }

            if (isOwner && _lobbyMemberCount == 1)
            {
                if (_nextMergeSearchTime == NoMergeSearch && !_isMergeSearching)
                    _nextMergeSearchTime = Time.unscaledTime + Random.Range(MinimumMergeDelaySeconds, MaximumMergeDelaySeconds);
            }
            else
            {
                _nextMergeSearchTime = NoMergeSearch;
            }

            _statusText = "Waiting for players.";
        }

        /// <summary>
        /// Looks for another waiting lobby, and moves a still lone owner into one with a lower lobby ID, or waits to look again.
        /// </summary>
        /// <remarks>Of two lone owners who find each other, only the one with the higher lobby ID moves, so they never swap.</remarks>
        private async void SearchForMerge()
        {
            if (_lobby is not Lobby ownLobby)
                return;

            uint matchCount = _matchCount;
            _isMergeSearching = true;
            Lobby[] lobbies = await CreateLobbyQuery(LobbyDistance.Worldwide).RequestAsync();
            _isMergeSearching = false;

            if (IsStale(matchCount) || _matchState != MatchState.Waiting || !IsCurrentLobby(ownLobby))
                return;

            // Someone joined during the search, and the lobby's own events have taken over.
            if (ownLobby.MemberCount != 1)
                return;

            List<Lobby> lowerLobbies = new();

            if (lobbies is not null)
            {
                foreach (Lobby lobby in lobbies)
                {
                    if (lobby.Id.Value < ownLobby.Id.Value)
                        lowerLobbies.Add(lobby);
                }
            }

            if (lowerLobbies.Count == 0)
            {
                ReadLobby();

                return;
            }

            Debug.Log($"[{nameof(QuickMatchPanel)}] is leaving lobby [{ownLobby.Id.Value}] to merge into one of [{lowerLobbies.Count}].");
            LeaveLobby();
            _matchState = MatchState.Searching;

            if (await TryJoinAny(lowerLobbies, matchCount) || IsStale(matchCount))
                return;

            // Every one of them filled or started meanwhile.
            await CreateLobbyAndWait(matchCount);
        }

        /// <summary>
        /// Carries the lobby across the scene load and loads the game. A scene load does not take this peer out of the lobby.
        /// </summary>
        private void LoadGame(Lobby lobby)
        {
            _matchState = MatchState.Loading;
            _nextMergeSearchTime = NoMergeSearch;
            _statusText = "Starting the match.";

            QuickMatchSession.LobbyId = lobby.Id.Value;
            SceneManager.LoadScene(QuickMatchSession.GameSceneName);
        }

        private void LeaveLobby()
        {
            if (_lobby is Lobby lobby && SteamClient.IsValid)
                lobby.Leave();

            _lobby = null;
            _lobbyMemberCount = 0;
        }

        private bool IsStale(uint matchCount) => this == null || matchCount != _matchCount;

        private bool IsCurrentLobby(Lobby lobby) => _lobby is Lobby currentLobby && currentLobby.Id.Value == lobby.Id.Value;
        #endregion

        #region Steam events.
        private void OnLobbyMemberChanged(Lobby lobby, Friend friend)
        {
            if (_matchState == MatchState.Waiting && IsCurrentLobby(lobby))
                ReadLobby();
        }

        /// <summary>
        /// Rereads the lobby when its data changes, which is how every member learns the match is starting.
        /// </summary>
        private void OnLobbyDataChanged(Lobby lobby)
        {
            if (_matchState == MatchState.Waiting && IsCurrentLobby(lobby))
                ReadLobby();
        }
        #endregion

        #region Types.
        private enum MatchState : byte
        {
            /// <summary>
            /// Not matchmaking.
            /// </summary>
            Idle,
            /// <summary>
            /// Searching for, joining or creating a lobby.
            /// </summary>
            Searching,
            /// <summary>
            /// In a lobby that is waiting for players.
            /// </summary>
            Waiting,
            /// <summary>
            /// Loading the game scene.
            /// </summary>
            Loading
        }

        private enum LobbyDistance : byte
        {
            Close,
            Default,
            Far,
            Worldwide
        }
        #endregion
    }
}
