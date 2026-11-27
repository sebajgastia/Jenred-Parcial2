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
    public int minPlayersToStart = 2;

    private PhotonManager photon;
    private Font uiFont;

    [SerializeField] private Image avatarPreview;
    [SerializeField] private Sprite rana;
    [SerializeField] private Sprite sapo;
    [SerializeField] private Sprite ajolote;
    [SerializeField] private Sprite ranitaLila;
    private const string AvatarPreferenceKey = "TiedUp.Avatar";

    void Start()
    {
        photon = PhotonManager.Instance;
        uiFont = statusText != null ? statusText.font : null;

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
        ShowAvatar(PlayerPrefs.GetString(AvatarPreferenceKey, "rana"));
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
        if (photon != null && !string.IsNullOrEmpty(value)) photon.SetNickname(value.Trim());
    }

    private void OnRandomNickname()
    {
        if (nicknameApi == null) return;
        SetStatus("Pidiendo un nombre a la API...");
        nicknameApi.RequestRandomNickname(
            nombre =>
            {
                if (nicknameInput != null) nicknameInput.text = nombre;
                if (photon != null) photon.SetNickname(nombre);
                SetStatus("Nombre sugerido por la API: " + nombre);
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
            startButton.interactable = RoomProps.ActivePlayerCount() >= minPlayersToStart;
        }
    }

    private void OnStartGame()
    {
        if (photon != null) photon.StartGame();
    }

    private void OnLeaveRoom()
    {
        if (photon != null) photon.LeaveRoom();
    }
    public void ChooseAvatar(string id)
    {
        PlayerPrefs.SetString(AvatarPreferenceKey, id);
        PlayerPrefs.Save();
        ShowAvatar(id);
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
