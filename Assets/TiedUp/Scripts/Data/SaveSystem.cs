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

    // Constructor vacio (obligatorio para deserializar)
    public PlayerSaveData() { }
}

public static class JsonDataHandler
{
    // 1. METODO DE SERIALIZACION (Guardar objeto en archivo JSON encriptado)
    public static void GuardarJSON(string rutaArchivo, PlayerSaveData datos)
    {
        // Formatting.None para ahorrar espacio (Indented es mas estetico pero ocupa mas)
        string jsonTexto = JsonConvert.SerializeObject(datos, Formatting.None);

        // Encriptamos para que no sea trivial editar el archivo a mano (cheats)
        string jsonCifrado = SimpleEncryption.ProcesarXOR(jsonTexto);

        File.WriteAllText(rutaArchivo, jsonCifrado);
        Debug.Log($"Datos serializados correctamente en JSON: {rutaArchivo}");
    }

    // 2. METODO DE DESERIALIZACION (Convertir archivo JSON de vuelta a Objeto)
    public static PlayerSaveData CargarJSON(string rutaArchivo)
    {
        if (!File.Exists(rutaArchivo))
        {
            Debug.Log($"El archivo JSON no existe: {rutaArchivo}");
            return null;
        }

        // Leemos todo el contenido de texto del archivo y lo desencriptamos
        string jsonCifrado = File.ReadAllText(rutaArchivo);
        string jsonTexto = SimpleEncryption.ProcesarXOR(jsonCifrado);

        try
        {
            PlayerSaveData datosCargados = JsonConvert.DeserializeObject<PlayerSaveData>(jsonTexto);
            return datosCargados;
        }
        catch (System.Exception e)
        {
            // Si alguien toco el archivo y quedo invalido, el juego sigue funcionando.
            Debug.LogWarning("Archivo de guardado invalido, se crea uno nuevo. " + e.Message);
            return null;
        }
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

    private static string RutaArchivo
    {
        get { return Path.Combine(Application.persistentDataPath, "tiedup_save.dat"); }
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
        data = JsonDataHandler.CargarJSON(RutaArchivo);
        if (data == null) data = new PlayerSaveData();
        if (data.BestTimes == null) data.BestTimes = new List<float>();
        if (string.IsNullOrEmpty(data.Nickname)) data.Nickname = "Jugador" + Random.Range(100, 999);
    }

    public static void Save()
    {
        if (data == null) return;
        JsonDataHandler.GuardarJSON(RutaArchivo, data);
    }

    // Devuelve true si es un nuevo record.
    public static bool RegisterLevelResult(int levelIndex, float time, int deaths)
    {
        PlayerSaveData d = Data;
        while (d.BestTimes.Count <= levelIndex) d.BestTimes.Add(0f);

        bool isRecord = d.BestTimes[levelIndex] <= 0f || time < d.BestTimes[levelIndex];
        if (isRecord) d.BestTimes[levelIndex] = time;

        if (levelIndex + 1 > d.LevelsCompleted) d.LevelsCompleted = levelIndex + 1;
        d.TotalDeaths += deaths;
        Save();
        return isRecord;
    }

    public static float BestTime(int levelIndex)
    {
        PlayerSaveData d = Data;
        if (levelIndex < 0 || levelIndex >= d.BestTimes.Count) return 0f;
        return d.BestTimes[levelIndex];
    }
}
