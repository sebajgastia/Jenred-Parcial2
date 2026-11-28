using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.UI;

// UI del menu: conexion -> lobby (lista de salas) -> sala (jugadores, chat, empezar).
// No tiene logica de red propia: solo llama al PhotonManager y escucha sus eventos.
public class MenuUI : MonoBehaviour
{
    [Header("Paneles")]
    public GameObject panelConnecting;
    public GameObject panelLobby;
    public GameObject panelRoom;

    [Header("Lobby")]
    public InputField nicknameInput;
    public Button randomNicknameButton;
    public InputField roomNameInput;
    public Button createRoomButton;
    public Button quickPlayButton;
    public Transform roomListContainer;
    public Text saveInfoText;

    [Header("Sala")]
    public Text roomTitleText;
    public Text playersText;
    public Text levelsText;
    public Button startButton;
    public Button leaveButton;

    [Header("General")]
    public Text statusText;
    public NicknameApi nicknameApi;
    public int minPlayersToStart = NetKeys.MIN_PLAYERS;

    private PhotonManager photon;
    private Font uiFont;
    private Button continueButton;
    private Button nextCheckpointButton;
    private Text checkpointInfo;
    private string selectedMatchId;

    [SerializeField] private Image avatarPreview;
    [SerializeField] private Sprite rana;
    [SerializeField] private Sprite sapo;
    [SerializeField] private Sprite ajolote;
    [SerializeField] private Sprite ranitaLila;

    void Start()
    {
        photon = PhotonManager.Instance;
        uiFont = statusText != null ? statusText.font : null;
        CreateCheckpointControls();

        if (nicknameInput != null)
        {
            nicknameInput.text = SaveSystem.Data.Nickname;
            nicknameInput.onEndEdit.AddListener(OnNicknameEdited);
        }
        if (randomNicknameButton != null) randomNicknameButton.onClick.AddListener(OnRandomNickname);
        if (createRoomButton != null) createRoomButton.onClick.AddListener(OnCreateRoom);
        if (quickPlayButton != null) quickPlayButton.onClick.AddListener(OnQuickPlay);
        if (startButton != null) startButton.onClick.AddListener(OnStartGame);
        if (leaveButton != null) leaveButton.onClick.AddListener(OnLeaveRoom);

        if (photon != null)
        {
            photon.OnLobbyReady += ShowCurrentPanel;
            photon.OnRoom += ShowCurrentPanel;
            photon.OnRoomLeft += ShowCurrentPanel;
            photon.OnRoomListChanged += RefreshRoomList;
            photon.OnPlayersChanged += RefreshRoom;
            photon.OnRoomPropsChanged += RefreshRoom;
            photon.OnStatus += SetStatus;
            SetStatus(photon.LastStatus);
        }
        ShowAvatar(PlayerPrefs.GetString(SaveSystem.AvatarPreferenceKey, "rana"));
        RefreshSaveInfo();
        ShowCurrentPanel();
    }

    void OnDestroy()
    {
        if (photon == null) return;
        photon.OnLobbyReady -= ShowCurrentPanel;
        photon.OnRoom -= ShowCurrentPanel;
        photon.OnRoomLeft -= ShowCurrentPanel;
        photon.OnRoomListChanged -= RefreshRoomList;
        photon.OnPlayersChanged -= RefreshRoom;
        photon.OnRoomPropsChanged -= RefreshRoom;
        photon.OnStatus -= SetStatus;
    }

    // ------------------------------------------------------------------ Paneles

    private void ShowCurrentPanel()
    {
        if (!PhotonNetwork.InRoom) selectedMatchId = null;
        bool inRoom = PhotonNetwork.InRoom;
        bool inLobby = !inRoom && PhotonNetwork.InLobby;

        if (panelRoom != null) panelRoom.SetActive(inRoom);
        if (panelLobby != null) panelLobby.SetActive(inLobby);
        if (panelConnecting != null) panelConnecting.SetActive(!inRoom && !inLobby);

        if (inRoom) RefreshRoom();
        if (inLobby) RefreshRoomList();
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }

    // ------------------------------------------------------------------ Lobby

    private void OnNicknameEdited(string value)
    {
        photon?.SetNickname(value);
        if (nicknameInput != null) nicknameInput.SetTextWithoutNotify(SaveSystem.Data.Nickname);
        ShowAvatar(PlayerPrefs.GetString(SaveSystem.AvatarPreferenceKey, "rana"));
        RefreshSaveInfo();
    }

    private void OnRandomNickname()
    {
        if (nicknameApi == null) return;
        SetStatus("Pidiendo un nombre a la API...");
        nicknameApi.RequestRandomNickname(
            nombre =>
            {
                if (PhotonNetwork.InLobby) OnNicknameEdited(nombre);
            },
            error =>
            {
                // El juego sigue funcionando aunque la API falle.
                SetStatus("La API no respondio (" + error + "). Escribi tu nombre a mano.");
            });
    }

