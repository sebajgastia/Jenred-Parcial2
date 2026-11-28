// Constantes compartidas por todo el juego.
// El profesor recomienda centralizar los codigos de evento y las keys en un solo lugar
// para no repetirlos (RaiseEvent: "es recomendable definirlo como constante").
public static class NetKeys
{
    // ---------- Escenas ----------
    public const string MENU_SCENE = "Menu";
    public const string PUN_SCENE_KEY = "curScn";
    public static readonly string[] LEVEL_SCENES = { "Level1", "Level2" };

    // ---------- Custom Room Properties (sobreviven a un cambio de Master Client) ----------
    public const string LEVEL_KEY = "lvl";          // int: indice del nivel actual (-1 = todavia en el menu)
    public const string START_TIME_KEY = "start";   // double: PhotonNetwork.Time en el que arranca el nivel
    public const string DOORS_KEY = "doors";        // int (mascara de bits): puertas abiertas
    public const string BUTTONS_KEY = "btns";       // int (mascara de bits): botones presionados
    public const string KEYS_KEY = "keys";          // int (mascara de bits): llaves agarradas
    public const string DEATHS_KEY = "deaths";      // int: muertes del equipo en el nivel
    public const string LEVEL_MASK_KEY = "lvlMask"; // int (mascara de bits): niveles habilitados (LiveOps)
    public const string LEVEL_RESULT_KEY = "levelResult"; // LevelResult confirmado del nivel actual
    public const string ADVANCE_AT_KEY = "advanceAt"; // double: próxima escena, -1 mientras se juega
    public const string TEAM_PAUSE_AT_KEY = "teamPauseAt"; // double: reloj Photon, -1 en juego, -2 si se abortó
    public const string TEAM_PAUSED_TIME_KEY = "teamPausedTime"; // double: espera acumulada en este nivel
    public const string NEXT_LEVEL_KEY = "nextLvl"; // int: destino confirmado, -1 si hubo victoria final
    public const string MATCH_LEVELS_KEY = "matchLevels"; // int: niveles completados en esta partida
    public const string MATCH_TIME_KEY = "matchTime"; // double: suma de tiempos de los niveles completados
    public const string MATCH_DEATHS_KEY = "matchDeaths"; // int: suma de muertes de esos niveles
    public const string MATCH_ID_KEY = "matchId";
    public const string CHECKPOINT_HOST_KEY = "checkpointHost";
    public const string MATCH_COMPLETED_MASK_KEY = "matchCompletedMask";

    // ---------- Custom Player Properties ----------
    public const string SLOT_KEY = "slot";          // int: lugar/color del jugador (lo asigna el Master)
    public const string PROFILE_ID_KEY = "profileId";

    // ---------- Codigos de RaiseEvent (byte, unicos, menores a 200) ----------
    public const byte ChatMessageEventCode = 1;
    public const byte RespawnAllEventCode = 2;

    // ---------- Juego ----------
    public const int MAX_PLAYERS = 4;
    public const int MIN_PLAYERS = 2;

    public const string AVATAR_KEY = "tiedupAvatar";
    public const string AVATAR_PREF_KEY = "TiedUp.Avatar";

    public static readonly UnityEngine.Color[] SLOT_COLORS =
    {
        new UnityEngine.Color(0.94f, 0.33f, 0.31f), // 0 rojo
        new UnityEngine.Color(0.26f, 0.60f, 0.96f), // 1 azul
        new UnityEngine.Color(0.40f, 0.80f, 0.42f), // 2 verde
        new UnityEngine.Color(1.00f, 0.80f, 0.20f)  // 3 amarillo
    };

    public static readonly string[] SLOT_NAMES = { "Rojo", "Azul", "Verde", "Amarillo" };

    public static UnityEngine.Color ColorOfSlot(int slot)
    {
        if (slot < 0) slot = 0;
        return SLOT_COLORS[slot % SLOT_COLORS.Length];
    }
}
