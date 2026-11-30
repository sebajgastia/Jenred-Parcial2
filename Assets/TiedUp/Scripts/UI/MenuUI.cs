using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

// menu: conexion -> lobby (salas) -> sala (jugadores y empezar)
public class MenuUI : MonoBehaviour
{
    [Header("Paneles")]
    public GameObject panelConnecting;
    public GameObject panelLobby;
    public GameObject panelRoom;

    [Header("Lobby")]
    public TMP_InputField nicknameInput;
    public Button randomNicknameButton;
    public TMP_InputField roomNameInput;
    public Button createRoomButton;
    public Button quickPlayButton;
    public Transform roomListContainer;
    public TMP_Text saveInfoText;

    [Header("Sala")]
    public TMP_Text roomTitleText;
    public TMP_Text playersText;
    public TMP_Text levelsText;
    public Button startButton;
    public Button leaveButton;

    [Header("General")]
    public TMP_Text statusText;
    public NicknameApi nicknameApi;
    public int minPlayersToStart = NetKeys.MIN_PLAYERS;

    private PhotonManager photon;
    private Button continueButton;
    private Button nextCheckpointButton;
    private TMP_Text checkpointInfo;
    private string selectedMatchId;
    private Func<string> renderStatus;

    [SerializeField] private Image avatarPreview;
    [SerializeField] private Sprite rana;
    [SerializeField] private Sprite sapo;
    [SerializeField] private Sprite ajolote;
    [SerializeField] private Sprite ranitaLila;
    [SerializeField] private Sprite rowButtonSprite;
    [SerializeField] private TMP_FontAsset roomRowFont;

    void Start()
    {
        photon = PhotonManager.Instance;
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
            // la UI se suscribe a los eventos de PhotonManager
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
        LocalizationSettings.SelectedLocaleChanged += RefreshLanguage;
        LiveOpsManager.OnLevelsUpdated += RefreshRoom;
        StartCoroutine(RefreshAfterLocalization());
    }

    // espera a que cargue la localizacion antes de actualizar los textos
    private IEnumerator RefreshAfterLocalization()
    {
        yield return LocalizationSettings.InitializationOperation;
        RefreshLanguage(null);
    }

    private void RefreshLanguage(Locale locale)
    {
        SetStatus(renderStatus);
        RefreshSaveInfo();
        if (PhotonNetwork.InRoom) RefreshRoom();
        if (PhotonNetwork.InLobby) RefreshRoomList();
    }

    void OnDestroy()
    {
        LocalizationSettings.SelectedLocaleChanged -= RefreshLanguage;
        LiveOpsManager.OnLevelsUpdated -= RefreshRoom;
        if (photon == null) return;
        photon.OnLobbyReady -= ShowCurrentPanel;
        photon.OnRoom -= ShowCurrentPanel;
        photon.OnRoomLeft -= ShowCurrentPanel;
        photon.OnRoomListChanged -= RefreshRoomList;
        photon.OnPlayersChanged -= RefreshRoom;
        photon.OnRoomPropsChanged -= RefreshRoom;
        photon.OnStatus -= SetStatus;
    }

    // muestra el panel segun donde esta el jugador (conectando, lobby o sala)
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

    private void SetStatus(Func<string> render)
    {
        renderStatus = render;
        if (statusText != null) statusText.text = render?.Invoke() ?? "";
    }

    private void OnNicknameEdited(string value)
    {
        photon?.SetNickname(value);
        if (nicknameInput != null) nicknameInput.SetTextWithoutNotify(SaveSystem.Data.Nickname);
        ShowAvatar(PlayerPrefs.GetString(SaveSystem.AvatarPreferenceKey, "rana"));
        RefreshSaveInfo();
    }

