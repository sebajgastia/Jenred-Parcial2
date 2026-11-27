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
    public event Action<string> OnStatus;

    // OnRoomListUpdate solo manda las salas que CAMBIARON, asi que guardamos la lista completa.
    private readonly Dictionary<string, RoomInfo> cachedRoomList = new Dictionary<string, RoomInfo>();
    public Dictionary<string, RoomInfo> CachedRoomList { get { return cachedRoomList; } }

    public string LastStatus { get; private set; }
    public bool IsRejoining { get; private set; }

    private int rejoinAttempts;
    private bool leavingOnPurpose;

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
            SetStatus("Conectando al servidor...");
            PhotonNetwork.GameVersion = "1";
            PhotonNetwork.ConnectUsingSettings();
        }
    }

    // ------------------------------------------------------------------ Conexion

    public override void OnConnectedToMaster()
    {
        Debug.Log("Connected to Server");

        if (IsRejoining) return; // ReconnectAndRejoin se encarga de volver a la sala

        SetStatus("Conectado. Entrando al lobby...");
        PhotonNetwork.JoinLobby();
    }

    public override void OnJoinedLobby()
    {
        cachedRoomList.Clear();
        SetStatus("En el lobby. Crea una sala o unite a una.");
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

    private RoomOptions BuildRoomOptions()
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
        roomOptions.CustomRoomPropertiesForLobby = new string[] { NetKeys.LEVEL_KEY };
        return roomOptions;
    }

    public void CreateRoom(string roomName)
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        if (string.IsNullOrEmpty(roomName)) roomName = "Sala de " + PhotonNetwork.NickName;
        SetStatus("Creando sala...");
        PhotonNetwork.CreateRoom(roomName, BuildRoomOptions(), TypedLobby.Default);
    }

    public void JoinRoom(string roomName)
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        SetStatus("Entrando a " + roomName + "...");
        PhotonNetwork.JoinRoom(roomName);
    }

    public void QuickPlay()
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        SetStatus("Buscando sala...");
        PhotonNetwork.JoinRandomOrCreateRoom(roomName: "Sala de " + PhotonNetwork.NickName, roomOptions: BuildRoomOptions());
    }

    public void LeaveRoom()
    {
        if (!PhotonNetwork.InRoom) return;
        leavingOnPurpose = true;
        // becomeInactive: false -> Hard Disconnect de la sala (no queremos volver)
        PhotonNetwork.LeaveRoom(false);
    }

    public void SetNickname(string nickname)
    {
        if (string.IsNullOrEmpty(nickname)) return;
        PhotonNetwork.NickName = nickname;
        SaveSystem.Data.Nickname = nickname;
        SaveSystem.Save();
    }

    public override void OnJoinedRoom()
    {
        string roomName = PhotonNetwork.CurrentRoom.Name;
        int playerCount = PhotonNetwork.CurrentRoom.PlayerCount;
        Debug.Log("Joined Room: " + roomName + ", PlayerCount:" + playerCount);

        IsRejoining = false;
        rejoinAttempts = 0;
        leavingOnPurpose = false;

        SetStatus("En la sala: " + roomName);
        string avatarId = PlayerPrefs.GetString(NetKeys.AVATAR_PREF_KEY, "rana");

        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable
    {
        { NetKeys.AVATAR_KEY, avatarId }
    });
        AssignSlots();
        if (OnRoom != null) OnRoom();
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    public override void OnLeftRoom()
    {
        if (OnRoomLeft != null) OnRoomLeft();

        // Si salimos a proposito desde un nivel, volvemos al menu de forma local.
        if (leavingOnPurpose && SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE)
        {
            SceneManager.LoadScene(NetKeys.MENU_SCENE);
        }
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        SetStatus("No se pudo crear la sala: " + message);
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        if (IsRejoining)
        {
            // La sala ya no existe o se vencio nuestro PlayerTtl: Hard Disconnect.
            GiveUpRejoin("No se pudo volver a la sala: " + message);
            return;
        }
        SetStatus("No se pudo entrar: " + message);
    }

    public override void OnJoinRandomFailed(short returnCode, string message)
    {
        SetStatus("No se encontro sala: " + message);
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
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
        if (OnPlayersChanged != null) OnPlayersChanged();
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (OnRoomPropsChanged != null) OnRoomPropsChanged();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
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
        if (!PhotonNetwork.IsMasterClient) return;

        int first = LiveOpsManager.NextEnabledLevel(-1);
        if (first < 0)
        {
            SetStatus("No hay niveles habilitados (LiveOps).");
            return;
        }

        // Cerramos la sala: nadie nuevo entra a mitad de la partida (los que se caen si pueden volver).
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.IsVisible = false;
        GoToLevel(first);
    }

    public void GoToLevel(int levelIndex)
    {
        if (!PhotonNetwork.IsMasterClient) return;

        // Reseteamos el Estado de Juego del nivel ANTES de cambiar de escena.
        Hashtable props = new Hashtable
        {
            { NetKeys.LEVEL_KEY, levelIndex },
            { NetKeys.START_TIME_KEY, -1.0 },
            { NetKeys.DOORS_KEY, 0 },
            { NetKeys.BUTTONS_KEY, 0 },
            { NetKeys.KEYS_KEY, 0 },
            { NetKeys.DEATHS_KEY, 0 }
        };
        RoomProps.Set(props);

        // Borra los objetos de red del nivel anterior (y sus eventos guardados en el servidor).
        PhotonNetwork.DestroyAll();

        // Con AutomaticallySyncScene = true, todos cargan la misma escena.
        PhotonNetwork.LoadLevel(NetKeys.LEVEL_SCENES[levelIndex]);
    }

    public void ReturnToMenu()
    {
        if (!PhotonNetwork.IsMasterClient) return;

        RoomProps.Set(NetKeys.LEVEL_KEY, -1);
        PhotonNetwork.DestroyAll();
        PhotonNetwork.CurrentRoom.IsOpen = true;
        PhotonNetwork.CurrentRoom.IsVisible = true;
        PhotonNetwork.LoadLevel(NetKeys.MENU_SCENE);
    }

    // ------------------------------------------------------------------ Desconexion / Seamless reconnection

    public override void OnDisconnected(DisconnectCause cause)
    {
        Debug.Log("Disconnected: " + cause);

        bool wasInGame = SceneManager.GetActiveScene().name != NetKeys.MENU_SCENE;

        if (cause == DisconnectCause.DisconnectByClientLogic || leavingOnPurpose || !wasInGame)
        {
            // Hard Disconnect: volvemos a empezar desde el menu.
            IsRejoining = false;
            SetStatus("Desconectado (" + cause + "). Reconectando...");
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
            GiveUpRejoin("No se pudo reconectar.");
        }
    }

    private IEnumerator TryRejoin()
    {
        IsRejoining = true;
        rejoinAttempts++;
        SetStatus("Conexion perdida. Reconectando (" + rejoinAttempts + "/" + maxRejoinAttempts + ")...");

        yield return new WaitForSecondsRealtime(secondsBetweenRejoinAttempts);

        // Recuperamos UserID, ActorNumber y propiedades (clase Disconnect).
        if (!PhotonNetwork.ReconnectAndRejoin())
        {
            if (rejoinAttempts < maxRejoinAttempts) StartCoroutine(TryRejoin());
            else GiveUpRejoin("No se pudo reconectar.");
        }
    }

    private void GiveUpRejoin(string reason)
    {
        IsRejoining = false;
        rejoinAttempts = 0;
        SetStatus(reason);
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

    private void SetStatus(string message)
    {
        LastStatus = message;
        Debug.Log("[PhotonManager] " + message);
        if (OnStatus != null) OnStatus(message);
    }
}
