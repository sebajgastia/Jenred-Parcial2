using System.Collections;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// GameManager: maneja el flujo de UN nivel en cada cliente.
//  - Cada instancia del juego crea a su propio avatar (PhotonNetwork.Instantiate).
//  - El Master crea los objetos de la sala y define CUANDO empieza el nivel (timestamp).
//  - Escucha los eventos de red (RaiseEvent) de respawn y de nivel completado.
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

    // Los jugadores no pueden moverse hasta que llegue el momento de inicio que definio el Master.
    public bool CanMove
    {
        get
        {
            double startTime = RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1);
            return !LevelFinished && startTime > 0 && PhotonNetwork.Time >= startTime;
        }
    }

    private int levelIndex;
    private float finalTime = -1f;
    private string resultMessage = "";
    private bool spawning;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (PhotonManager.Instance != null) PhotonManager.Instance.OnStatus -= ShowStatus;
    }

    void Start()
    {
        // Si se le da Play directo a la escena del nivel, no hay sala: volvemos al menu.
        if (!PhotonNetwork.InRoom)
        {
            SceneManager.LoadScene(NetKeys.MENU_SCENE);
            return;
        }

        levelIndex = RoomProps.GetInt(NetKeys.LEVEL_KEY, 0);
        if (PhotonManager.Instance != null) PhotonManager.Instance.OnStatus += ShowStatus;
        if (statusText != null) statusText.text = "";
        if (centerText != null) centerText.text = "";

        StartCoroutine(SpawnLocalPlayer(0.3f, false));

        if (PhotonNetwork.IsMasterClient) SetupLevelAsMaster();
    }

    // ------------------------------------------------------------------ Creacion de objetos

    // Cada instancia del juego se encarga de crear a su avatar.
    private IEnumerator SpawnLocalPlayer(float delay, bool isRejoin)
    {
        if (spawning) yield break;
        spawning = true;

        // Esperamos un momento: si nos reconectamos, Photon nos vuelve a mandar los objetos
        // que ya existian (incluido nuestro avatar) y no hay que crearlo dos veces.
        yield return new WaitForSeconds(delay);

        if (PhotonNetwork.InRoom)
        {
            PlayerController mine = FindLocalPlayer();
            if (mine == null)
            {
                Vector3 position = SpawnPosition(RoomProps.GetSlot(PhotonNetwork.LocalPlayer));
                // El prefab debe estar en una carpeta Resources y tener una PhotonView en su raiz.
                PhotonNetwork.Instantiate(playerPrefabName, position, Quaternion.identity, 0);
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
        foreach (PlayerController p in PlayerController.All)
        {
            if (p.photonView.IsMine) return p;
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
        if (!PhotonNetwork.IsMasterClient) return;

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
        if (RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1) < 0)
        {
            RoomProps.Set(NetKeys.START_TIME_KEY, PhotonNetwork.Time + countdownSeconds);
        }
    }

    // ------------------------------------------------------------------ HUD (calculo local)

    void Update()
    {
        if (!PhotonNetwork.InRoom) return;

        // Dato sincronizado: el momento de inicio. Calculo local: cuanto tiempo paso.
        double startTime = RoomProps.GetDouble(NetKeys.START_TIME_KEY, -1);
        double now = PhotonNetwork.Time;

        if (centerText != null && !LevelFinished)
        {
            if (startTime < 0) centerText.text = "Esperando al Master...";
            else if (now < startTime) centerText.text = Mathf.CeilToInt((float)(startTime - now)).ToString();
            else if (now < startTime + 1.0) centerText.text = "¡YA!";
            else centerText.text = "";
        }

        if (timerText != null)
        {
            float elapsed = finalTime >= 0f ? finalTime : (startTime > 0 && now > startTime ? (float)(now - startTime) : 0f);
            timerText.text = FormatTime(elapsed);
        }

        if (infoText != null)
        {
            string info = "Nivel " + (levelIndex + 1) + "   Muertes: " + RoomProps.GetInt(NetKeys.DEATHS_KEY, 0);
            if (LevelNetwork.Instance != null && LevelNetwork.Instance.KeysTotal > 0)
            {
                info += "   Llaves: " + LevelNetwork.Instance.KeysCollected + "/" + LevelNetwork.Instance.KeysTotal;
            }
            float best = SaveSystem.BestTime(levelIndex);
            if (best > 0f) info += "   Tu record: " + FormatTime(best);
            infoText.text = info;
        }

        if (Input.GetKeyDown(KeyCode.Escape) && !ChatUI.IsTyping && PhotonManager.Instance != null)
        {
            PhotonManager.Instance.LeaveRoom();
        }

        // Atajo de prueba (solo Master, en el Editor o builds de desarrollo): saltear nivel.
        if ((Application.isEditor || Debug.isDebugBuild) && PhotonNetwork.IsMasterClient
            && Input.GetKeyDown(KeyCode.F9) && !LevelFinished)
        {
            LevelFinished = true;
            GoToNextLevel();
        }
    }

    public static string FormatTime(float seconds)
    {
        int minutes = (int)(seconds / 60f);
        float rest = seconds - minutes * 60f;
        return string.Format("{0:00}:{1:00.00}", minutes, rest);
    }

    private void ShowStatus(string message)
    {
        if (statusText != null) statusText.text = PhotonNetwork.InRoom ? "" : message;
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
        else if (eventCode == NetKeys.LevelCompleteEventCode)
        {
            object[] data = (object[])photonEvent.CustomData;
            LevelResult result = (LevelResult)data[0]; // nuestro tipo personalizado
            double nextLevelAt = (double)data[1];
            OnLevelCompleted(result, nextLevelAt);
        }
    }

    private IEnumerator RespawnAt(double respawnAt)
    {
        if (centerText != null && !LevelFinished) centerText.text = "";

        // Si recibimos una hora que ya paso (mucha latencia), reaparecemos ya mismo.
        while (PhotonNetwork.Time < respawnAt) yield return null;

        if (LevelFinished) yield break;

        // Soltamos lo que estabamos pisando y volvemos al punto de aparicion.
        PressureButton.ForceReleaseLocal();
        if (ExitZone.Instance != null) ExitZone.Instance.ForceLeaveLocal();

        PlayerController mine = FindLocalPlayer();
        if (mine != null) mine.Respawn(SpawnPosition(mine.Slot));

        foreach (TemporaryPlatform platform in FindObjectsOfType<TemporaryPlatform>()) platform.ResetNow();

        // Cada bloque lo resetea quien lo controla en este momento.
        foreach (MovableBlock block in MovableBlock.All) block.ResetToSpawn();
    }

    private void OnLevelCompleted(LevelResult result, double nextLevelAt)
    {
        if (LevelFinished) return;
        LevelFinished = true;
        finalTime = result.Time;

        // Guardado local entre sesiones (serializacion a JSON encriptado).
        bool isRecord = SaveSystem.RegisterLevelResult(result.LevelIndex, result.Time, result.Deaths);

        resultMessage = "¡NIVEL " + (result.LevelIndex + 1) + " COMPLETADO!\n" +
                        "Tiempo: " + FormatTime(result.Time) + "   Muertes: " + result.Deaths +
                        (isRecord ? "\n¡Nuevo record personal!" : "");
        if (centerText != null) centerText.text = resultMessage;

        StartCoroutine(NextLevelAt(nextLevelAt));
    }

    private IEnumerator NextLevelAt(double nextLevelAt)
    {
        while (PhotonNetwork.Time < nextLevelAt) yield return null;

        // Lo hace quien sea Master EN ESTE MOMENTO (puede no ser el que completo el nivel).
        if (PhotonNetwork.IsMasterClient) GoToNextLevel();
    }

    private void GoToNextLevel()
    {
        if (PhotonManager.Instance == null) return;

        // LiveOps: saltea los niveles deshabilitados.
        int next = LiveOpsManager.NextEnabledLevel(levelIndex);
        if (next >= 0) PhotonManager.Instance.GoToLevel(next);
        else PhotonManager.Instance.ReturnToMenu();
    }

    // ------------------------------------------------------------------ Cambios en la sala

    public override void OnJoinedRoom()
    {
        // Seamless reconnection: volvimos a la sala estando en la misma escena.
        StartCoroutine(SpawnLocalPlayer(1.0f, true));
        if (statusText != null) statusText.text = "";
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (chat != null) chat.AddSystemLine("Nuevo Master Client: " + newMasterClient.NickName);

        // Si el Master anterior se fue antes de terminar de armar el nivel, lo termina el nuevo.
        if (PhotonNetwork.IsMasterClient)
        {
            SetupLevelAsMaster();
            if (LevelFinished) StartCoroutine(NextLevelAt(PhotonNetwork.Time + 2.0));
        }
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (chat == null) return;
        if (otherPlayer.IsInactive) chat.AddSystemLine(otherPlayer.NickName + " perdio la conexion (puede volver).");
        else chat.AddSystemLine(otherPlayer.NickName + " salio de la partida.");
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (chat != null) chat.AddSystemLine(newPlayer.NickName + " volvio a la partida.");
    }
}
