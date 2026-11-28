using System.Collections;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// GameManager: maneja el flujo de UN nivel en cada cliente.
//  - Cada instancia del juego crea a su propio avatar (PhotonNetwork.Instantiate).
//  - El Master crea los objetos de la sala y define CUANDO empieza el nivel (timestamp).
//  - Escucha el RaiseEvent de respawn y lee el resultado confirmado de la Room.
public class GameManager : MonoBehaviourPunCallbacks, IOnEventCallback
{
    public static GameManager Instance { get; private set; }

    [Header("Nivel")]
    [Tooltip("Un punto de aparicion por slot (0 rojo, 1 azul, 2 verde, 3 amarillo).")]
    public Transform[] spawnPoints;
    [Tooltip("Altura por debajo de la cual se muere (pozo sin fondo).")]
    public float killY = -8f;
    [Tooltip("Segundos de cuenta regresiva antes de poder moverse.")]
    public float countdownSeconds = 4f;
    [SerializeField, Min(1f)]
    [Tooltip("Segundos de victoria final antes de volver al lobby.")]
    private float finalVictoryDuration = 5f;

    [Header("Prefabs (carpeta Resources)")]
    public string playerPrefabName = "Player";
    public string levelNetworkPrefabName = "LevelNetwork";
    public string blockPrefabName = "MovableBlock";

    [Header("HUD")]
    public Text timerText;
    public Text infoText;
    public Text centerText;
    public Text statusText;
    public ChatUI chat;

    public bool LevelFinished { get; private set; }
    public bool IsFinalVictory => LevelFinished && nextLevelIndex == -1;
    public int LevelIndex => levelIndex;
    public float FinalVictoryDuration => Mathf.Max(1f, finalVictoryDuration);
    private bool IsCurrentLevel => PhotonNetwork.InRoom && levelIndex >= 0 &&
        RoomProps.GetInt(NetKeys.LEVEL_KEY, -1) == levelIndex;
    private double TeamPauseAt => RoomProps.GetDouble(NetKeys.TEAM_PAUSE_AT_KEY, -1);
    public bool TeamWaitExpired => TeamPauseAt == -2;
    private bool HasConfirmedResult => RoomProps.GetDouble(NetKeys.ADVANCE_AT_KEY, -1) >= 0;
    public bool IsWaitingForTeam => IsCurrentLevel && !LevelFinished && !HasConfirmedResult &&
        (TeamPauseAt != -1 || RoomProps.ActivePlayerCount() < NetKeys.MIN_PLAYERS);

    // Reloj de gameplay: la espera de reconexión usa Photon.Time real, el nivel excluye las pausas.
    public double GameplayTime => GetGameplayTime(PhotonNetwork.Time);

    public double GetGameplayTime(double photonTime)
    {
        double pauseAt = TeamPauseAt;
        if (pauseAt == -1 && IsWaitingForTeam) pauseAt = localPauseObservedAt;
        double now = pauseAt >= 0 ? System.Math.Min(photonTime, pauseAt) : photonTime;
        return now - RoomProps.GetDouble(NetKeys.TEAM_PAUSED_TIME_KEY, 0);
    }

