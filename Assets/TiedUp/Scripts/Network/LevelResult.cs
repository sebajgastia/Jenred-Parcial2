using ExitGames.Client.Photon; // Necesario para la serializacion

// "Custom Package" (clase Sync): Photon solo serializa datos sencillos.
// Para mandar una clase propia hay que registrarla con PhotonPeer.RegisterType e indicarle
// como pasarla a bytes y como reconstruirla. Lo usamos para el resultado del nivel.
[System.Serializable]
public class LevelResult
{
    public int LevelIndex;
    public int Deaths;
    public float Time;

    private static bool registered;

    // Se llama una sola vez, al inicio de la conexion (PhotonManager.Awake).
    public static void Register()
    {
        if (registered) return;
        // Registramos el tipo personalizado (tipo, etiqueta unica, serializar, deserializar)
        PhotonPeer.RegisterType(typeof(LevelResult), (byte)'L', SerializeLevelResult, DeserializeLevelResult);
        registered = true;
    }

    private static short SerializeLevelResult(StreamBuffer outStream, object customobject)
    {
        LevelResult result = (LevelResult)customobject;
        byte[] bytes = new byte[4 + 4 + 4]; // int + int + float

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

        // CRITICO: mismo orden que en la serializacion
        int index = 0;
        Protocol.Deserialize(out result.LevelIndex, bytes, ref index);
        Protocol.Deserialize(out result.Deaths, bytes, ref index);
        Protocol.Deserialize(out result.Time, bytes, ref index);

        return result;
    }
}
