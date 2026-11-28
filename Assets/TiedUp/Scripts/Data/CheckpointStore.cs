using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

[Serializable]
public class CheckpointPlayer
{
    public string PlayerId;
    public string Nickname;
}

[Serializable]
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

    public bool IsValid()
    {
        if (Version != CurrentVersion || !Guid.TryParseExact(MatchId, "N", out _) ||
            Players == null || Players.Length < 2 || Players.Length > NetKeys.MAX_PLAYERS ||
            CompletedLevelsMask < 0 || CompletedLevelsMask >= (1 << NetKeys.LEVEL_SCENES.Length) ||
            TotalDeaths < 0 || double.IsNaN(TotalTime) || double.IsInfinity(TotalTime) || TotalTime < 0) return false;

        var ids = new HashSet<string>();
        foreach (CheckpointPlayer player in Players)
        {
            if (player == null || !Guid.TryParseExact(player.PlayerId, "N", out _) ||
                string.IsNullOrWhiteSpace(player.Nickname) || !ids.Add(player.PlayerId)) return false;
        }

        return Finished ? PendingLevel == -1 && CompletedLevelsMask != 0 :
            PendingLevel >= 0 && PendingLevel < NetKeys.LEVEL_SCENES.Length &&
            (CompletedLevelsMask >> PendingLevel) == 0;
    }
}

public static class CheckpointStore
{
    private static string SavePath => Path.Combine(SaveSystem.StoragePath, "tiedup_checkpoint.dat");

    public static bool TryLoad(out MatchCheckpoint checkpoint, out string error)
    {
        checkpoint = null;
        error = null;
        try
        {
            checkpoint = JsonDataHandler.CargarJSON<MatchCheckpoint>(SavePath);
            if (checkpoint == null ? File.Exists(SavePath) : !checkpoint.IsValid())
                throw new InvalidDataException("El contenido del checkpoint no es válido.");
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("No se pudo leer el checkpoint: " + exception.Message);
            checkpoint = null;
            error = "No se pudo leer el guardado. Revisá el archivo o su respaldo .bak.";
            return false;
        }
    }

    public static bool TrySave(MatchCheckpoint checkpoint)
    {
        if (!checkpoint.IsValid()) return false;
        try
        {
            JsonDataHandler.GuardarJSON(SavePath, checkpoint);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("No se pudo escribir el checkpoint: " + exception.Message);
            return false;
        }
    }
}
