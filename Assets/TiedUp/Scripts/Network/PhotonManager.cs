using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// PhotonManager: se encarga de TODA la conexion (clases "Primeros pasos en Photon" y "Rooms").
//   Master Server -> Lobby -> Room -> escena de juego sincronizada.
// Vive durante todo el juego (DontDestroyOnLoad) y avisa a la UI por medio de eventos.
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

    // Eventos para la UI (misma idea que el PhotonManager.Instance.OnRoom del profesor)
    public event Action OnLobbyReady;
    public event Action OnRoom;
    public event Action OnRoomLeft;
    public event Action OnRoomListChanged;
    public event Action OnPlayersChanged;
    public event Action OnRoomPropsChanged;
    public event Action<Func<string>> OnStatus;

    // OnRoomListUpdate solo manda las salas que CAMBIARON, asi que guardamos la lista completa.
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
            // Al volver al menu la escena trae otro PhotonManager: nos quedamos con el original.
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        // Registramos el tipo personalizado al inicio de la conexion
        LevelResult.Register();

        // Todos los actores cargan la escena en la que esta parado el MasterClient
        PhotonNetwork.AutomaticallySyncScene = true;

        // Send Rate / Serialization Rate (clase Red-Lag): cuantas veces por segundo enviamos paquetes
        PhotonNetwork.SendRate = 30;
        PhotonNetwork.SerializationRate = 20;

        PhotonNetwork.NickName = SaveSystem.Data.Nickname;

        if (!PhotonNetwork.IsConnected)
        {
            SetStatus("Network", "connection.connecting");
            // Cada proceso tiene su identidad de conexión, independiente del apodo y del archivo.
            // PUN conserva esta identidad durante el rejoin de la sesión.
            if (PhotonNetwork.AuthValues == null)
                PhotonNetwork.AuthValues = new AuthenticationValues(Guid.NewGuid().ToString("N"));
            PhotonNetwork.GameVersion = "6";
            PhotonNetwork.ConnectUsingSettings();
        }
    }

    // ------------------------------------------------------------------ Conexion

    public override void OnConnectedToMaster()
    {
        Debug.Log("Connected to Server");

        if (IsRejoining) return; // ReconnectAndRejoin se encarga de volver a la sala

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

    // ------------------------------------------------------------------ Rooms

    private RoomOptions BuildRoomOptions(bool automaticName)
    {
        RoomOptions roomOptions = new RoomOptions();
        roomOptions.IsVisible = true;
        roomOptions.IsOpen = true;
        roomOptions.MaxPlayers = NetKeys.MAX_PLAYERS;
        roomOptions.PlayerTtl = playerTtl;       // > 0 para permitir Soft Disconnect + ReconnectAndRejoin
        roomOptions.EmptyRoomTtl = emptyRoomTtl;
        roomOptions.BroadcastPropsChangeToAll = true;
        roomOptions.CustomRoomProperties = new Hashtable
        {
            { NetKeys.LEVEL_KEY, -1 },
            { NetKeys.LEVEL_MASK_KEY, LiveOpsManager.AllLevelsMask() }
        };
        // Propiedades que se ven desde el lobby (sin entrar a la sala)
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
        // Salimos de esta Room conservando el flujo normal al Master Server y al lobby.
        leavingOnPurpose = PhotonNetwork.LeaveRoom(false);
        return leavingOnPurpose;
    }

    public void SetNickname(string nickname)
    {
        nickname = (nickname ?? "").Trim();
        // El perfil queda fijo desde que empieza la unión hasta salir de la Room.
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

        // Si salimos a proposito desde un nivel, volvemos al menu de forma local.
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
            // La sala ya no existe o se vencio nuestro PlayerTtl: Hard Disconnect.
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

    private bool RejectDuplicateLocalNickname()
    {
        if (!PhotonNetwork.InRoom || RoomProps.GetInt(NetKeys.LEVEL_KEY, -1) != -1) return false;
        Player local = PhotonNetwork.LocalPlayer;
        string localName = SaveSystem.SaveNicknameKey(local.NickName);
        foreach (Player player in PhotonNetwork.PlayerList)
        {
            // El actor que entró primero conserva el apodo, incluso si tiene una plaza reservada.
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

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (propertiesThatChanged.ContainsKey(NetKeys.LEVEL_RESULT_KEY)) SaveConfirmedCheckpoint();
        if (propertiesThatChanged.ContainsKey(NetKeys.LEVEL_KEY)) LoadConfirmedTransition();
        if (OnRoomPropsChanged != null) OnRoomPropsChanged();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            pendingLevelIndex = null;
            pendingInitialCheckpoint = null;
        }
        else LoadConfirmedTransition();
        // Photon NO migra informacion al nuevo Master: lo que importa esta en Custom Properties,
        // asi que el nuevo Master solo tiene que seguir trabajando con lo que ya esta guardado.
        Debug.Log("Nuevo Master Client: " + newMasterClient.NickName);
        AssignSlots();
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    // ------------------------------------------------------------------ Slots (color / lugar)

    // El MasterClient es la unica autoridad que reparte los lugares, asi nunca hay dos
    // jugadores con el mismo color. El resultado se guarda en Custom Player Properties,
    // que viven en el servidor de Photon y todos reciben.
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

            // Un slot es valido si esta dentro de 0..cantidad-1 y nadie mas lo tiene.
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

    // ------------------------------------------------------------------ Flujo de partida (solo Master)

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

    private bool RequestTransition(int levelIndex, MatchCheckpoint checkpoint = null, bool saveInitial = false)
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient ||
            !PhotonNetwork.IsMessageQueueRunning || pendingLevelIndex.HasValue) return false;

        string destination = levelIndex < 0 ? NetKeys.MENU_SCENE : NetKeys.LEVEL_SCENES[levelIndex];
        string activeScene = SceneManager.GetActiveScene().name;
        int roomLevel = RoomProps.GetInt(NetKeys.LEVEL_KEY, -2);
        if (destination == activeScene || roomLevel == levelIndex || !Application.CanStreamedLevelBeLoaded(destination))
        {
            Debug.LogWarning($"[Transicion] Destino rechazado: escena={activeScene}, lvl={roomLevel}, destino={destination} ({levelIndex}).");
            return false;
        }

        // Con BroadcastPropsChangeToAll, el Master también espera el eco del servidor.
        // Si cargamos antes, PUN pausa la cola y el siguiente GameManager puede leer el estado anterior.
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
            // El eco confirma destino y acumulados en el mismo mensaje, antes de cargar.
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
            Debug.LogWarning($"[Transicion] Photon no pudo enviar el estado para {destination}.");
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

        Debug.Log($"[Transicion] Solicitud: escena={activeScene}, lvl={roomLevel}, destino={destination} ({levelIndex}), Master={PhotonNetwork.MasterClient?.ActorNumber}.");
        return true;
    }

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
        Debug.Log($"[Transicion] Confirmada: escena={SceneManager.GetActiveScene().name}, lvl={levelIndex}, start=-1, lvlMask={LiveOpsManager.CurrentMask()}, destino={destination}, Master={PhotonNetwork.MasterClient?.ActorNumber}.");
        // Si PUN ya publicó el destino, no borremos sus objetos al asumir como Master.
        if (RoomProps.GetString(NetKeys.PUN_SCENE_KEY) != destination) PhotonNetwork.DestroyAll();
        if (levelIndex < 0)
        {
            PhotonNetwork.CurrentRoom.IsOpen = true;
            PhotonNetwork.CurrentRoom.IsVisible = true;
        }

        // PUN publica el destino y sincroniza la escena de los invitados.
        PhotonNetwork.LoadLevel(destination);
    }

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

    private void SaveConfirmedCheckpoint()
    {
        // La victoria se decide en el Master. El archivo sigue en el equipo que inició la partida.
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

    // ------------------------------------------------------------------ Desconexion / Seamless reconnection

    public override void OnDisconnected(DisconnectCause cause)
    {
        pendingLevelIndex = null;
        pendingInitialCheckpoint = null;
        Debug.Log("Disconnected: " + cause);

        bool wasInGame = SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE;

        if (cause == DisconnectCause.DisconnectByClientLogic || leavingOnPurpose || !wasInGame)
        {
            // Hard Disconnect: volvemos a empezar desde el menu.
            IsRejoining = false;
            SetStatus("Network", "connection.disconnected");
            StartCoroutine(ReconnectFromScratch());
            return;
        }

        // Soft Disconnect: como PlayerTtl > 0, Photon nos guarda el lugar. Intentamos volver.
        if (rejoinAttempts < maxRejoinAttempts)
        {
            StartCoroutine(TryRejoin());
        }
        else
        {
            GiveUpRejoin("connection.reconnect_failed");
        }
    }

    private IEnumerator TryRejoin()
    {
        IsRejoining = true;
        rejoinAttempts++;
        SetStatus("Network", "connection.reconnect_attempt", "attempt", rejoinAttempts, "maxAttempts", maxRejoinAttempts);

        yield return new WaitForSecondsRealtime(secondsBetweenRejoinAttempts);

        // Recuperamos UserID, ActorNumber y propiedades (clase Disconnect).
        if (!PhotonNetwork.ReconnectAndRejoin())
        {
            if (rejoinAttempts < maxRejoinAttempts) StartCoroutine(TryRejoin());
            else GiveUpRejoin("connection.reconnect_failed");
        }
    }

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

    // ------------------------------------------------------------------ Util

    public static string DisplayRoomName(RoomInfo room)
    {
        if (room.CustomProperties.TryGetValue(AutomaticRoomHostKey, out object value) && value is string host)
            return LocalizedUi.Text("Lobby", "rooms.generated_name", "nickname", host);
        return room.Name;
    }

    private void SetStatus(string table, string key, params object[] arguments)
    {
        Debug.Log("[PhotonManager] " + table + "/" + key);
        SetStatus(() => LocalizedUi.Text(table, key, arguments));
    }

    private void SetStatus(Func<string> render)
    {
        LastStatus = render;
        OnStatus?.Invoke(render);
    }
}
