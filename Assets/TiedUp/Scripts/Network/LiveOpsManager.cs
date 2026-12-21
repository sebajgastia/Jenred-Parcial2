using System;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.RemoteConfig;
using UnityEngine;

// habilita o deshabilita paquetes de niveles segun los flags de Remote Config (Pack1_enabled, Pack2_enabled)
public class LiveOpsManager : MonoBehaviour
{
    [Tooltip("Cada cuantos segundos se vuelve a pedir la config remota.")]
    public float fetchInterval = 20f;

    // avisa a la UI que llegaron los flags
    public static event Action OnLevelsUpdated;

    // un bool por nivel, arrancan todos habilitados por si falla la conexion
    private static readonly bool[] levelEnabled = AllEnabled();

    // Remote Config pide estos structs aunque no mandemos atributos
    private struct UserAttributes { }
    private struct AppAttributes { }

    // inicia los servicios de Unity, hace login anonimo y pide los flags cada fetchInterval
    private async void Start()
    {
        try
        {
            await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            InvokeRepeating(nameof(FetchLevels), 0f, fetchInterval);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Remote Config no disponible: " + e.Message);
        }
    }

    // baja los flags y guarda el valor de cada nivel
    private async void FetchLevels()
    {
        await RemoteConfigService.Instance.FetchConfigsAsync(new UserAttributes(), new AppAttributes());

        RuntimeConfig config = RemoteConfigService.Instance.appConfig;
        for (int i = 0; i < levelEnabled.Length; i++)
        {
            // los niveles de un mismo paquete comparten el flag: "Pack1" -> "Pack1_enabled"
            string flag = NetKeys.LEVEL_PACKS[i] + "_enabled";
            levelEnabled[i] = config.GetBool(flag, true);
            Debug.Log("Remote Config (" + config.origin + "): " + NetKeys.LEVEL_SCENES[i] + " -> " + flag + " = " + levelEnabled[i]);
        }
        OnLevelsUpdated?.Invoke();
    }

    public static bool IsLevelEnabled(int levelIndex)
    {
        return levelEnabled[levelIndex];
    }

    // siguiente nivel habilitado, -1 si no hay
    public static int NextEnabledLevel(int afterIndex)
    {
        for (int i = afterIndex + 1; i < levelEnabled.Length; i++)
        {
            if (levelEnabled[i]) return i;
        }
        return -1;
    }

    private static bool[] AllEnabled()
    {
        bool[] levels = new bool[NetKeys.LEVEL_SCENES.Length];
        for (int i = 0; i < levels.Length; i++) levels[i] = true;
        return levels;
    }
}