    // Los jugadores no pueden moverse hasta que llegue el momento de inicio que definio el Master.
    public bool CanMove
    {
        get
        {
            double startTime = RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1);
            return IsCurrentLevel && !LevelFinished && !HasConfirmedResult && !advancingFromDebug &&
                !IsWaitingForTeam && startTime > 0 && GameplayTime >= startTime;
        }
    }

    private int levelIndex = -1;
    private float finalTime = -1f;
    private LevelResult displayedResult;
    private bool displayedRecord;
    private System.Func<string> renderStatus;
    private float nextHudRefresh;
    private bool spawning;
    private bool initialized;
    private bool startTimeRequested;
    private bool advancingFromDebug;
    private int completedLevelIndex;
    private int nextLevelIndex;
    private double advanceAt;
    private Coroutine advanceRoutine;
    private int displayedVictorySeconds = -1;
    private float nextTeamStateRequest;
    private double localPauseObservedAt = -1;
    private bool gameplayFrozen;
    private float previousTimeScale;
    private float previousDispatchThreshold;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged -= RefreshLanguage;
        if (PhotonManager.Instance != null) PhotonManager.Instance.OnStatus -= ShowStatus;
    }

    public override void OnDisable()
    {
        SetGameplayFrozen(false);
        base.OnDisable();
    }

    void Start()
    {
        // Si se le da Play directo a la escena del nivel, no hay sala: volvemos al menu.
        if (!PhotonNetwork.InRoom)
        {
            SceneManager.LoadScene(NetKeys.MENU_SCENE);
            return;
        }

        // La escena local identifica este GameManager incluso si la Room todavía tiene el índice anterior.
        levelIndex = System.Array.IndexOf(NetKeys.LEVEL_SCENES, gameObject.scene.name);
        Debug.Log($"[Transicion] Escena iniciada: escena={gameObject.scene.name}, indiceLocal={levelIndex}, lvl={RoomProps.GetInt(NetKeys.LEVEL_KEY, -1)}, start={RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1)}, Master={PhotonNetwork.MasterClient?.ActorNumber}.");
        if (PhotonManager.Instance != null)
        {
            PhotonManager.Instance.OnStatus += ShowStatus;
            renderStatus = PhotonManager.Instance.LastStatus;
        }
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged += RefreshLanguage;
        if (statusText != null) statusText.text = "";
        if (centerText != null) centerText.text = "";

        TryApplyLevelResult();
        RefreshTeamPause();
        TryInitializeLevel();
    }

    private void TryInitializeLevel()
    {
        if (!IsCurrentLevel || LevelFinished || advancingFromDebug) return;
        if (!initialized)
        {
            initialized = true;
            StartCoroutine(SpawnLocalPlayer(0.3f, false));
        }
        if (PhotonNetwork.IsMasterClient) SetupLevelAsMaster();
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (propertiesThatChanged.ContainsKey(NetKeys.LEVEL_RESULT_KEY) ||
            propertiesThatChanged.ContainsKey(NetKeys.LEVEL_KEY))
        {
            TryApplyLevelResult();
        }
        if (propertiesThatChanged.ContainsKey(NetKeys.TEAM_PAUSE_AT_KEY))
            RefreshTeamPause();
        if (propertiesThatChanged.ContainsKey(NetKeys.LEVEL_KEY) ||
            propertiesThatChanged.ContainsKey(NetKeys.START_TIME_KEY))
        {
            TryInitializeLevel();
        }
    }

    private void RefreshTeamPause()
    {
        bool waiting = IsWaitingForTeam;
        double now = PhotonNetwork.Time;
        if (!waiting) localPauseObservedAt = -1;
        else if (localPauseObservedAt < 0) localPauseObservedAt = now;
        bool resumed = gameplayFrozen && !waiting;
        SetGameplayFrozen(waiting);
        if (resumed && IsCurrentLevel && !LevelFinished && !HasConfirmedResult)
        {
            PressureButton.ResendLocalState();
            if (ExitZone.Instance != null) ExitZone.Instance.ResendLocalState();
        }
        if (!waiting) return;

        double pauseAt = TeamPauseAt;
        if (TeamWaitExpired)
        {
            PhotonManager.Instance?.LeaveIncompleteGame();
            return;
        }
        if (!PhotonNetwork.IsMasterClient || Time.realtimeSinceStartup < nextTeamStateRequest) return;

        bool enoughPlayers = RoomProps.ActivePlayerCount() >= NetKeys.MIN_PLAYERS;
        var changes = new Hashtable();
        if (pauseAt < 0)
        {
            if (enoughPlayers) return;
            changes[NetKeys.TEAM_PAUSE_AT_KEY] = localPauseObservedAt;
        }
        else if (now >= TeamWaitDeadline(pauseAt))
        {
            // Guardamos el aborto antes de salir para que un rejoin tardío tampoco reactive el nivel.
            changes[NetKeys.TEAM_PAUSE_AT_KEY] = -2.0;
        }
        else if (enoughPlayers)
        {
            changes[NetKeys.TEAM_PAUSE_AT_KEY] = -1.0;
            changes[NetKeys.TEAM_PAUSED_TIME_KEY] = RoomProps.GetDouble(NetKeys.TEAM_PAUSED_TIME_KEY, 0) + now - pauseAt;
        }
        else return;

        nextTeamStateRequest = Time.realtimeSinceStartup + 0.5f;
        PhotonNetwork.CurrentRoom.SetCustomProperties(changes, new Hashtable
        {
            { NetKeys.LEVEL_KEY, levelIndex },
            { NetKeys.ADVANCE_AT_KEY, -1.0 },
            { NetKeys.TEAM_PAUSE_AT_KEY, pauseAt }
        });
    }

    private static double TeamWaitDeadline(double pauseAt)
    {
        // PlayerTTL es el plazo de reserva de Photon, expresado en milisegundos.
        return pauseAt + PhotonNetwork.CurrentRoom.PlayerTtl / 1000.0;
    }

    private void SetGameplayFrozen(bool frozen)
    {
        if (gameplayFrozen == frozen) return;
        gameplayFrozen = frozen;
        if (frozen)
        {
            previousTimeScale = Time.timeScale;
            previousDispatchThreshold = PhotonNetwork.MinimalTimeScaleToDispatchInFixedUpdate;
            // Sin FixedUpdate, PUN debe poder seguir recibiendo rejoin y cambios de la Room.
            PhotonNetwork.MinimalTimeScaleToDispatchInFixedUpdate = 0f;
            Time.timeScale = 0f;
        }
        else
        {
            Time.timeScale = previousTimeScale;
            PhotonNetwork.MinimalTimeScaleToDispatchInFixedUpdate = previousDispatchThreshold;
        }
    }

    // ------------------------------------------------------------------ Creacion de objetos

    // Cada instancia del juego se encarga de crear a su avatar.
    private IEnumerator SpawnLocalPlayer(float delay, bool isRejoin)
    {
        if (spawning) yield break;
        spawning = true;

        // Esperamos un momento: si nos reconectamos, Photon nos vuelve a mandar los objetos
        // que ya existian (incluido nuestro avatar) y no hay que crearlo dos veces.
        yield return new WaitForSecondsRealtime(delay);

        if (IsCurrentLevel && !LevelFinished && !advancingFromDebug)
        {
            PlayerController mine = FindLocalPlayer();
            if (mine == null)
            {
                Vector3 position = SpawnPosition(RoomProps.GetSlot(PhotonNetwork.LocalPlayer));
                // El prefab debe estar en una carpeta Resources y tener una PhotonView en su raiz.
                GameObject avatar = PhotonNetwork.Instantiate(playerPrefabName, position, Quaternion.identity, 0);
                if (avatar != null)
                {
                    Debug.Log($"[Transicion] Avatar creado: escena={gameObject.scene.name}, actor={PhotonNetwork.LocalPlayer.ActorNumber}, ViewID={avatar.GetComponent<PhotonView>()?.ViewID}.");
                }
            }
            else if (isRejoin)
            {
                // Volvimos a la partida: reaparecemos al lado de un compañero.
                Vector2 position = SpawnPosition(mine.Slot);
                foreach (PlayerController other in PlayerController.All)
                {
                    if (other != mine && !other.IsDead)
                    {
                        position = other.Position + Vector2.up * 1.2f;
                        break;
                    }
                }
                mine.Respawn(position);
            }
        }

        spawning = false;
    }

    private PlayerController FindLocalPlayer()
    {
        Player localPlayer = PhotonNetwork.LocalPlayer;
        if (localPlayer == null) return null;
        foreach (PlayerController p in PlayerController.All)
        {
            // IsMine puede ser true para una vista de un actor inactivo controlada por el Master.
            if (p.gameObject.scene == gameObject.scene && p.photonView.OwnerActorNr == localPlayer.ActorNumber) return p;
        }
        return null;
    }

    public Vector3 SpawnPosition(int slot)
    {
        if (spawnPoints == null || spawnPoints.Length == 0) return Vector3.zero;
        if (slot < 0) slot = 0;
        Transform point = spawnPoints[slot % spawnPoints.Length];
        return point != null ? point.position : Vector3.zero;
    }

    // Cosas que deben pasar UNA sola vez para todos: las centralizamos en el MasterClient.
    private void SetupLevelAsMaster()
    {
        if (!PhotonNetwork.IsMasterClient || !IsCurrentLevel) return;

        // Objetos de la sala: InstantiateRoomObject (no pertenecen a ningun actor).
        if (FindObjectOfType<LevelNetwork>() == null)
        {
            PhotonNetwork.InstantiateRoomObject(levelNetworkPrefabName, Vector3.zero, Quaternion.identity);
        }

        if (FindObjectOfType<MovableBlock>() == null)
        {
            foreach (BlockSpawnPoint point in FindObjectsOfType<BlockSpawnPoint>())
            {
                PhotonNetwork.InstantiateRoomObject(blockPrefabName, point.transform.position, Quaternion.identity);
            }
        }

        // Todos reciben CUANDO arranca el nivel ("la carrera empieza a las...").
        // Cada cliente prepara la cuenta regresiva de forma local y arranca en el momento exacto.
        if (!startTimeRequested && RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1) < 0)
        {
            double startTime = GameplayTime + countdownSeconds;
            startTimeRequested = PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
            {
                { NetKeys.START_TIME_KEY, startTime }
            });
            if (startTimeRequested)
            {
                Debug.Log($"[Transicion] Cuenta regresiva publicada: escena={gameObject.scene.name}, lvl={levelIndex}, start={startTime}, Master={PhotonNetwork.MasterClient?.ActorNumber}.");
            }
        }
    }

    // ------------------------------------------------------------------ HUD (calculo local)

    void Update()
    {
        RefreshTeamPause();
        if (!PhotonNetwork.InRoom) return;

        // Dato sincronizado: el momento de inicio. Calculo local: cuanto tiempo paso.
        double startTime = RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1);
        double now = PhotonNetwork.Time;
        double gameplayNow = GameplayTime;

        if (centerText != null && IsWaitingForTeam)
        {
            double pauseAt = TeamPauseAt;
            int seconds = Mathf.CeilToInt(Mathf.Max(0f, (float)(TeamWaitDeadline(pauseAt >= 0 ? pauseAt : localPauseObservedAt) - now)));
            centerText.text = TeamWaitExpired ? LocalizedUi.Text("Gameplay", "team.insufficient") :
                LocalizedUi.Text("Gameplay", "team.waiting", "seconds", seconds);
        }
        else if (centerText != null && !LevelFinished)
        {
            if (startTime < 0) centerText.text = LocalizedUi.Text("Gameplay", "start.waiting_for_master");
            else if (gameplayNow < startTime) centerText.text = Mathf.CeilToInt((float)(startTime - gameplayNow)).ToString();
            else if (gameplayNow < startTime + 1.0) centerText.text = LocalizedUi.Text("Gameplay", "start.go");
            else centerText.text = "";
        }
        else if (IsFinalVictory)
        {
            UpdateFinalVictory(now);
        }

        if (timerText != null)
        {
            float elapsed = finalTime >= 0f ? finalTime :
                (startTime > 0 && gameplayNow > startTime ? (float)(gameplayNow - startTime) : 0f);
            timerText.text = FormatTime(elapsed);
        }

        if (infoText != null && Time.unscaledTime >= nextHudRefresh)
        {
            nextHudRefresh = Time.unscaledTime + 0.15f;
            string info = LocalizedUi.Text("Common", "level.label", "level", levelIndex + 1) + "   " +
                LocalizedUi.Text("Common", "stats.deaths", "deaths", RoomProps.GetInt(NetKeys.DEATHS_KEY, 0));
            if (LevelNetwork.Instance != null && LevelNetwork.Instance.KeysTotal > 0)
            {
                info += "   " + LocalizedUi.Text("Gameplay", "hud.keys", "collected", LevelNetwork.Instance.KeysCollected,
                    "total", LevelNetwork.Instance.KeysTotal);
            }
            float best = SaveSystem.BestTime(levelIndex);
            if (best > 0f) info += "   " + LocalizedUi.Text("Results", "records.personal", "time", FormatTime(best));
            infoText.text = info;
        }

        if (Input.GetKeyDown(KeyCode.Escape) && !ChatUI.IsTyping && PhotonManager.Instance != null)
        {
            PhotonManager.Instance.LeaveRoom();
        }

        // Atajo de prueba (solo Master, en el Editor o builds de desarrollo): saltear nivel.
        if ((Application.isEditor || Debug.isDebugBuild) && PhotonNetwork.IsMasterClient
            && Input.GetKeyDown(KeyCode.F9) && !LevelFinished && !advancingFromDebug && IsCurrentLevel && !IsWaitingForTeam)
        {
            advancingFromDebug = GoToNextLevel(levelIndex, LiveOpsManager.NextEnabledLevel(levelIndex));
        }
    }

    public static string FormatTime(float seconds)
    {
        int minutes = (int)(seconds / 60f);
        float rest = seconds - minutes * 60f;
        return string.Format(LocalizedUi.FormatProvider, "{0:00}:{1:00.00}", minutes, rest);
    }

    private void ShowStatus(System.Func<string> render)
    {
        renderStatus = render;
        if (statusText != null) statusText.text = PhotonNetwork.InRoom ? "" : (render?.Invoke() ?? "");
    }

    private void RefreshLanguage(UnityEngine.Localization.Locale locale)
    {
        ShowStatus(renderStatus);
        nextHudRefresh = 0f;
        displayedVictorySeconds = -1;
        if (IsFinalVictory) UpdateFinalVictory(PhotonNetwork.Time);
        else if (displayedResult != null) RenderLevelResult();
    }

    private void RenderLevelResult()
    {
        if (centerText == null) return;
        centerText.text = LocalizedUi.Text("Results", "level.completed", "level", displayedResult.LevelIndex + 1) + "\n" +
            LocalizedUi.Text("Common", "stats.time", "time", FormatTime(displayedResult.Time)) + "   " +
            LocalizedUi.Text("Common", "stats.deaths", "deaths", displayedResult.Deaths);
        if (displayedRecord) centerText.text += "\n" + LocalizedUi.Text("Results", "level.new_record");
    }

    // ------------------------------------------------------------------ Eventos de red

    // MonoBehaviourPunCallbacks ya nos registra con PhotonNetwork.AddCallbackTarget(this) en su
    // OnEnable (y nos saca en OnDisable), asi que tambien recibimos los IOnEventCallback.
    public void OnEvent(EventData photonEvent)
    {
        byte eventCode = photonEvent.Code;

        if (eventCode == NetKeys.RespawnAllEventCode)
        {
            object[] data = (object[])photonEvent.CustomData;
            double respawnAt = (double)data[0];
            StartCoroutine(RespawnAt(respawnAt));
        }
    }

    private IEnumerator RespawnAt(double respawnAt)
    {
        if (centerText != null && !LevelFinished) centerText.text = "";

        // Si recibimos una hora que ya paso (mucha latencia), reaparecemos ya mismo.
        while (IsCurrentLevel && !LevelFinished && (IsWaitingForTeam || GameplayTime < respawnAt))
            yield return null;

        if (!IsCurrentLevel || LevelFinished || advancingFromDebug) yield break;

        // Soltamos lo que estabamos pisando y volvemos al punto de aparicion.
        PressureButton.ForceReleaseLocal();
        if (ExitZone.Instance != null) ExitZone.Instance.ForceLeaveLocal();

        PlayerController mine = FindLocalPlayer();
        if (mine != null) mine.Respawn(SpawnPosition(mine.Slot));

        foreach (TemporaryPlatform platform in FindObjectsOfType<TemporaryPlatform>()) platform.ResetNow();

        // Cada bloque lo resetea quien lo controla en este momento.
        foreach (MovableBlock block in MovableBlock.All) block.ResetToSpawn();
    }

    private void TryApplyLevelResult()
    {
        if (LevelFinished || advancingFromDebug || !IsCurrentLevel) return;
        if (!PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(NetKeys.LEVEL_RESULT_KEY, out object value) ||
            !(value is LevelResult result) || result.LevelIndex != levelIndex) return;

        double confirmedAdvanceAt = RoomProps.GetDouble(NetKeys.ADVANCE_AT_KEY, -1);
        int confirmedNextLevel = RoomProps.GetInt(NetKeys.NEXT_LEVEL_KEY, -2);
        if (confirmedAdvanceAt < 0 || (confirmedNextLevel != -1 &&
            (confirmedNextLevel <= levelIndex || confirmedNextLevel >= NetKeys.LEVEL_SCENES.Length))) return;

        OnLevelCompleted(result, confirmedAdvanceAt, confirmedNextLevel);
    }

    private void OnLevelCompleted(LevelResult result, double nextLevelAt, int destinationLevel)
    {
        LevelFinished = true;
        finalTime = result.Time;
        completedLevelIndex = result.LevelIndex;
        nextLevelIndex = destinationLevel;
        advanceAt = nextLevelAt;
        ScheduleAdvance();

        // El perfil local no puede decidir si la partida compartida avanza.
        bool isRecord = false;
        try
        {
            isRecord = SaveSystem.RegisterLevelResult(RoomProps.GetString(NetKeys.MATCH_ID_KEY),
                result.LevelIndex, result.Time, result.Deaths);
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning($"[Transicion] No se pudo guardar el resultado local del nivel {result.LevelIndex}: {exception.Message}");
        }

        if (nextLevelIndex == -1)
        {
            ShowFinalVictory();
        }
        else
        {
            displayedResult = result;
            displayedRecord = isRecord;
            RenderLevelResult();
        }

        Debug.Log($"[Transicion] Resultado confirmado: escena={gameObject.scene.name}, indiceLocal={levelIndex}, completado={completedLevelIndex}, destino={nextLevelIndex}, avance={advanceAt}, Master={PhotonNetwork.MasterClient?.ActorNumber}.");
    }

    private void ShowFinalVictory()
    {
        // CanMove bloquea el input. Pausamos los cuerpos para que tampoco se desplacen por inercia.
        foreach (PlayerController player in PlayerController.All)
        {
            if (player.gameObject.scene == gameObject.scene)
                player.GetComponent<Rigidbody2D>().simulated = false;
        }

        if (centerText == null) return;

        // Reutilizamos el texto y el Canvas del HUD. El panel vive solo en esta escena.
        GameObject overlay = new GameObject("Victoria final", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform panel = (RectTransform)overlay.transform;
        panel.SetParent(centerText.transform.parent, false);
        StretchVictoryRect(panel, Vector2.zero, Vector2.zero);
        Image background = overlay.GetComponent<Image>();
        background.color = new Color(0.06f, 0.08f, 0.14f, 0.94f);
        background.raycastTarget = false;

        centerText.rectTransform.SetParent(panel, false);
        StretchVictoryRect(centerText.rectTransform, new Vector2(40f, 32f), new Vector2(-40f, -32f));
        centerText.color = Color.white;
        centerText.supportRichText = true;
        UpdateFinalVictory(PhotonNetwork.Time);
    }

    private static void StretchVictoryRect(RectTransform rect, Vector2 insetMin, Vector2 insetMax)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = insetMin;
        rect.offsetMax = insetMax;
    }

    private void UpdateFinalVictory(double now)
    {
        if (centerText == null) return;
        int seconds = Mathf.CeilToInt(Mathf.Max(0f, (float)(advanceAt - now)));
        if (seconds == displayedVictorySeconds) return;

        displayedVictorySeconds = seconds;
        int levels = RoomProps.GetInt(NetKeys.MATCH_LEVELS_KEY, 0);
        float time = (float)RoomProps.GetDouble(NetKeys.MATCH_TIME_KEY, 0);
        int deaths = RoomProps.GetInt(NetKeys.MATCH_DEATHS_KEY, 0);
        centerText.text = "<size=76>" + LocalizedUi.Text("Results", "victory.title") + "</size>\n" +
            "<size=40>" + LocalizedUi.Text("Results", "victory.description") + "</size>\n\n<size=36>" +
            LocalizedUi.Text("Results", "stats.levels_completed", "levels", levels) + "\n" +
            LocalizedUi.Text("Results", "stats.total_time", "time", FormatTime(time)) + "\n" +
            LocalizedUi.Text("Results", "stats.total_deaths", "deaths", deaths) + "</size>\n\n<size=32>" +
            LocalizedUi.Text("Results", "victory.return_countdown", "seconds", seconds) + "</size>";
    }

    private void ScheduleAdvance()
    {
        if (advanceRoutine == null) advanceRoutine = StartCoroutine(NextLevelAt());
    }

    private IEnumerator NextLevelAt()
    {
        // Ceder un frame garantiza que ScheduleAdvance ya guardó la referencia a esta corrutina.
        yield return null;
        while (IsCurrentLevel && PhotonNetwork.Time < advanceAt) yield return null;
        // Si el envío falló o venció la espera del eco, reintentar mientras seamos el Master del nivel.
        while (IsCurrentLevel && PhotonNetwork.IsMasterClient && PhotonManager.Instance != null)
        {
            if (!PhotonManager.Instance.IsTransitionPending) GoToNextLevel(completedLevelIndex, nextLevelIndex);
            yield return new WaitForSecondsRealtime(2f);
        }
        advanceRoutine = null;
    }

    private bool GoToNextLevel(int completedIndex, int next)
    {
        if (!IsCurrentLevel || completedIndex != levelIndex || PhotonManager.Instance == null) return false;

        string destination = next >= 0 ? NetKeys.LEVEL_SCENES[next] : NetKeys.MENU_SCENE;
        Debug.Log($"[Transicion] Destino elegido: escena={gameObject.scene.name}, indiceLocal={levelIndex}, lvl={RoomProps.GetInt(NetKeys.LEVEL_KEY, -1)}, completado={completedIndex}, destino={destination}, Master={PhotonNetwork.MasterClient?.ActorNumber}.");
        return next >= 0 ? PhotonManager.Instance.GoToLevel(next) : PhotonManager.Instance.ReturnToMenu();
    }

    // ------------------------------------------------------------------ Cambios en la sala

    public override void OnJoinedRoom()
    {
        // Seamless reconnection: volvimos a la sala estando en la misma escena.
        TryApplyLevelResult();
        RefreshTeamPause();
        if (initialized && !LevelFinished) StartCoroutine(SpawnLocalPlayer(1.0f, true));
        if (statusText != null) statusText.text = "";
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (chat != null) chat.AddSystemLine("chat.master_changed", newMasterClient.NickName);

        // Si el Master anterior se fue antes de terminar de armar el nivel, lo termina el nuevo.
        if (PhotonNetwork.IsMasterClient)
        {
            nextTeamStateRequest = 0f;
            RefreshTeamPause();
            startTimeRequested = false;
            TryApplyLevelResult();
            TryInitializeLevel();
            if (LevelFinished && IsCurrentLevel) ScheduleAdvance();
        }
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        RefreshTeamPause();
        if (chat == null) return;
        if (otherPlayer.IsInactive) chat.AddSystemLine("chat.player_disconnected", otherPlayer.NickName);
        else chat.AddSystemLine("chat.player_left", otherPlayer.NickName);
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        nextTeamStateRequest = 0f;
        RefreshTeamPause();
        if (chat != null) chat.AddSystemLine("chat.player_rejoined", newPlayer.NickName);
    }
}
