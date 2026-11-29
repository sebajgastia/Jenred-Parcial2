using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// arbitro del nivel: los clientes avisan por RPC, el master decide y publica el resultado
public class LevelNetwork : MonoBehaviourPunCallbacks
{
    public static LevelNetwork Instance { get; private set; }

    [Tooltip("Segundos entre que alguien muere y todo el equipo reaparece.")]
    public float respawnDelay = 1.2f;
    [Tooltip("Segundos entre que se completa el nivel y se carga el siguiente.")]
    public float nextLevelDelay = 5f;

    private readonly Dictionary<int, PressureButton> buttons = new Dictionary<int, PressureButton>();
    private readonly Dictionary<int, Door> doors = new Dictionary<int, Door>();
    private readonly Dictionary<int, KeyPickup> keys = new Dictionary<int, KeyPickup>();
    private readonly Dictionary<int, TemporaryPlatform> platforms = new Dictionary<int, TemporaryPlatform>();
    private int allKeysMask;

    private readonly Dictionary<int, Dictionary<int, double>> pressers = new Dictionary<int, Dictionary<int, double>>();
    private readonly HashSet<int> actorsInExit = new HashSet<int>();
    private readonly Dictionary<int, double> platformBusyUntil = new Dictionary<int, double>();
    private double respawnScheduledFor = -1;
    private bool completionSent;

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

    // 0.6s era muy justo con la latencia, dos jugadores casi nunca llegaban a tiempo
    private const float MinSimultaneousWindow = 1.5f;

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

    // los clientes solo avisan al master, no deciden nada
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

    [PunRPC]
    // el master guarda quien aprieta cada boton y a que hora (SentServerTime)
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

    // calcula que puertas estan abiertas segun los botones apretados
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

                // simultaneo: los botones tienen que apretarse casi a la vez, despues queda abierta
                if (door.mode == DoorMode.Simultaneous)
                {
                    open = RoomProps.IsBitSet(masterDoorsMask, door.id);

                    if (!open && all && (latest - earliest) <= Mathf.Max(door.simultaneousWindow, MinSimultaneousWindow)) open = true;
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

        RoomProps.Set(new Hashtable
        {
            { NetKeys.BUTTONS_KEY, newButtons },
            { NetKeys.DOORS_KEY, newDoors }
        });
    }

    [PunRPC]
    // la primera llave que llega al master es la que cuenta
    private void RPC_KeyReport(int keyId, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive ||
            GameManager.Instance == null || !GameManager.Instance.CanMove) return;

        if (RoomProps.IsBitSet(masterKeysMask, keyId)) return;

        masterKeysMask |= 1 << keyId;
        RoomProps.Set(NetKeys.KEYS_KEY, masterKeysMask);
        CheckExit();
    }

    [PunRPC]
    private void RPC_ExitReport(bool inside, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive) return;

        if (inside) actorsInExit.Add(info.Sender.ActorNumber);
        else actorsInExit.Remove(info.Sender.ActorNumber);

        CheckExit();
    }

    // la salida se abre con todas las llaves y todos los jugadores adentro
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

    // el master arma el LevelResult y lo publica en la sala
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

        Hashtable expectedProperties = new Hashtable
        {
            { NetKeys.LEVEL_KEY, result.LevelIndex },
            { NetKeys.START_TIME_KEY, startTime },
            { NetKeys.TEAM_PAUSE_AT_KEY, -1.0 },
            { NetKeys.ADVANCE_AT_KEY, -1.0 }
        };
        completionSent = PhotonNetwork.CurrentRoom.SetCustomProperties(resultProperties, expectedProperties);
    }

    [PunRPC]
    // el master decide cuando cae la plataforma y avisa a todos
    private void RPC_PlatformReport(int platformId, PhotonMessageInfo info)
    {
        GameManager game = GameManager.Instance;
        if (!PhotonNetwork.IsMasterClient || info.Sender == null || info.Sender.IsInactive || game == null ||
            game.TeamWaitExpired || (!game.CanMove && !game.IsWaitingForTeam)) return;

        TemporaryPlatform platform;
        if (!platforms.TryGetValue(platformId, out platform)) return;

        double busyUntil;
        if (platformBusyUntil.TryGetValue(platformId, out busyUntil) && game.GameplayTime < busyUntil) return;

        double fallAt = game.GameplayTime + platform.fallDelay;
        platformBusyUntil[platformId] = fallAt + platform.respawnDelay;

        photonView.RPC(nameof(RPC_PlatformFall), RpcTarget.All, platformId, fallAt);
    }

    [PunRPC]
    private void RPC_PlatformFall(int platformId, double fallAt)
    {
        TemporaryPlatform platform;
        if (platforms.TryGetValue(platformId, out platform)) platform.ScheduleFall(fallAt);
    }

    [PunRPC]
    // una muerte hace reaparecer a todo el equipo, si ya hay un respawn en camino se ignora
    private void RPC_DeathReport(PhotonMessageInfo info)
    {
        GameManager game = GameManager.Instance;
        if (!PhotonNetwork.IsMasterClient || completionSent || info.Sender == null ||
            info.Sender.IsInactive || game == null || game.LevelFinished || game.TeamWaitExpired) return;

        if (!game.CanMove && !game.IsWaitingForTeam) return;

        if (respawnScheduledFor > 0 && game.GetGameplayTime(info.SentServerTime) < respawnScheduledFor) return;

        masterDeaths++;
        RoomProps.Set(NetKeys.DEATHS_KEY, masterDeaths);

        respawnScheduledFor = game.GameplayTime + respawnDelay;

        object[] content = new object[] { respawnScheduledFor };
        // evento para todos con el momento en que reaparecen
        RaiseEventOptions raiseEventOptions = new RaiseEventOptions
            { Receivers = ReceiverGroup.All };

        PhotonNetwork.RaiseEvent(
            NetKeys.RespawnAllEventCode,
            content,
            raiseEventOptions,
            SendOptions.SendReliable);
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        ApplyRoomState();
        if (propertiesThatChanged.ContainsKey(NetKeys.TEAM_PAUSE_AT_KEY))
        {
            if (RoomProps.GetDouble(NetKeys.TEAM_PAUSE_AT_KEY, -1) >= 0 &&
                RoomProps.GetDouble(NetKeys.ADVANCE_AT_KEY, -1) < 0) completionSent = false;
            CheckExit();
        }
    }

    // todos los clientes muestran el estado que viene en las Room Properties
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

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (!PhotonNetwork.IsMasterClient) return;

        foreach (KeyValuePair<int, Dictionary<int, double>> pair in pressers)
            pair.Value.Remove(otherPlayer.ActorNumber);
        actorsInExit.Remove(otherPlayer.ActorNumber);

        EvaluateDoors();
        CheckExit();
    }

    // el nuevo master reconstruye su estado y cada cliente reenvia lo que esta pisando
    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (PhotonNetwork.IsMasterClient) InitMasterState();

        PressureButton.ResendLocalState();
        if (ExitZone.Instance != null) ExitZone.Instance.ResendLocalState();
    }
}
