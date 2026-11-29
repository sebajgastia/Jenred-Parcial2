using Photon.Pun;
using Photon.Realtime;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// helpers para leer y escribir Room Properties
public static class RoomProps
{
    public static string GetString(string key)
    {
        Room room = PhotonNetwork.CurrentRoom;
        return room != null && room.CustomProperties.TryGetValue(key, out object value) ? value as string : null;
    }

    public static int GetInt(string key, int defaultValue)
    {
        if (PhotonNetwork.CurrentRoom == null) return defaultValue;
        object value;
        if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(key, out value) && value is int)
            return (int)value;
        return defaultValue;
    }

    public static double GetDouble(string key, double defaultValue)
    {
        if (PhotonNetwork.CurrentRoom == null) return defaultValue;
        object value;
        if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(key, out value) && value is double)
            return (double)value;
        return defaultValue;
    }

    public static void Set(string key, object value)
    {
        if (PhotonNetwork.CurrentRoom == null) return;
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { key, value } });
    }

    public static void Set(Hashtable props)
    {
        if (PhotonNetwork.CurrentRoom == null) return;
        PhotonNetwork.CurrentRoom.SetCustomProperties(props);
    }

    public static int GetSlot(Player player)
    {
        if (player == null) return 0;
        object value;
        if (player.CustomProperties.TryGetValue(NetKeys.SLOT_KEY, out value) && value is int)
            return (int)value;
        return 0;
    }

    // no cuenta a los desconectados
    public static int ActivePlayerCount()
    {
        int count = 0;
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (!p.IsInactive) count++;
        }
        return count;
    }

    // sirve para la mascara de niveles completados
    public static bool IsBitSet(int mask, int bit)
    {
        return (mask & (1 << bit)) != 0;
    }
}
