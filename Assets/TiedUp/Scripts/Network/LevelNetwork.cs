using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// LevelNetwork: el "arbitro" del nivel.
//
// Es un ROOM OBJECT (lo crea el Master con PhotonNetwork.InstantiateRoomObject): no pertenece a
// ningun actor, asi que si el Master se va, el objeto sigue existiendo y lo controla el nuevo Master.
//
// Flujo de cada interaccion:
//   Dueño del avatar detecta algo (local)  ->  RPC al MasterClient  ->  el Master valida y decide
//   ->  el resultado se guarda en Custom Room Properties (estado) o se avisa con RPC / RaiseEvent (evento)
//   ->  todos los clientes aplican el mismo resultado.
//
// El MasterClient NO es un servidor: es un cliente con un titulo especial. Por eso todo el estado
// importante vive en Custom Room Properties, que Photon conserva aunque cambie el Master.
public class LevelNetwork : MonoBehaviourPunCallbacks
{
    public static LevelNetwork Instance { get; private set; }

    [Tooltip("Segundos entre que alguien muere y todo el equipo reaparece.")]
    public float respawnDelay = 1.2f;
    [Tooltip("Segundos entre que se completa el nivel y se carga el siguiente.")]
    public float nextLevelDelay = 5f;

    // Objetos de la escena, indexados por su id
    private readonly Dictionary<int, PressureButton> buttons = new Dictionary<int, PressureButton>();
    private readonly Dictionary<int, Door> doors = new Dictionary<int, Door>();
    private readonly Dictionary<int, KeyPickup> keys = new Dictionary<int, KeyPickup>();
    private readonly Dictionary<int, TemporaryPlatform> platforms = new Dictionary<int, TemporaryPlatform>();
    private int allKeysMask;

    // ---------- Estado que solo usa el Master para decidir ----------
    // buttonId -> (actorNumber -> momento en que lo apreto, en tiempo de servidor)
    private readonly Dictionary<int, Dictionary<int, double>> pressers = new Dictionary<int, Dictionary<int, double>>();
    private readonly HashSet<int> actorsInExit = new HashSet<int>();
    private readonly Dictionary<int, double> platformBusyUntil = new Dictionary<int, double>();
    private double respawnScheduledFor = -1;
    private bool completionSent;

    // Copia local del Master de lo que ya escribio en las Room Properties.
    // (Las properties se actualizan cuando el servidor confirma; mientras tanto decidimos con esta copia.)
    private int masterDoorsMask;
    private int masterButtonsMask;
    private int masterKeysMask;
    private int masterDeaths;

    void Awake()
    {
        Instance = this;

        foreach (PressureButton b in FindObjectsOfType<PressureButton>()) buttons[b.id] = b;
        foreach (Door d in FindObjectsOfType<Door>()) doors[d.id] = d;
        foreach (TemporaryPlatform p in FindObjectsOfType<TemporaryPlatform>()) platforms[p.id] = p;
        foreach (KeyPickup k in FindObjectsOfType<KeyPickup>())
        {
            keys[k.id] = k;
            allKeysMask |= 1 << k.id;
        }
    }

    void Start()
    {
        if (PhotonNetwork.IsMasterClient) InitMasterState();
        ApplyRoomState();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // El Master (nuevo o viejo) arranca leyendo lo que esta guardado en la sala.
    private void InitMasterState()
    {
        masterDoorsMask = RoomProps.GetInt(NetKeys.DOORS_KEY, 0);
        masterButtonsMask = RoomProps.GetInt(NetKeys.BUTTONS_KEY, 0);
        masterKeysMask = RoomProps.GetInt(NetKeys.KEYS_KEY, 0);
        masterDeaths = RoomProps.GetInt(NetKeys.DEATHS_KEY, 0);
        pressers.Clear();
        actorsInExit.Clear();
        platformBusyUntil.Clear();
        respawnScheduledFor = -1;
    }

    // ================================================================== AVISOS (cualquier cliente -> Master)
    // Uso RPC porque son eventos puntuales ("pise el boton", "mori"), no estado continuo.
    // RpcTarget.MasterClient: el mensaje solo le llega al Master, que es quien decide.

    public void ReportButton(int buttonId, bool pressed)
    {
        photonView.RPC(nameof(RPC_ButtonReport), RpcTarget.MasterClient, buttonId, pressed);
    }

    public void ReportExit(bool inside)
    {
        photonView.RPC(nameof(RPC_ExitReport), RpcTarget.MasterClient, inside);
    }

    public void ReportKey(int keyId)
    {
        photonView.RPC(nameof(RPC_KeyReport), RpcTarget.MasterClient, keyId);
    }

    public void ReportPlatform(int platformId)
    {
        photonView.RPC(nameof(RPC_PlatformReport), RpcTarget.MasterClient, platformId);
    }

    public void ReportDeath()
    {
        photonView.RPC(nameof(RPC_DeathReport), RpcTarget.MasterClient);
    }

    // ================================================================== BOTONES Y PUERTAS (Master)

    [PunRPC]
    private void RPC_ButtonReport(int buttonId, bool pressed, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive) return;
        if (pressed && GameManager.Instance != null && GameManager.Instance.IsWaitingForTeam) return;

        Dictionary<int, double> actors;
        if (!pressers.TryGetValue(buttonId, out actors))
        {
            actors = new Dictionary<int, double>();
            pressers[buttonId] = actors;
        }

        int actor = info.Sender.ActorNumber;
        if (pressed)
        {
            // info.SentServerTime = CUANDO lo apreto segun el reloj de Photon (no cuando me llego).
            // Asi comparar dos pulsaciones es justo aunque un jugador tenga mas latencia que otro.
            if (!actors.ContainsKey(actor)) actors[actor] = info.SentServerTime;
        }
        else
        {
            actors.Remove(actor);
        }

        EvaluateDoors();
    }