    private void OnCreateRoom()
    {
        if (photon != null) photon.CreateRoom(roomNameInput != null ? roomNameInput.text.Trim() : "");
    }

    private void OnQuickPlay()
    {
        if (photon != null) photon.QuickPlay();
    }

    // Mostramos la lista completa de salas (la que guardamos en el diccionario del PhotonManager).
    private void RefreshRoomList()
    {
        if (roomListContainer == null || photon == null) return;

        for (int i = roomListContainer.childCount - 1; i >= 0; i--)
        {
            Destroy(roomListContainer.GetChild(i).gameObject);
        }

        foreach (KeyValuePair<string, RoomInfo> pair in photon.CachedRoomList)
        {
            RoomInfo info = pair.Value;
            if (!info.IsOpen || !info.IsVisible) continue;

            string roomName = info.Name;
            GameObject row = DefaultControls.CreateButton(new DefaultControls.Resources());
            row.transform.SetParent(roomListContainer, false);

            LayoutElement layout = row.AddComponent<LayoutElement>();
            layout.minHeight = 48f;
            layout.preferredHeight = 48f;

            Text label = row.GetComponentInChildren<Text>();
            if (label != null)
            {
                if (uiFont != null) label.font = uiFont;
                label.fontSize = 24;
                label.text = roomName + "   (" + info.PlayerCount + "/" + info.MaxPlayers + ")";
            }

            row.GetComponent<Button>().onClick.AddListener(() => { if (photon != null) photon.JoinRoom(roomName); });
        }
    }

    private void RefreshSaveInfo()
    {
        if (saveInfoText == null) return;
        PlayerSaveData data = SaveSystem.Data;
        string text = "Niveles completados: " + data.LevelsCompleted + "   Muertes totales: " + data.TotalDeaths;
        for (int i = 0; i < data.BestTimes.Count; i++)
        {
            if (data.BestTimes[i] > 0f) text += "\nRecord nivel " + (i + 1) + ": " + GameManager.FormatTime(data.BestTimes[i]);
        }
        saveInfoText.text = text;
    }

    // ------------------------------------------------------------------ Sala

    private void RefreshRoom()
    {
        if (!PhotonNetwork.InRoom) return;

        if (roomTitleText != null) roomTitleText.text = "Sala: " + PhotonNetwork.CurrentRoom.Name;

        if (playersText != null)
        {
            string text = "";
            foreach (Player p in PhotonNetwork.PlayerList)
            {
                int slot = RoomProps.GetSlot(p);
                string color = ColorUtility.ToHtmlStringRGB(NetKeys.ColorOfSlot(slot));
                text += "<color=#" + color + ">■ " + p.NickName + "</color>";
                if (p.IsMasterClient) text += "  [Master]";
                if (p.IsLocal) text += "  (vos)";
                if (p.IsInactive) text += "  (desconectado)";
                text += "\n";
            }
            playersText.text = text;
        }

        if (levelsText != null)
        {
            levelsText.text = "LiveOps - " + LiveOpsManager.Describe(LiveOpsManager.CurrentMask()) +
                              (PhotonNetwork.IsMasterClient ? "\n(Master: F5 / F6 para habilitar o deshabilitar)" : "");
        }

        if (startButton != null)
        {
            startButton.gameObject.SetActive(PhotonNetwork.IsMasterClient);
            startButton.interactable = RoomProps.ActivePlayerCount() >= Mathf.Max(minPlayersToStart, NetKeys.MIN_PLAYERS);
        }
        RefreshCheckpoint();
    }

    private void OnStartGame()
    {
        photon?.StartGame();
    }

    private void OnLeaveRoom()
    {
        if (photon != null) photon.LeaveRoom();
    }
    public void ChooseAvatar(string id)
    {
        PlayerPrefs.SetString(SaveSystem.AvatarPreferenceKey, id);
        PlayerPrefs.Save();
        ShowAvatar(id);
    }

