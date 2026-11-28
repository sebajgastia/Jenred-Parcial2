using Photon.Pun;
using Photon.Realtime;
using Hashtable = ExitGames.Client.Photon.Hashtable;

// Helpers para leer/escribir Custom Properties sin repetir casteos.
// Custom Room Properties = "la manera mas confiable para trabajar con informacion que debe
// persistir a un cambio de Master Client" (clase MasterClient-Ownership-Disconnect).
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

    // Cantidad de jugadores realmente conectados (los inactivos estan en "soft disconnect").
    public static int ActivePlayerCount()
    {
        int count = 0;
        foreach (Player p in PhotonNetwork.PlayerList)
        {
            if (!p.IsInactive) count++;
        }
        return count;
    }

    public static bool IsBitSet(int mask, int bit)
    {
        return (mask & (1 << bit)) != 0;
    }
}