    private bool IsButtonPressed(int buttonId)
    {
        Dictionary<int, double> actors;
        return pressers.TryGetValue(buttonId, out actors) && actors.Count > 0;
    }

    // Momento de la primera pulsacion vigente de un boton.
    private double FirstPressTime(int buttonId)
    {
        double first = double.MaxValue;
        Dictionary<int, double> actors;
        if (pressers.TryGetValue(buttonId, out actors))
        {
            foreach (KeyValuePair<int, double> pair in actors)
            {
                if (pair.Value < first) first = pair.Value;
            }
        }
        return first;
    }

    private void EvaluateDoors()
    {
        int newButtons = 0;
        foreach (KeyValuePair<int, PressureButton> pair in buttons)
        {
            if (IsButtonPressed(pair.Key)) newButtons |= 1 << pair.Key;
        }

        int newDoors = 0;
        foreach (KeyValuePair<int, Door> pair in doors)
        {
            Door door = pair.Value;
            bool open = false;

            if (door.buttonIds.Length > 0)
            {
                bool all = true;
                bool any = false;
                double earliest = double.MaxValue;
                double latest = double.MinValue;

                foreach (int buttonId in door.buttonIds)
                {
                    if (IsButtonPressed(buttonId))
                    {
                        any = true;
                        double t = FirstPressTime(buttonId);
                        if (t < earliest) earliest = t;
                        if (t > latest) latest = t;
                    }
                    else
                    {
                        all = false;
                    }
                }

                if (door.mode == DoorMode.Simultaneous)
                {
                    // Una vez abierta, queda abierta (el bit ya esta guardado).
                    open = RoomProps.IsBitSet(masterDoorsMask, door.id);

                    // "Apretar los botones al mismo tiempo": comparamos los timestamps de envio.
                    if (!open && all && (latest - earliest) <= door.simultaneousWindow) open = true;
                }
                else
                {
                    open = door.requireAllButtons ? all : any;
                }
            }

            if (open) newDoors |= 1 << door.id;
        }

        if (newButtons == masterButtonsMask && newDoors == masterDoorsMask) return;

        masterButtonsMask = newButtons;
        masterDoorsMask = newDoors;

        // Estado -> Custom Room Properties: le llega a todos, queda guardado para quien se
        // reconecte y sobrevive a un cambio de Master.
        RoomProps.Set(new Hashtable
        {
            { NetKeys.BUTTONS_KEY, newButtons },
            { NetKeys.DOORS_KEY, newDoors }
        });
    }

    // ================================================================== LLAVES (Master)

    [PunRPC]
    private void RPC_KeyReport(int keyId, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive ||
            GameManager.Instance == null || !GameManager.Instance.CanMove) return;

        // Concurrencia: si dos jugadores la tocan a la vez llegan dos avisos.
        // El primero la agarra; el segundo encuentra el bit ya prendido y se ignora.
        if (RoomProps.IsBitSet(masterKeysMask, keyId)) return;