    private void CreateCheckpointControls()
    {
        if (startButton == null || levelsText == null || panelRoom == null) return;
        // Reutiliza el estilo y el Canvas del lobby sin reconstruir la escena de menú.
        RectTransform start = (RectTransform)startButton.transform;
        Vector2 center = start.anchoredPosition;
        float halfWidth = (start.sizeDelta.x - 12f) / 2f;
        continueButton = Instantiate(startButton, start.parent);
        continueButton.name = "Continuar partida";
        continueButton.onClick = new Button.ButtonClickedEvent();
        continueButton.onClick.AddListener(() => photon?.ContinueGame(selectedMatchId));
        RectTransform resume = (RectTransform)continueButton.transform;
        start.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, halfWidth);
        resume.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, halfWidth);
        start.anchoredPosition = center - Vector2.right * (halfWidth + 12f) / 2f;
        resume.anchoredPosition = center + Vector2.right * (halfWidth + 12f) / 2f;

        Text startLabel = startButton.GetComponentInChildren<Text>(true);
        Text resumeLabel = continueButton.GetComponentInChildren<Text>(true);
        if (resumeLabel != null)
        {
            resumeLabel.fontSize = 24;
            resumeLabel.text = "Continuar partida";
        }
        if (startLabel != null)
        {
            startLabel.fontSize = 24;
            startLabel.text = "Nueva partida";
        }
        nextCheckpointButton = Instantiate(continueButton, start.parent);
        nextCheckpointButton.name = "Otro guardado";
        nextCheckpointButton.onClick = new Button.ButtonClickedEvent();
        nextCheckpointButton.onClick.AddListener(() => RefreshCheckpoint(true));
        ((RectTransform)nextCheckpointButton.transform).anchoredPosition = center + Vector2.down * 245f;
        Text nextLabel = nextCheckpointButton.GetComponentInChildren<Text>(true);
        if (nextLabel != null) nextLabel.text = "Otro guardado";

        checkpointInfo = Instantiate(levelsText, start.parent);
        checkpointInfo.name = "Progreso guardado";
        checkpointInfo.supportRichText = false;
        checkpointInfo.raycastTarget = false;
        checkpointInfo.rectTransform.anchoredPosition = center + Vector2.down * 168f;
        checkpointInfo.rectTransform.sizeDelta = new Vector2(560f, 120f);
    }

    private void RefreshCheckpoint(bool selectNext = false)
    {
        if (continueButton == null || checkpointInfo == null) return;
        bool isHost = PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient;
        continueButton.gameObject.SetActive(isHost);
        checkpointInfo.gameObject.SetActive(isHost);
        nextCheckpointButton.gameObject.SetActive(false);
        if (!isHost) return;

        List<MatchCheckpoint> checkpoints = CheckpointStore.LoadAvailable(out bool unreadable);
        continueButton.interactable = false;
        if (checkpoints.Count == 0)
        {
            selectedMatchId = null;
            checkpointInfo.text = unreadable ? "No se pudo leer el guardado." : "No hay una partida guardada.";
            return;
        }

        int index = checkpoints.FindIndex(item => item.MatchId == selectedMatchId);
        if (selectNext) index = (index + 1) % checkpoints.Count;
        if (index < 0)
        {
            index = checkpoints.FindIndex(item => !item.Finished && LiveOpsManager.IsLevelEnabled(item.PendingLevel) &&
                photon != null && photon.MatchesCheckpointRoster(item));
            if (index < 0) index = 0;
        }
        MatchCheckpoint checkpoint = checkpoints[index];
        selectedMatchId = checkpoint.MatchId;
        nextCheckpointButton.gameObject.SetActive(checkpoints.Count > 1);
        bool available = !checkpoint.Finished;
        bool levelEnabled = available && LiveOpsManager.IsLevelEnabled(checkpoint.PendingLevel);
        bool rosterReady = available && photon != null && photon.MatchesCheckpointRoster(checkpoint);
        continueButton.interactable = levelEnabled && rosterReady;
        string[] names = System.Array.ConvertAll(checkpoint.Players, player => player.Nickname);
        string progress = checkpoint.Finished ? "Partida guardada finalizada" : "Continuar desde nivel " + (checkpoint.PendingLevel + 1);
        checkpointInfo.text = $"{index + 1}/{checkpoints.Count} · {progress} · {checkpoint.CompletedCount} completados\n" +
            $"Tiempo: {GameManager.FormatTime((float)checkpoint.TotalTime)} · Muertes: {checkpoint.TotalDeaths}\n" +
            "Equipo: " + string.Join(", ", names);
        if (available && !levelEnabled)
            checkpointInfo.text += "\nEl nivel guardado está deshabilitado.";
        else if (available && !checkpoint.TryGetNicknameKeys(out _))
            checkpointInfo.text += "\nEl guardado contiene apodos repetidos.";
        else if (available && !rosterReady)
            checkpointInfo.text += "\nSe requiere el equipo original completo y activo.";
    }
    private void ShowAvatar(string id)
    {
        if (avatarPreview == null)
            return;

        switch (id)
        {
            case "sapo":
                avatarPreview.sprite = sapo;
                break;
            case "ajolote":
                avatarPreview.sprite = ajolote;
                break;
            case "ranita_lila":
                avatarPreview.sprite = ranitaLila;
                break;
            default:
                avatarPreview.sprite = rana;
                break;
        }
    }

}
