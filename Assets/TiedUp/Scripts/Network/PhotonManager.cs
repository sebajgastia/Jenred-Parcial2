using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// conexion con Photon: lobby, salas, cambio de escena y reconexion
public class PhotonManager : MonoBehaviourPunCallbacks
{
    public static PhotonManager Instance { get; private set; }

    [Header("Room Options")]
    [Tooltip("Milisegundos que Photon guarda el lugar de un jugador que se desconecto (Soft Disconnect).")]
    public int playerTtl = 20000;
    [Tooltip("Milisegundos que la sala sigue viva cuando queda vacia.")]
    public int emptyRoomTtl = 0;

    [Header("Reconexion")]
    public int maxRejoinAttempts = 5;
    public float secondsBetweenRejoinAttempts = 2f;

    // eventos para que la UI se entere de los cambios
    public event Action OnLobbyReady;
    public event Action OnRoom;
    public event Action OnRoomLeft;
    public event Action OnRoomListChanged;
    public event Action OnPlayersChanged;
    public event Action OnRoomPropsChanged;
    public event Action<Func<string>> OnStatus;

    private readonly Dictionary<string, RoomInfo> cachedRoomList = new Dictionary<string, RoomInfo>();
    public Dictionary<string, RoomInfo> CachedRoomList { get { return cachedRoomList; } }

    public Func<string> LastStatus { get; private set; }
    public bool IsRejoining { get; private set; }

    private int rejoinAttempts;
    private bool leavingOnPurpose;
    private Func<string> roomExitNotice;
    private const string AutomaticRoomHostKey = "autoRoomHost";
    private int? pendingLevelIndex;
    private MatchCheckpoint pendingInitialCheckpoint;
    private float transitionRequestedAt;
    public bool IsTransitionPending => pendingLevelIndex.HasValue;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        // este objeto pasa de escena en escena
        DontDestroyOnLoad(gameObject);

        LevelResult.Register();

        // el master cambia de escena y todos lo siguen
        PhotonNetwork.AutomaticallySyncScene = true;

        // 30 envios por segundo, 20 para OnPhotonSerializeView
        PhotonNetwork.SendRate = 30;
        PhotonNetwork.SerializationRate = 20;

        PhotonNetwork.NickName = SaveSystem.Data.Nickname;