        masterKeysMask |= 1 << keyId;
        RoomProps.Set(NetKeys.KEYS_KEY, masterKeysMask);
        CheckExit();
    }

    // ================================================================== SALIDA (Master)

    [PunRPC]
    private void RPC_ExitReport(bool inside, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive) return;

        if (inside) actorsInExit.Add(info.Sender.ActorNumber);
        else actorsInExit.Remove(info.Sender.ActorNumber);

        CheckExit();
    }

    private void CheckExit()
    {
        GameManager game = GameManager.Instance;
        if (!PhotonNetwork.IsMasterClient || completionSent || game == null || !game.CanMove) return;
        if ((masterKeysMask & allKeysMask) != allKeysMask) return;

        int active = 0;
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (p.IsInactive) continue;
            active++;
            if (!actorsInExit.Contains(p.ActorNumber)) return;
        }
        if (active < NetKeys.MIN_PLAYERS) return;

        CompleteLevel(game);
    }

    private void CompleteLevel(GameManager game)
    {
        if (!PhotonNetwork.IsMasterClient || !game.CanMove ||
            RoomProps.ActivePlayerCount() < NetKeys.MIN_PLAYERS) return;
        double now = PhotonNetwork.Time;
        double startTime = RoomProps.GetDouble(NetKeys.START_TIME_KEY, game.GameplayTime);

        LevelResult result = new LevelResult();
        result.LevelIndex = game.LevelIndex;
        result.Deaths = masterDeaths;
        result.Time = (float)(game.GameplayTime - startTime);

        // El Master fija el destino con la máscara de LiveOps vigente al confirmar la victoria.
        int nextLevel = LiveOpsManager.NextEnabledLevel(result.LevelIndex);
        double advanceAt = now + (nextLevel < 0 ? game.FinalVictoryDuration : nextLevelDelay);
        Hashtable resultProperties = new Hashtable
        {
            { NetKeys.LEVEL_RESULT_KEY, result },
            { NetKeys.ADVANCE_AT_KEY, advanceAt },
            { NetKeys.NEXT_LEVEL_KEY, nextLevel },
            { NetKeys.MATCH_LEVELS_KEY, RoomProps.GetInt(NetKeys.MATCH_LEVELS_KEY, 0) + 1 },
            { NetKeys.MATCH_TIME_KEY, RoomProps.GetDouble(NetKeys.MATCH_TIME_KEY, 0) + result.Time },
            { NetKeys.MATCH_DEATHS_KEY, RoomProps.GetInt(NetKeys.MATCH_DEATHS_KEY, 0) + result.Deaths },
            { NetKeys.MATCH_COMPLETED_MASK_KEY, RoomProps.GetInt(NetKeys.MATCH_COMPLETED_MASK_KEY, 0) | (1 << result.LevelIndex) }
        };

        // CAS: el resultado y los acumulados se confirman juntos, una vez para este nivel.
        // Así también se recuperan si un cliente se reincorpora o cambia el Master.
        Hashtable expectedProperties = new Hashtable
        {
            { NetKeys.LEVEL_KEY, result.LevelIndex },
            { NetKeys.START_TIME_KEY, startTime },
            { NetKeys.TEAM_PAUSE_AT_KEY, -1.0 },
            { NetKeys.ADVANCE_AT_KEY, -1.0 }
        };
        completionSent = PhotonNetwork.CurrentRoom.SetCustomProperties(resultProperties, expectedProperties);
        if (completionSent)
        {
            Debug.Log($"[Transicion] Resultado enviado: completado={result.LevelIndex}, destino={nextLevel}, avance={advanceAt}, Master={PhotonNetwork.MasterClient?.ActorNumber}.");
        }
    }

    // ================================================================== PLATAFORMAS TEMPORALES

    [PunRPC]
    private void RPC_PlatformReport(int platformId, PhotonMessageInfo info)
    {
        GameManager game = GameManager.Instance;
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive || game == null ||
            game.TeamWaitExpired || (!game.CanMove && !game.IsWaitingForTeam)) return;

        TemporaryPlatform platform;
        if (!platforms.TryGetValue(platformId, out platform)) return;

        // Si ya esta cayendo (otro jugador la piso antes), ignoramos el segundo aviso.
        double busyUntil;
        if (platformBusyUntil.TryGetValue(platformId, out busyUntil) && game.GameplayTime < busyUntil) return;

        // Un contacto en tránsito conserva su caída pendiente en el reloj de juego congelado.
        double fallAt = game.GameplayTime + platform.fallDelay;
        platformBusyUntil[platformId] = fallAt + platform.respawnDelay;

        // RpcTarget.All: todas las instancias reciben el mismo momento de caida.
        photonView.RPC(nameof(RPC_PlatformFall), RpcTarget.All, platformId, fallAt);
    }

    [PunRPC]
    private void RPC_PlatformFall(int platformId, double fallAt)
    {
        TemporaryPlatform platform;
        if (platforms.TryGetValue(platformId, out platform)) platform.ScheduleFall(fallAt);
    }

    // ================================================================== MUERTE Y RESPAWN

    [PunRPC]
    private void RPC_DeathReport(PhotonMessageInfo info)
    {
        GameManager game = GameManager.Instance;
        if (!PhotonNetwork.IsMasterClient || completionSent || info.Sender == null ||
            info.Sender.IsInactive || game == null || game.LevelFinished || game.TeamWaitExpired) return;
        // Una muerte enviada antes de parar la física puede llegar mientras el equipo espera.
        if (!game.CanMove && !game.IsWaitingForTeam) return;

        // Si dos jugadores mueren casi juntos llegan dos avisos: contamos una sola muerte
        // y programamos un solo respawn. Una muerte que ocurrio ANTES del respawn ya programado
        // (segun el timestamp de envio) queda cubierta por ese mismo respawn.
        if (respawnScheduledFor > 0 && game.GetGameplayTime(info.SentServerTime) < respawnScheduledFor) return;

        masterDeaths++;
        RoomProps.Set(NetKeys.DEATHS_KEY, masterDeaths);

        respawnScheduledFor = game.GameplayTime + respawnDelay;

        // RaiseEvent: evento de partida que no depende de un objeto en particular.
        // Mandamos el MOMENTO del respawn para que todos reaparezcan en el mismo instante.
        object[] content = new object[] { respawnScheduledFor };
        RaiseEventOptions raiseEventOptions = new RaiseEventOptions
            { Receivers = ReceiverGroup.All };

        PhotonNetwork.RaiseEvent(
            NetKeys.RespawnAllEventCode,
            content,
            raiseEventOptions,
            SendOptions.SendReliable);
    }

    // ================================================================== APLICAR ESTADO (todos los clientes)

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        ApplyRoomState();
        if (propertiesThatChanged.ContainsKey(NetKeys.TEAM_PAUSE_AT_KEY))
        {
            // Si ganó la escritura de pausa, una solicitud de resultado anterior pudo fallar su CAS.
            if (RoomProps.GetDouble(NetKeys.TEAM_PAUSE_AT_KEY, -1) >= 0 &&
                RoomProps.GetDouble(NetKeys.ADVANCE_AT_KEY, -1) < 0) completionSent = false;
            CheckExit();
        }
    }

    private void ApplyRoomState()
    {
        int doorsMask = RoomProps.GetInt(NetKeys.DOORS_KEY, 0);
        int buttonsMask = RoomProps.GetInt(NetKeys.BUTTONS_KEY, 0);
        int keysMask = RoomProps.GetInt(NetKeys.KEYS_KEY, 0);

        foreach (KeyValuePair<int, Door> pair in doors)
            pair.Value.SetOpen(RoomProps.IsBitSet(doorsMask, pair.Key));

        foreach (KeyValuePair<int, PressureButton> pair in buttons)
            pair.Value.SetPressedVisual(RoomProps.IsBitSet(buttonsMask, pair.Key));

        foreach (KeyValuePair<int, KeyPickup> pair in keys)
            pair.Value.SetCollected(RoomProps.IsBitSet(keysMask, pair.Key));

        if (ExitZone.Instance != null)
            ExitZone.Instance.SetUnlocked((keysMask & allKeysMask) == allKeysMask);
    }

    public int KeysTotal { get { return keys.Count; } }

    public int KeysCollected
    {
        get
        {
            int mask = RoomProps.GetInt(NetKeys.KEYS_KEY, 0);
            int count = 0;
            foreach (KeyValuePair<int, KeyPickup> pair in keys)
            {
                if (RoomProps.IsBitSet(mask, pair.Key)) count++;
            }
            return count;
        }
    }

    // ================================================================== CAMBIOS EN LA SALA

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (!PhotonNetwork.IsMasterClient) return;

        // Un jugador que se fue (o quedo inactivo) ya no esta pisando nada.
        foreach (KeyValuePair<int, Dictionary<int, double>> pair in pressers)
            pair.Value.Remove(otherPlayer.ActorNumber);
        actorsInExit.Remove(otherPlayer.ActorNumber);

        EvaluateDoors();
        CheckExit();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        // Photon NO le pasa al nuevo Master lo que el anterior tenia en memoria.
        //  - Lo persistente (puertas, llaves, muertes) lo lee de las Room Properties.
        //  - Lo momentaneo (quien pisa que) se lo vuelve a mandar cada cliente.
        if (PhotonNetwork.IsMasterClient) InitMasterState();

        PressureButton.ResendLocalState();
        if (ExitZone.Instance != null) ExitZone.Instance.ResendLocalState();
    }
}
