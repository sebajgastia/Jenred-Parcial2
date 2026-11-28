using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

// Serializacion y guardado de datos entre sesiones (clase Serializacion / APIs / Cheats).
// Objeto -> JSON (Newtonsoft) -> encriptacion XOR -> archivo. Y el camino inverso para cargar.

[System.Serializable]
public class PlayerSaveData
{
    [JsonProperty("nickname")] public string Nickname = "";
    [JsonProperty("levels_completed")] public int LevelsCompleted = 0;
    [JsonProperty("total_deaths")] public int TotalDeaths = 0;
    [JsonProperty("best_times")] public List<float> BestTimes = new List<float>();
    [JsonProperty("player_id")] public string PlayerId;
    [JsonProperty("applied_results")] public List<string> AppliedResults = new List<string>();

    // Constructor vacio (obligatorio para deserializar)
    public PlayerSaveData() { }
}

public static class JsonDataHandler
{
    // 1. METODO DE SERIALIZACION (Guardar objeto en archivo JSON encriptado)
    public static void GuardarJSON<T>(string rutaArchivo, T datos, bool preserveBackup = false)
    {
        // Formatting.None para ahorrar espacio (Indented es mas estetico pero ocupa mas)
        string jsonTexto = JsonConvert.SerializeObject(datos, Formatting.None);

        // Encriptamos para que no sea trivial editar el archivo a mano (cheats)
        string jsonCifrado = SimpleEncryption.ProcesarXOR(jsonTexto);

        Directory.CreateDirectory(Path.GetDirectoryName(rutaArchivo));
        // Preparar el archivo completo antes de reemplazar el guardado válido.
        string temporal = rutaArchivo + ".tmp";
        File.WriteAllText(temporal, jsonCifrado);
        if (File.Exists(rutaArchivo)) File.Replace(temporal, rutaArchivo, preserveBackup ? null : rutaArchivo + ".bak");
        else File.Move(temporal, rutaArchivo);
        Debug.Log($"Datos serializados correctamente en JSON: {rutaArchivo}");
    }

    // 2. METODO DE DESERIALIZACION (Convertir archivo JSON de vuelta a Objeto)
    public static T CargarJSON<T>(string rutaArchivo) where T : class
    {
        // Un archivo ausente es normal. Otros fallos se informan al perfil o al lobby.
        string jsonCifrado;
        try { jsonCifrado = File.ReadAllText(rutaArchivo); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        string jsonTexto = SimpleEncryption.ProcesarXOR(jsonCifrado);

        return JsonConvert.DeserializeObject<T>(jsonTexto) ??
            throw new InvalidDataException("El archivo no contiene datos.");
    }
}

public static class SimpleEncryption
{
    // Nuestra clave secreta. Nadie fuera del equipo de desarrollo debe saberla!
    private static char claveSecreta = 'K';

    // Al ser XOR, EL MISMO METODO ENCRIPTA Y DESENCRIPTA
    public static string ProcesarXOR(string datosTexto)
    {
        // Usamos StringBuilder por rendimiento, para no generar basura en memoria
        StringBuilder resultado = new StringBuilder();

        // Recorremos cada caracter del texto plano o JSON
        for (int i = 0; i < datosTexto.Length; i++)
        {
            // Aplicamos el operador XOR (el simbolo ^ en C#) entre el caracter y la clave
            char caracterCifrado = (char)(datosTexto[i] ^ claveSecreta);

            // Lo anadimos al resultado
            resultado.Append(caracterCifrado);
        }

        return resultado.ToString();
    }
}

// Punto de acceso unico al guardado del jugador local.
// IMPORTANTE: esto es informacion LOCAL, no viaja por la red (solo el nickname, via Photon).
public static class SaveSystem
{
    private static PlayerSaveData data;
    private static bool profileUnreadable;
    private static bool recoveredFromBackup;
    private static string nicknameKey;
    private static string profilePath;
    private static string LastNicknameKey => Application.isEditor ? "TiedUp.LastNickname.Editor" : "TiedUp.LastNickname.Player";
    public static bool HasPersistentIdentity { get; private set; }

    public static string StoragePath
    {
        get { if (data == null) Load(); return profilePath; }
    }
    public static string AvatarPreferenceKey => NetKeys.AVATAR_PREF_KEY + "." + Path.GetFileName(StoragePath);
    private static string RutaArchivo => Path.Combine(StoragePath, "tiedup_save.dat");

    public static string SaveNicknameKey(string nickname) => (nickname ?? "").Trim();

    private static string NicknameDirectory(string key)
    {
        // El apodo es texto libre. El hash solo genera un nombre de carpeta estable y seguro.
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
            return System.BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }
    }

    public static PlayerSaveData Data
    {
        get
        {
            if (data == null) Load();
            return data;
        }
    }

    public static void Load()
    {
        string nickname = PlayerPrefs.GetString(LastNicknameKey, "").Trim();
        if (nickname.Length == 0)
        {
            var legacy = ReadLegacyProfile(Application.persistentDataPath);
            nickname = legacy != null && !string.IsNullOrWhiteSpace(legacy.Nickname)
                ? legacy.Nickname : "Jugador" + Random.Range(100, 999);
        }
        LoadNickname(nickname);
    }

    public static bool SelectNickname(string nickname)
    {
        nickname = (nickname ?? "").Trim();
        if (nickname.Length == 0) return false;
        if (data == null || nicknameKey != SaveNicknameKey(nickname)) LoadNickname(nickname);
        data.Nickname = nickname;
        PlayerPrefs.SetString(LastNicknameKey, nickname);
        PlayerPrefs.Save();
        return Save();
    }