    // pide un nombre a la PokeAPI
    private void OnRandomNickname()
    {
        if (nicknameApi == null) return;
        SetStatus(() => LocalizedUi.Text("Menu", "nickname.requesting"));
        nicknameApi.RequestRandomNickname(
            nombre =>
            {
                if (PhotonNetwork.InLobby) OnNicknameEdited(nombre);
            },
            error =>
            {
                SetStatus(() => LocalizedUi.Text("Menu", "nickname.request_failed"));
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

    // arma un boton por cada sala abierta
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

            var row = new GameObject("Room Button", typeof(RectTransform), typeof(Image), typeof(Button));
            var rowRect = (RectTransform)row.transform;
            rowRect.SetParent(roomListContainer, false);
            rowRect.sizeDelta = new Vector2(160f, 30f);

            Image rowImage = row.GetComponent<Image>();
            rowImage.sprite = rowButtonSprite;
            rowImage.type = Image.Type.Sliced;
            if (rowButtonSprite != null) rowImage.pixelsPerUnitMultiplier = 4f;

            Button button = row.GetComponent<Button>();
            button.targetGraphic = rowImage;

            LayoutElement layout = row.AddComponent<LayoutElement>();
            layout.minHeight = 48f;
            layout.preferredHeight = 48f;

            var labelObject = new GameObject("Label", typeof(RectTransform));
            var labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(row.transform, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            var label = labelObject.AddComponent<TextMeshProUGUI>();
            label.font = roomRowFont;
            label.color = new Color32(50, 50, 50, 255);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = 24;
            label.fontSize = 24;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = false;
            label.raycastTarget = false;
            label.text = LocalizedUi.Text("Lobby", "rooms.entry", "roomName", PhotonManager.DisplayRoomName(info),
                "players", info.PlayerCount, "capacity", info.MaxPlayers);

            button.onClick.AddListener(() => { if (photon != null) photon.JoinRoom(info); });
        }
    }

    // datos guardados en este equipo: niveles, muertes y mejores tiempos
    private void RefreshSaveInfo()
    {
        if (saveInfoText == null) return;
        PlayerSaveData data = SaveSystem.Data;
        string text = LocalizedUi.Text("Results", "stats.levels_completed", "levels", data.LevelsCompleted) + "   " +
            LocalizedUi.Text("Results", "stats.total_deaths", "deaths", data.TotalDeaths);
        for (int i = 0; i < data.BestTimes.Count; i++)
        {
            if (data.BestTimes[i] > 0f) text += "\n" + LocalizedUi.Text("Results", "records.level",
                "level", i + 1, "time", GameManager.FormatTime(data.BestTimes[i]));
        }
        saveInfoText.text = text;
    }

    // lista de jugadores con el color de su slot
    private void RefreshRoom()
    {
        if (!PhotonNetwork.InRoom) return;

        if (roomTitleText != null) roomTitleText.text = LocalizedUi.Text("Lobby", "rooms.title", "roomName", PhotonManager.DisplayRoomName(PhotonNetwork.CurrentRoom));

        if (playersText != null)
        {
            string text = "";
            foreach (Player p in PhotonNetwork.PlayerList)
            {
                int slot = RoomProps.GetSlot(p);
                string color = ColorUtility.ToHtmlStringRGB(NetKeys.ColorOfSlot(slot));
                text += "<color=#" + color + ">■ " + LocalizedUi.EscapeRichText(p.NickName) + "</color>";
                if (p.IsMasterClient) text += "  " + LocalizedUi.Text("Lobby", "players.master");
                if (p.IsLocal) text += "  " + LocalizedUi.Text("Lobby", "players.local");
                if (p.IsInactive) text += "  " + LocalizedUi.Text("Lobby", "players.disconnected");
                text += "\n";
            }
            playersText.text = text;
        }

        if (levelsText != null)
        {
            var availability = new List<string>();
            for (int i = 0; i < NetKeys.LEVEL_SCENES.Length; i++)
            {
                string key = LiveOpsManager.IsLevelEnabled(i) ? "liveops.level_enabled" : "liveops.level_disabled";
                availability.Add(LocalizedUi.Text("Lobby", key, "level", i + 1));
            }
            levelsText.text = LocalizedUi.Text("Lobby", "liveops.title") + " · " + string.Join("  ", availability);
        }

        if (startButton != null)
        {
            startButton.gameObject.SetActive(PhotonNetwork.IsMasterClient);
            // solo el master empieza, y con los jugadores minimos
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
    // el avatar elegido se guarda en PlayerPrefs y se manda como Player Property
    public void ChooseAvatar(string id)
    {
        PlayerPrefs.SetString(SaveSystem.AvatarPreferenceKey, id);
        PlayerPrefs.Save();
        ShowAvatar(id);
    }

    // botones para continuar una partida guardada
    private void CreateCheckpointControls()
    {
        if (startButton == null || levelsText == null || panelRoom == null) return;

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

        TMP_Text startLabel = startButton.GetComponentInChildren<TMP_Text>(true);
        TMP_Text resumeLabel = continueButton.GetComponentInChildren<TMP_Text>(true);
        nextCheckpointButton = Instantiate(continueButton, start.parent);
        nextCheckpointButton.name = "Otro guardado";
        nextCheckpointButton.onClick = new Button.ButtonClickedEvent();
        nextCheckpointButton.onClick.AddListener(() => RefreshCheckpoint(true));
        ((RectTransform)nextCheckpointButton.transform).anchoredPosition = center + Vector2.down * 245f;
        TMP_Text nextLabel = nextCheckpointButton.GetComponentInChildren<TMP_Text>(true);
        LocalizeSaveButton(startLabel, "game.new", "New game");
        LocalizeSaveButton(resumeLabel, "game.continue", "Continue game");
        LocalizeSaveButton(nextLabel, "game.next_save", "Next saved game");

        checkpointInfo = Instantiate(levelsText, start.parent);
        checkpointInfo.name = "Progreso guardado";
        checkpointInfo.richText = false;
        checkpointInfo.raycastTarget = false;
        checkpointInfo.rectTransform.anchoredPosition = center + Vector2.down * 168f;
        checkpointInfo.rectTransform.sizeDelta = new Vector2(560f, 120f);
    }

    private static void LocalizeSaveButton(TMP_Text label, string key, string englishPreview)
    {
        if (label == null) return;
        label.fontSize = 24;
        label.text = englishPreview;
        var localizer = label.gameObject.AddComponent<LocalizeStringEvent>();
        localizer.OnUpdateString.AddListener(value => label.text = value);
        localizer.StringReference = new LocalizedString("SaveSystem", key);
    }

    // solo el master elige que partida guardada continuar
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
            checkpointInfo.text = LocalizedUi.Text("SaveSystem", unreadable ? "game.read_failed" : "game.none");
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
        string progress = checkpoint.Finished ? LocalizedUi.Text("SaveSystem", "game.finished") :
            LocalizedUi.Text("SaveSystem", "game.resume_level", "level", checkpoint.PendingLevel + 1);
        checkpointInfo.text = LocalizedUi.Text("SaveSystem", "game.list_position", "index", index + 1, "total", checkpoints.Count) +
            " · " + progress + " · " + LocalizedUi.Text("Results", "stats.levels_completed", "levels", checkpoint.CompletedCount) + "\n" +
            LocalizedUi.Text("Common", "stats.time", "time", GameManager.FormatTime((float)checkpoint.TotalTime)) + " · " +
            LocalizedUi.Text("Common", "stats.deaths", "deaths", checkpoint.TotalDeaths) + "\n" +
            LocalizedUi.Text("SaveSystem", "game.team", "team", string.Join(", ", names));
        if (available && !levelEnabled)
            checkpointInfo.text += "\n" + LocalizedUi.Text("SaveSystem", "game.level_disabled");
        else if (available && !checkpoint.TryGetNicknameKeys(out _))
            checkpointInfo.text += "\n" + LocalizedUi.Text("SaveSystem", "game.duplicate_names");
        else if (available && !rosterReady)
            checkpointInfo.text += "\n" + LocalizedUi.Text("SaveSystem", "game.team_required");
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