        if (!PhotonNetwork.IsConnected)
        {
            SetStatus("Network", "connection.connecting");

            if (PhotonNetwork.AuthValues == null)
                // id propio para poder reconectarse a la misma sala
                PhotonNetwork.AuthValues = new AuthenticationValues(Guid.NewGuid().ToString("N"));
            PhotonNetwork.GameVersion = "6";
            PhotonNetwork.ConnectUsingSettings();
        }
    }

    public override void OnConnectedToMaster()
    {
        Debug.Log("Connected to Server");

        if (IsRejoining) return;

        SetStatus("Network", "connection.joining_lobby");
        PhotonNetwork.JoinLobby();
    }

    public override void OnJoinedLobby()
    {
        cachedRoomList.Clear();
        SetStatus(roomExitNotice ?? (() => LocalizedUi.Text("Network", "connection.in_lobby")));
        roomExitNotice = null;
        if (OnLobbyReady != null) OnLobbyReady();
    }

    // la lista de salas llega por partes, se guarda en un diccionario
    public override void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        print("Room List: " + roomList.Count);
        UpdateCachedRoomList(roomList);
        if (OnRoomListChanged != null) OnRoomListChanged();
    }

    private void UpdateCachedRoomList(List<RoomInfo> roomList)
    {
        foreach (RoomInfo info in roomList)
        {
            if (info.RemovedFromList)
            {
                cachedRoomList.Remove(info.Name);
            }
            else
            {
                cachedRoomList[info.Name] = info;
            }
        }
    }

    // opciones de la sala: maximo de jugadores y PlayerTtl para la reconexion
    private RoomOptions BuildRoomOptions(bool automaticName)
    {
        RoomOptions roomOptions = new RoomOptions();
        roomOptions.IsVisible = true;
        roomOptions.IsOpen = true;
        roomOptions.MaxPlayers = NetKeys.MAX_PLAYERS;
        roomOptions.PlayerTtl = playerTtl;
        roomOptions.EmptyRoomTtl = emptyRoomTtl;
        roomOptions.BroadcastPropsChangeToAll = true;
        roomOptions.CustomRoomProperties = new Hashtable
        {
            { NetKeys.LEVEL_KEY, -1 },
            { NetKeys.LEVEL_MASK_KEY, LiveOpsManager.AllLevelsMask() }
        };

        if (automaticName) roomOptions.CustomRoomProperties[AutomaticRoomHostKey] = PhotonNetwork.NickName;
        roomOptions.CustomRoomPropertiesForLobby = new[] { NetKeys.LEVEL_KEY, AutomaticRoomHostKey };
        return roomOptions;
    }

    public void CreateRoom(string roomName)
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        bool automaticName = string.IsNullOrEmpty(roomName);
        if (automaticName) roomName = "Sala de " + PhotonNetwork.NickName;
        SetStatus("Network", "room.creating");
        PhotonNetwork.CreateRoom(roomName, BuildRoomOptions(automaticName), TypedLobby.Default);
    }

    public void JoinRoom(RoomInfo room)
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        SetStatus("Network", "room.joining", "roomName", (Func<string>)(() => DisplayRoomName(room)));
        PhotonNetwork.JoinRoom(room.Name);
    }

    public void QuickPlay()
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        SetStatus("Network", "room.searching");
        // entra a una sala al azar o crea una
        PhotonNetwork.JoinRandomOrCreateRoom(roomName: "Sala de " + PhotonNetwork.NickName, roomOptions: BuildRoomOptions(true));
    }

    public void LeaveRoom()
    {
        TryLeaveRoom();
    }

    public void LeaveIncompleteGame()
    {
        if (!TryLeaveRoom()) return;
        roomExitNotice = () => LocalizedUi.Text("Gameplay", "team.insufficient");
        SetStatus(roomExitNotice);
    }

    private bool TryLeaveRoom()
    {
        if (!PhotonNetwork.InRoom || leavingOnPurpose) return false;

        leavingOnPurpose = PhotonNetwork.LeaveRoom(false);
        return leavingOnPurpose;
    }

    public void SetNickname(string nickname)
    {
        nickname = (nickname ?? "").Trim();

        if (nickname.Length == 0 || !PhotonNetwork.InLobby) return;
        bool saved = SaveSystem.SelectNickname(nickname);
        PhotonNetwork.NickName = nickname;
        if (saved) SetStatus("Menu", "profile.active", "nickname", nickname);
        else SetStatus("SaveSystem", "profile.write_failed");
    }

    public override void OnJoinedRoom()
    {
        string roomName = PhotonNetwork.CurrentRoom.Name;
        int playerCount = PhotonNetwork.CurrentRoom.PlayerCount;
        Debug.Log("Joined Room: " + roomName + ", PlayerCount:" + playerCount);

        IsRejoining = false;
        rejoinAttempts = 0;
        leavingOnPurpose = false;
        roomExitNotice = null;
        if (RejectDuplicateLocalNickname()) return;

        Room joinedRoom = PhotonNetwork.CurrentRoom;
        SetStatus("Network", "room.joined", "roomName", (Func<string>)(() => DisplayRoomName(joinedRoom)));
        string avatarId = PlayerPrefs.GetString(SaveSystem.AvatarPreferenceKey, "rana");

        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable
        {
            { NetKeys.AVATAR_KEY, avatarId }
        });
        SaveConfirmedCheckpoint();
        AssignSlots();
        if (OnRoom != null) OnRoom();
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    public override void OnLeftRoom()
    {
        pendingLevelIndex = null;
        pendingInitialCheckpoint = null;
        if (OnRoomLeft != null) OnRoomLeft();

        if (leavingOnPurpose && SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE)
        {
            SceneManager.LoadScene(NetKeys.MENU_SCENE);
        }
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        Debug.LogWarning("Photon room error: " + returnCode + " " + message);
        SetStatus("Network", "room.create_failed");
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        if (IsRejoining)
        {
            Debug.LogWarning("Rejoin failed: " + returnCode + " " + message);
            GiveUpRejoin("connection.rejoin_failed");
            return;
        }
        Debug.LogWarning("Photon room error: " + returnCode + " " + message);
        SetStatus("Network", "room.join_failed");
    }

    public override void OnJoinRandomFailed(short returnCode, string message)
    {
        Debug.LogWarning("Photon room error: " + returnCode + " " + message);
        SetStatus("Network", "room.not_found");
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (RejectDuplicateLocalNickname()) return;
        AssignSlots();
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        AssignSlots();
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    public override void OnPlayerPropertiesUpdate(Player targetPlayer, Hashtable changedProps)
    {
        if (RejectDuplicateLocalNickname()) return;
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    // no se permiten nicknames repetidos (se usan para guardar la partida)
    private bool RejectDuplicateLocalNickname()
    {
        if (!PhotonNetwork.InRoom || RoomProps.GetInt(NetKeys.LEVEL_KEY, -1) != -1) return false;
        Player local = PhotonNetwork.LocalPlayer;
        string localName = SaveSystem.SaveNicknameKey(local.NickName);
        foreach (Player player in PhotonNetwork.PlayerList)
        {
            if (player.ActorNumber >= local.ActorNumber ||
                !string.Equals(SaveSystem.SaveNicknameKey(player.NickName), localName, StringComparison.OrdinalIgnoreCase)) continue;
            if (TryLeaveRoom())
            {
                roomExitNotice = () => LocalizedUi.Text("Network", "room.duplicate_nickname");
                SetStatus(roomExitNotice);
            }
            return true;
        }
        return false;
    }

    // si cambia el nivel, el master carga la escena
    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (propertiesThatChanged.ContainsKey(NetKeys.LEVEL_RESULT_KEY)) SaveConfirmedCheckpoint();
        if (propertiesThatChanged.ContainsKey(NetKeys.LEVEL_KEY)) LoadConfirmedTransition();
        if (OnRoomPropsChanged != null) OnRoomPropsChanged();
    }

    // si se va el master, otro toma su lugar
    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            pendingLevelIndex = null;
            pendingInitialCheckpoint = null;
        }
        else LoadConfirmedTransition();

        Debug.Log("Nuevo Master Client: " + newMasterClient.NickName);
        AssignSlots();
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    // el master le da a cada jugador un slot (color) libre
    private void AssignSlots()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;

        Player[] players = PhotonNetwork.PlayerList;
        bool[] used = new bool[NetKeys.MAX_PLAYERS];
        List<Player> pending = new List<Player>();

        foreach (Player p in players)
        {
            object value;
            int slot = -1;
            if (p.CustomProperties.TryGetValue(NetKeys.SLOT_KEY, out value) && value is int) slot = (int)value;

            if (slot >= 0 && slot < players.Length && slot < NetKeys.MAX_PLAYERS && !used[slot]) used[slot] = true;
            else pending.Add(p);
        }

        foreach (Player p in pending)
        {
            for (int i = 0; i < NetKeys.MAX_PLAYERS; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                p.SetCustomProperties(new Hashtable { { NetKeys.SLOT_KEY, i } });
                break;
            }
        }
    }

    // solo el master empieza la partida
    public void StartGame()
    {
        if (!CanStartFromMenu()) return;

        int first = LiveOpsManager.NextEnabledLevel(-1);
        if (first < 0)
        {
            SetStatus("Lobby", "liveops.no_levels");
            return;
        }

        var roster = new List<CheckpointPlayer>();
        foreach (Player player in PhotonNetwork.PlayerList)
        {
            if (player.IsInactive) continue;
            roster.Add(new CheckpointPlayer { Nickname = player.NickName.Trim() });
        }

        var checkpoint = new MatchCheckpoint
        {
            MatchId = Guid.NewGuid().ToString("N"),
            Players = roster.ToArray(),
            PendingLevel = first
        };
        if (!checkpoint.IsValid() || !checkpoint.TryGetNicknameKeys(out _))
        {
            SetStatus("SaveSystem", "game.prepare_failed");
            return;
        }
        if (!RequestTransition(first, checkpoint, true))
            SetStatus("Network", "game.start_failed");
    }

    // hacen falta jugadores minimos y nicknames distintos
    private bool CanStartFromMenu()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || IsTransitionPending ||
            SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE) return false;
        if (RoomProps.ActivePlayerCount() < NetKeys.MIN_PLAYERS || !SaveSystem.HasPersistentIdentity)
        {
            SetStatus("Network", "game.start_requirements", "minimumPlayers", NetKeys.MIN_PLAYERS);
            return false;
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Player player in PhotonNetwork.PlayerList)
        {
            string name = SaveSystem.SaveNicknameKey(player.NickName);
            if (name.Length != 0 && names.Add(name)) continue;
            SetStatus("Network", "room.distinct_nicknames");
            return false;
        }
        return true;
    }

    public void ContinueGame(string matchId)
    {
        if (!CanStartFromMenu()) return;
        if (!CheckpointStore.TryLoad(matchId, out MatchCheckpoint checkpoint))
        {
            SetStatus("SaveSystem", "game.read_failed");
            return;
        }
        if (checkpoint.Finished)
        {
            SetStatus("SaveSystem", "game.no_pending");
            return;
        }
        if (!LiveOpsManager.IsLevelEnabled(checkpoint.PendingLevel))
        {
            SetStatus("SaveSystem", "game.level_disabled");
            return;
        }
        if (!MatchesCheckpointRoster(checkpoint))
        {
            SetStatus("SaveSystem", "game.team_required");
            return;
        }
        if (!RequestTransition(checkpoint.PendingLevel, checkpoint))
            SetStatus("SaveSystem", "game.continue_failed");
    }

    public bool MatchesCheckpointRoster(MatchCheckpoint checkpoint)
    {
        if (!checkpoint.TryGetNicknameKeys(out HashSet<string> expected)) return false;
        foreach (Player player in PhotonNetwork.PlayerList)
        {
            if (player.IsInactive || !expected.Remove(SaveSystem.SaveNicknameKey(player.NickName))) return false;
        }
        return expected.Count == 0;
    }

    public bool GoToLevel(int levelIndex)
    {
        if (levelIndex < 0 || levelIndex >= NetKeys.LEVEL_SCENES.Length) return false;
        return RequestTransition(levelIndex);
    }

    public bool ReturnToMenu()
    {
        return RequestTransition(-1);
    }

    // el master escribe el nivel en la sala y cuando se confirma carga la escena
    private bool RequestTransition(int levelIndex, MatchCheckpoint checkpoint = null, bool saveInitial = false)
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient ||
            !PhotonNetwork.IsMessageQueueRunning || pendingLevelIndex.HasValue) return false;

        string destination = levelIndex < 0 ? NetKeys.MENU_SCENE : NetKeys.LEVEL_SCENES[levelIndex];
        string activeScene = SceneManager.GetActiveScene().name;
        int roomLevel = RoomProps.GetInt(NetKeys.LEVEL_KEY, -2);
        if (destination == activeScene || roomLevel == levelIndex || !Application.CanStreamedLevelBeLoaded(destination))
        {
                return false;
        }

        Hashtable props = new Hashtable
        {
            { NetKeys.LEVEL_KEY, levelIndex },
            { NetKeys.START_TIME_KEY, -1.0 },
            { NetKeys.LEVEL_RESULT_KEY, null },
            { NetKeys.ADVANCE_AT_KEY, -1.0 },
            { NetKeys.TEAM_PAUSE_AT_KEY, -1.0 },
            { NetKeys.TEAM_PAUSED_TIME_KEY, 0.0 },
            { NetKeys.NEXT_LEVEL_KEY, null },
            { NetKeys.DOORS_KEY, 0 },
            { NetKeys.BUTTONS_KEY, 0 },
            { NetKeys.KEYS_KEY, 0 },
            { NetKeys.DEATHS_KEY, 0 }
        };
        if (checkpoint != null)
        {
            props[NetKeys.MATCH_ID_KEY] = checkpoint.MatchId;
            props[NetKeys.CHECKPOINT_HOST_KEY] = SaveSystem.Data.PlayerId;
            props[NetKeys.MATCH_COMPLETED_MASK_KEY] = checkpoint.CompletedLevelsMask;
            props[NetKeys.MATCH_LEVELS_KEY] = checkpoint.CompletedCount;
            props[NetKeys.MATCH_TIME_KEY] = checkpoint.TotalTime;
            props[NetKeys.MATCH_DEATHS_KEY] = checkpoint.TotalDeaths;
        }
        var expected = new Hashtable { { NetKeys.LEVEL_KEY, roomLevel } };
        if (!PhotonNetwork.CurrentRoom.SetCustomProperties(props, expected))
        {
            return false;
        }

        pendingLevelIndex = levelIndex;
        pendingInitialCheckpoint = saveInitial ? checkpoint : null;
        transitionRequestedAt = Time.realtimeSinceStartup;
        if (activeScene == NetKeys.MENU_SCENE)
        {
            PhotonNetwork.CurrentRoom.IsOpen = false;
            PhotonNetwork.CurrentRoom.IsVisible = false;
        }

        return true;
    }

    // LoadLevel sincroniza la escena para todos los jugadores
    private void LoadConfirmedTransition()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || !PhotonNetwork.IsMessageQueueRunning) return;
        int levelIndex = RoomProps.GetInt(NetKeys.LEVEL_KEY, -2);
        if (levelIndex < -1 || levelIndex >= NetKeys.LEVEL_SCENES.Length ||
            (pendingLevelIndex.HasValue && pendingLevelIndex.Value != levelIndex) ||
            RoomProps.GetDouble(NetKeys.START_TIME_KEY, 0) != -1) return;
        string destination = levelIndex < 0 ? NetKeys.MENU_SCENE : NetKeys.LEVEL_SCENES[levelIndex];
        if (destination == SceneManager.GetActiveScene().name || !Application.CanStreamedLevelBeLoaded(destination)) return;

        if (pendingInitialCheckpoint != null &&
            pendingInitialCheckpoint.MatchId == RoomProps.GetString(NetKeys.MATCH_ID_KEY))
        {
            SaveCheckpoint(pendingInitialCheckpoint);
        }
        pendingInitialCheckpoint = null;
        pendingLevelIndex = null;

        if (RoomProps.GetString(NetKeys.PUN_SCENE_KEY) != destination) PhotonNetwork.DestroyAll();
        if (levelIndex < 0)
        {
            PhotonNetwork.CurrentRoom.IsOpen = true;
            PhotonNetwork.CurrentRoom.IsVisible = true;
        }

        PhotonNetwork.LoadLevel(destination);
    }

    // si la transicion no se confirma en 5 segundos se cancela
    private void Update()
    {
        if (!IsTransitionPending || Time.realtimeSinceStartup - transitionRequestedAt < 5f) return;
        LoadConfirmedTransition();
        if (!IsTransitionPending) return;
        pendingLevelIndex = null;
        if (PhotonNetwork.IsMasterClient && PhotonNetwork.InRoom &&
            SceneManager.GetActiveScene().name == NetKeys.MENU_SCENE &&
            RoomProps.GetInt(NetKeys.LEVEL_KEY, -2) == -1)
        {
            PhotonNetwork.CurrentRoom.IsOpen = true;
            PhotonNetwork.CurrentRoom.IsVisible = true;
        }
        SetStatus("Network", "game.transition_timeout");
    }

    // el que creo la partida guarda el progreso en su disco
    private void SaveConfirmedCheckpoint()
    {
        if (RoomProps.GetString(NetKeys.CHECKPOINT_HOST_KEY) != SaveSystem.Data.PlayerId ||
            !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(NetKeys.LEVEL_RESULT_KEY, out object value) ||
            !(value is LevelResult result)) return;
        string matchId = RoomProps.GetString(NetKeys.MATCH_ID_KEY);
        if (!CheckpointStore.TryLoad(matchId, out MatchCheckpoint checkpoint))
        {
            SetStatus("SaveSystem", "game.read_failed");
            return;
        }
        if (checkpoint == null || checkpoint.Finished || checkpoint.PendingLevel > result.LevelIndex ||
            checkpoint.MatchId != matchId) return;

        checkpoint.PendingLevel = RoomProps.GetInt(NetKeys.NEXT_LEVEL_KEY, -2);
        checkpoint.Finished = checkpoint.PendingLevel == -1;
        checkpoint.CompletedLevelsMask = RoomProps.GetInt(NetKeys.MATCH_COMPLETED_MASK_KEY, 0);
        checkpoint.TotalTime = RoomProps.GetDouble(NetKeys.MATCH_TIME_KEY, 0);
        checkpoint.TotalDeaths = RoomProps.GetInt(NetKeys.MATCH_DEATHS_KEY, 0);
        SaveCheckpoint(checkpoint);
    }

    private void SaveCheckpoint(MatchCheckpoint checkpoint)
    {
        if (!CheckpointStore.TrySave(checkpoint))
            SetStatus("SaveSystem", "game.write_failed");
    }

    // si se cae en plena partida se intenta volver a la sala
    public override void OnDisconnected(DisconnectCause cause)
    {
        pendingLevelIndex = null;
        pendingInitialCheckpoint = null;

        bool wasInGame = SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE;

        if (cause == DisconnectCause.DisconnectByClientLogic || leavingOnPurpose || !wasInGame)
        {
            IsRejoining = false;
            SetStatus("Network", "connection.disconnected");
            StartCoroutine(ReconnectFromScratch());
            return;
        }

        if (rejoinAttempts < maxRejoinAttempts)
        {
            StartCoroutine(TryRejoin());
        }
        else
        {
            GiveUpRejoin("connection.reconnect_failed");
        }
    }

    // ReconnectAndRejoin vuelve a la sala si no vencio el PlayerTtl
    private IEnumerator TryRejoin()
    {
        IsRejoining = true;
        rejoinAttempts++;
        SetStatus("Network", "connection.reconnect_attempt", "attempt", rejoinAttempts, "maxAttempts", maxRejoinAttempts);

        yield return new WaitForSecondsRealtime(secondsBetweenRejoinAttempts);

        if (!PhotonNetwork.ReconnectAndRejoin())
        {
            if (rejoinAttempts < maxRejoinAttempts) StartCoroutine(TryRejoin());
            else GiveUpRejoin("connection.reconnect_failed");
        }
    }

    // despues de varios intentos fallidos vuelve al menu
    private void GiveUpRejoin(string reason)
    {
        IsRejoining = false;
        rejoinAttempts = 0;
        SetStatus("Network", reason);
        if (SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE)
        {
            SceneManager.LoadScene(NetKeys.MENU_SCENE);
        }
        StartCoroutine(ReconnectFromScratch());
    }

    private IEnumerator ReconnectFromScratch()
    {
        yield return new WaitForSecondsRealtime(1f);
        if (PhotonNetwork.IsConnected)
        {
            if (PhotonNetwork.IsConnectedAndReady && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom) PhotonNetwork.JoinLobby();
            yield break;
        }
        PhotonNetwork.ConnectUsingSettings();
    }

    public static string DisplayRoomName(RoomInfo room)
    {
        if (room.CustomProperties.TryGetValue(AutomaticRoomHostKey, out object value) && value is string host)
            return LocalizedUi.Text("Lobby", "rooms.generated_name", "nickname", host);
        return room.Name;
    }

    private void SetStatus(string table, string key, params object[] arguments)
    {
        SetStatus(() => LocalizedUi.Text(table, key, arguments));
    }

    private void SetStatus(Func<string> render)
    {
        LastStatus = render;
        OnStatus?.Invoke(render);
    }
}