    private static void LoadNickname(string nickname)
    {
        nickname = nickname.Trim();
        nicknameKey = SaveNicknameKey(nickname);
        // Se usa el apodo con sus mayúsculas originales como entrada del hash.
        profilePath = Path.Combine(Application.persistentDataPath, "nicknames-v2", NicknameDirectory(nicknameKey));
        data = null;
        profileUnreadable = false;
        recoveredFromBackup = false;
        string path = Path.Combine(profilePath, "tiedup_save.dat");
        try
        {
            data = JsonDataHandler.CargarJSON<PlayerSaveData>(path);
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("No se pudo leer el perfil: " + exception.Message);
            try
            {
                data = JsonDataHandler.CargarJSON<PlayerSaveData>(path + ".bak");
                recoveredFromBackup = data != null;
            }
            catch (System.Exception backupException)
            {
                Debug.LogWarning("No se pudo leer el respaldo del perfil: " + backupException.Message);
            }
            profileUnreadable = data == null;
        }
        bool needsWrite = data == null;
        if (needsWrite && !profileUnreadable) ImportLegacyProfile();
        if (data == null) data = new PlayerSaveData();
        if (data.BestTimes == null) data.BestTimes = new List<float>();
        if (data.AppliedResults == null) data.AppliedResults = new List<string>();
        // Las versiones anteriores guardaban el índice máximo + 1. Las marcas identifican los niveles reales.
        data.LevelsCompleted = data.BestTimes.FindAll(time => time > 0f).Count;
        data.Nickname = nickname;
        if (!profileUnreadable && !System.Guid.TryParseExact(data.PlayerId, "N", out _))
        {
            data.PlayerId = System.Guid.NewGuid().ToString("N");
            needsWrite = true;
        }
        HasPersistentIdentity = !profileUnreadable && !needsWrite;
        if (needsWrite && !profileUnreadable) Save();
    }

    private static PlayerSaveData ReadLegacyProfile(string folder)
    {
        try
        {
            return JsonDataHandler.CargarJSON<PlayerSaveData>(Path.Combine(folder, "tiedup_save.dat"));
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("Se conservó un perfil anterior ilegible: " + exception.Message);
            return null;
        }
    }

    private static void ImportLegacyProfile()
    {
        // El directorio anterior agrupaba variantes. Solo su apodo guardado puede reclamarlo.
        string previousKey = nicknameKey.ToUpperInvariant();
        string previousFolder = Path.Combine(Application.persistentDataPath, "nicknames", NicknameDirectory(previousKey));
        PlayerSaveData previous = ReadLegacyProfile(previousFolder);
        if (previous != null && SaveNicknameKey(previous.Nickname) == nicknameKey)
        {
            data = previous;
            CheckpointStore.ImportLegacy(previousFolder, profilePath);
            string previousAvatarKey = NetKeys.AVATAR_PREF_KEY + "." + Path.GetFileName(previousFolder);
            if (!PlayerPrefs.HasKey(AvatarPreferenceKey) && PlayerPrefs.HasKey(previousAvatarKey))
                PlayerPrefs.SetString(AvatarPreferenceKey, PlayerPrefs.GetString(previousAvatarKey));
            return;
        }

        var sources = new List<string> { Application.persistentDataPath };
        string testProfiles = Path.Combine(Application.persistentDataPath, "profiles");
        try
        {
            if (Directory.Exists(testProfiles)) sources.AddRange(Directory.GetDirectories(testProfiles));
        }
        catch (IOException exception)
        {
            Debug.LogWarning("No se pudieron enumerar los perfiles anteriores: " + exception.Message);
        }
        int matches = 0;
        foreach (string source in sources)
        {
            PlayerSaveData legacy = ReadLegacyProfile(source);
            if (legacy == null || SaveNicknameKey(legacy.Nickname) != nicknameKey) continue;
            matches++;
            if (matches == 1) data = legacy;
            CheckpointStore.ImportLegacy(source, profilePath);
        }
        if (matches > 1)
        {
            // No se fusionan récords de perfiles distintos con el mismo nombre.
            profileUnreadable = true;
            data = null;
            Debug.LogWarning("Hay varios perfiles anteriores con este apodo. Conservá los originales y elegí cuál recuperar.");
        }
    }

    public static bool Save()
    {
        if (data == null || profileUnreadable) return false;
        try
        {
            JsonDataHandler.GuardarJSON(RutaArchivo, data, recoveredFromBackup);
            recoveredFromBackup = false;
            HasPersistentIdentity = true;
            return true;
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("No se pudo guardar el perfil: " + exception.Message);
            return false;
        }
    }

    // Devuelve true si es un nuevo record.
    public static bool RegisterLevelResult(string matchId, int levelIndex, float time, int deaths)
    {
        PlayerSaveData d = Data;
        string resultId = matchId + ":" + levelIndex;
        if (!string.IsNullOrEmpty(matchId) && d.AppliedResults.Contains(resultId)) return false;
        while (d.BestTimes.Count <= levelIndex) d.BestTimes.Add(0f);

        bool isRecord = d.BestTimes[levelIndex] <= 0f || time < d.BestTimes[levelIndex];
        if (d.BestTimes[levelIndex] <= 0f && time > 0f) d.LevelsCompleted++;
        if (isRecord) d.BestTimes[levelIndex] = time;

        d.TotalDeaths += deaths;
        if (!string.IsNullOrEmpty(matchId)) d.AppliedResults.Add(resultId);
        return Save() && isRecord;
    }

    public static float BestTime(int levelIndex)
    {
        PlayerSaveData d = Data;
        if (levelIndex < 0 || levelIndex >= d.BestTimes.Count) return 0f;
        return d.BestTimes[levelIndex];
    }
}
