using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

[System.Serializable]
// datos del jugador que se guardan en disco
public class PlayerSaveData
{
    [JsonProperty("nickname")] public string Nickname = "";
    [JsonProperty("levels_completed")] public int LevelsCompleted = 0;
    [JsonProperty("total_deaths")] public int TotalDeaths = 0;
    [JsonProperty("best_times")] public List<float> BestTimes = new List<float>();
    [JsonProperty("player_id")] public string PlayerId;
    [JsonProperty("applied_results")] public List<string> AppliedResults = new List<string>();

    public PlayerSaveData() { }
}

// guarda y carga JSON cifrado (Newtonsoft + XOR)
public static class JsonDataHandler
{
    public static void GuardarJSON<T>(string rutaArchivo, T datos, bool preserveBackup = false)
    {
        string jsonTexto = JsonConvert.SerializeObject(datos, Formatting.None);

        string jsonCifrado = SimpleEncryption.ProcesarXOR(jsonTexto);

        Directory.CreateDirectory(Path.GetDirectoryName(rutaArchivo));

        // se escribe a un temporal para no corromper el archivo si falla
        string temporal = rutaArchivo + ".tmp";
        File.WriteAllText(temporal, jsonCifrado);
        if (File.Exists(rutaArchivo)) File.Replace(temporal, rutaArchivo, preserveBackup ? null : rutaArchivo + ".bak");
        else File.Move(temporal, rutaArchivo);
    }

    public static T CargarJSON<T>(string rutaArchivo) where T : class
    {
        string jsonCifrado;
        try { jsonCifrado = File.ReadAllText(rutaArchivo); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        string jsonTexto = SimpleEncryption.ProcesarXOR(jsonCifrado);

        return JsonConvert.DeserializeObject<T>(jsonTexto) ??
            throw new InvalidDataException("El archivo no contiene datos.");
    }
}

// cifrado XOR simple, alcanza para que el archivo no sea editable a mano
public static class SimpleEncryption
{
    private static char claveSecreta = 'K';

    public static string ProcesarXOR(string datosTexto)
    {
        StringBuilder resultado = new StringBuilder();

        for (int i = 0; i < datosTexto.Length; i++)
        {
            char caracterCifrado = (char)(datosTexto[i] ^ claveSecreta);

            resultado.Append(caracterCifrado);
        }

        return resultado.ToString();
    }
}

// perfil local por nickname: niveles, muertes y mejores tiempos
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

    // cada nickname tiene su carpeta (hash del nombre)
    private static string NicknameDirectory(string key)
    {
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

    // carga el ultimo nickname usado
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

    // lee el perfil; si esta roto prueba con el .bak
    private static void LoadNickname(string nickname)
    {
        nickname = nickname.Trim();
        nicknameKey = SaveNicknameKey(nickname);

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

    // lee perfiles de versiones anteriores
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

    // pasa un perfil viejo a la carpeta nueva
    private static void ImportLegacyProfile()
    {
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

    // suma el resultado del nivel una sola vez por partida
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

    // mejor tiempo de un nivel, 0 si no hay
    public static float BestTime(int levelIndex)
    {
        PlayerSaveData d = Data;
        if (levelIndex < 0 || levelIndex >= d.BestTimes.Count) return 0f;
        return d.BestTimes[levelIndex];
    }
}
