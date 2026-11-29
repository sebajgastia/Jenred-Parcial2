using ExitGames.Client.Photon;

[System.Serializable]
// tipo propio que se manda por red (custom type de Photon)
public class LevelResult
{
    public int LevelIndex;
    public int Deaths;
    public float Time;

    private static bool registered;

    // se registra una sola vez con un byte que lo identifica
    public static void Register()
    {
        if (registered) return;

        PhotonPeer.RegisterType(typeof(LevelResult), (byte)'L', SerializeLevelResult, DeserializeLevelResult);
        registered = true;
    }

    private static short SerializeLevelResult(StreamBuffer outStream, object customobject)
    {
        LevelResult result = (LevelResult)customobject;
        // tres datos de 4 bytes
        byte[] bytes = new byte[4 + 4 + 4];

        lock (bytes)
        {
            int index = 0;
            Protocol.Serialize(result.LevelIndex, bytes, ref index);
            Protocol.Serialize(result.Deaths, bytes, ref index);
            Protocol.Serialize(result.Time, bytes, ref index);
            outStream.Write(bytes, 0, bytes.Length);
        }
        return (short)bytes.Length;
    }

    private static object DeserializeLevelResult(StreamBuffer inStream, short length)
    {
        LevelResult result = new LevelResult();
        byte[] bytes = new byte[length];
        inStream.Read(bytes, 0, length);

        int index = 0;
        Protocol.Deserialize(out result.LevelIndex, bytes, ref index);
        Protocol.Deserialize(out result.Deaths, bytes, ref index);
        Protocol.Deserialize(out result.Time, bytes, ref index);

        return result;
    }
}
