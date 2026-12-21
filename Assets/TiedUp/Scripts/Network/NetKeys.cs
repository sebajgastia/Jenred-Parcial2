public static class NetKeys
{
    // escenas del juego
    public const string MENU_SCENE = "Menu";
    public const string PUN_SCENE_KEY = "curScn";
    public static readonly string[] LEVEL_SCENES = { "Level1_Anterior", "Level2_Anterior", "Level1", "Level2", "Level3" };
    // paquete de cada nivel, en el mismo orden que LEVEL_SCENES
    public static readonly string[] LEVEL_PACKS = { "Pack1", "Pack1", "Pack2", "Pack2", "Pack2" };

    // claves de las Room Properties (las escribe el master)
    public const string LEVEL_KEY = "lvl";
    public const string START_TIME_KEY = "start";
    public const string DOORS_KEY = "doors";
    public const string BUTTONS_KEY = "btns";
    public const string KEYS_KEY = "keys";
    public const string DEATHS_KEY = "deaths";
    public const string LEVEL_RESULT_KEY = "levelResult";
    public const string ADVANCE_AT_KEY = "advanceAt";
    public const string TEAM_PAUSE_AT_KEY = "teamPauseAt";
    public const string TEAM_PAUSED_TIME_KEY = "teamPausedTime";
    public const string NEXT_LEVEL_KEY = "nextLvl";
    public const string MATCH_LEVELS_KEY = "matchLevels";
    public const string MATCH_TIME_KEY = "matchTime";
    public const string MATCH_DEATHS_KEY = "matchDeaths";
    public const string MATCH_ID_KEY = "matchId";
    public const string CHECKPOINT_HOST_KEY = "checkpointHost";
    public const string MATCH_COMPLETED_MASK_KEY = "matchCompletedMask";

    // clave de la Player Property con el slot de cada jugador
    public const string SLOT_KEY = "slot";

    // codigo del evento del chat
    public const byte ChatMessageEventCode = 1;

    // codigo del evento que hace reaparecer a todos
    public const byte RespawnAllEventCode = 2;

    // cantidad de jugadores por sala
    public const int MAX_PLAYERS = 4;
    public const int MIN_PLAYERS = 2;

    // avatar elegido
    public const string AVATAR_KEY = "tiedupAvatar";
    public const string AVATAR_PREF_KEY = "TiedUp.Avatar";

    // un color por slot
    public static readonly UnityEngine.Color[] SLOT_COLORS =
    {
        new UnityEngine.Color(0.94f, 0.33f, 0.31f),
        new UnityEngine.Color(0.26f, 0.60f, 0.96f),
        new UnityEngine.Color(0.40f, 0.80f, 0.42f),
        new UnityEngine.Color(1.00f, 0.80f, 0.20f)
    };

    public static readonly string[] SLOT_NAMES = { "Rojo", "Azul", "Verde", "Amarillo" };

    public static UnityEngine.Color ColorOfSlot(int slot)
    {
        if (slot < 0) slot = 0;
        return SLOT_COLORS[slot % SLOT_COLORS.Length];
    }
}
