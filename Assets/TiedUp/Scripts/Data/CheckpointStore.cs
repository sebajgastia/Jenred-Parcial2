using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

[Serializable]
public class CheckpointPlayer
{
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string PlayerId;
    public string Nickname;
}

[Serializable]
// estado guardado de una partida en equipo
public class MatchCheckpoint
{
    public const int CurrentVersion = 1;

    [JsonProperty(Required = Required.Always)] public int Version = CurrentVersion;
    [JsonProperty(Required = Required.Always)] public string MatchId;
    [JsonProperty(Required = Required.Always)] public CheckpointPlayer[] Players;
    [JsonProperty(Required = Required.Always)] public int PendingLevel;
    [JsonProperty(Required = Required.Always)] public int CompletedLevelsMask;
    [JsonProperty(Required = Required.Always)] public double TotalTime;
    [JsonProperty(Required = Required.Always)] public int TotalDeaths;
    [JsonProperty(Required = Required.Always)] public bool Finished;

    [JsonIgnore]
    public int CompletedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < NetKeys.LEVEL_SCENES.Length; i++)
                if (RoomProps.IsBitSet(CompletedLevelsMask, i)) count++;
            return count;
        }
    }

    // revisa que el archivo no este adulterado
    public bool IsValid()
    {
        if (Version != CurrentVersion || !Guid.TryParseExact(MatchId, "N", out _) ||
            Players == null || Players.Length < 2 || Players.Length > NetKeys.MAX_PLAYERS ||
            CompletedLevelsMask < 0 || CompletedLevelsMask >= (1 << NetKeys.LEVEL_SCENES.Length) ||
            TotalDeaths < 0 || double.IsNaN(TotalTime) || double.IsInfinity(TotalTime) || TotalTime < 0) return false;

        foreach (CheckpointPlayer player in Players)
        {
            if (player == null || string.IsNullOrWhiteSpace(player.Nickname)) return false;
        }

        return Finished ? PendingLevel == -1 && CompletedLevelsMask != 0 :
            PendingLevel >= 0 && PendingLevel < NetKeys.LEVEL_SCENES.Length &&
            (CompletedLevelsMask >> PendingLevel) == 0;
    }

    public bool TryGetNicknameKeys(out HashSet<string> names)
    {
        names = new HashSet<string>(StringComparer.Ordinal);
        foreach (CheckpointPlayer player in Players)
        {
            string name = SaveSystem.SaveNicknameKey(player.Nickname);
            if (name.Length == 0 || !names.Add(name)) return false;
        }
        return true;
    }
}

// guarda y lista los checkpoints de partida
public static class CheckpointStore
{
    private static string CheckpointFolder => Path.Combine(SaveSystem.StoragePath, "checkpoints");

    // importa checkpoints de versiones anteriores
    public static void ImportLegacy(string sourceFolder, string targetFolder)
    {
        ImportCheckpoint(Path.Combine(sourceFolder, "tiedup_checkpoint.dat"), targetFolder);
        try
        {
            string sourceCheckpoints = Path.Combine(sourceFolder, "checkpoints");
            if (!Directory.Exists(sourceCheckpoints)) return;
            foreach (string file in Directory.GetFiles(sourceCheckpoints, "*.dat"))
                ImportCheckpoint(file, targetFolder);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("No se pudieron enumerar los checkpoints anteriores: " + exception.Message);
        }
    }

    private static void ImportCheckpoint(string sourceFile, string targetFolder)
    {
        try
        {
            var checkpoint = JsonDataHandler.CargarJSON<MatchCheckpoint>(sourceFile);
            if (checkpoint == null || !checkpoint.IsValid()) return;
            string target = Path.Combine(targetFolder, "checkpoints", checkpoint.MatchId + ".dat");
            if (!File.Exists(target)) JsonDataHandler.GuardarJSON(target, checkpoint);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Se conservó el checkpoint anterior: " + exception.Message);
        }
    }

    // lista los guardados, el mas nuevo primero
    public static List<MatchCheckpoint> LoadAvailable(out bool unreadable)
    {
        var checkpoints = new List<MatchCheckpoint>();
        unreadable = false;
        try
        {
            if (!Directory.Exists(CheckpointFolder)) return checkpoints;
            var files = new List<string>(Directory.GetFiles(CheckpointFolder, "*.dat"));
            files.Sort((a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            foreach (string file in files)
            {
                if (TryLoad(Path.GetFileNameWithoutExtension(file), out MatchCheckpoint checkpoint))
                    checkpoints.Add(checkpoint);
                else unreadable = true;
            }
        }
        catch (Exception exception)
        {
            unreadable = true;
            Debug.LogWarning("No se pudieron listar los guardados: " + exception.Message);
        }
        return checkpoints;
    }

    public static bool TryLoad(string matchId, out MatchCheckpoint checkpoint)
    {
        checkpoint = null;
        if (!Guid.TryParseExact(matchId, "N", out _)) return false;
        try
        {
            checkpoint = JsonDataHandler.CargarJSON<MatchCheckpoint>(Path.Combine(CheckpointFolder, matchId + ".dat"));
            return checkpoint != null && checkpoint.MatchId == matchId && checkpoint.IsValid();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("No se pudo leer el checkpoint: " + exception.Message);
            return false;
        }
    }

    // guarda solo si el checkpoint es valido
    public static bool TrySave(MatchCheckpoint checkpoint)
    {
        if (!checkpoint.IsValid()) return false;
        try
        {
            JsonDataHandler.GuardarJSON(Path.Combine(CheckpointFolder, checkpoint.MatchId + ".dat"), checkpoint);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("No se pudo escribir el checkpoint: " + exception.Message);
            return false;
        }
    }
}
