using Photon.Pun;
using UnityEngine;
#if TIEDUP_REMOTE_CONFIG
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.RemoteConfig;
#endif

// LiveOps: habilitar y deshabilitar niveles en tiempo real, sin publicar una version nueva.
//
// Como funciona:
//  1) La lista de niveles habilitados es una mascara de bits guardada en una Custom Room Property
//     (NetKeys.LEVEL_MASK_KEY), asi TODOS los jugadores de la sala ven lo mismo.
//  2) El unico que escribe esa propiedad es el MasterClient (una sola autoridad).
//  3) El valor sale de Unity Remote Config (key "enabled_levels", por ejemplo "1,2").
//     Si el paquete de Remote Config no esta instalado, el Master puede probarlo a mano con F5 / F6.
//
// Para activar Remote Config: instalar el paquete "Remote Config", linkear el proyecto en
// Project Settings > Services y agregar TIEDUP_REMOTE_CONFIG en
// Project Settings > Player > Scripting Define Symbols.
public class LiveOpsManager : MonoBehaviour
{
    [Tooltip("Cada cuantos segundos el Master vuelve a pedir la config remota.")]
    public float fetchInterval = 20f;

    private float nextFetch;

#if TIEDUP_REMOTE_CONFIG
    public struct userAttributes { }
    public struct appAttributes { }
    private bool remoteReady;

    private async void Start()
    {
        try
        {
            await InitializeRemoteConfigAsync();
            RemoteConfigService.Instance.FetchCompleted += ApplyRemoteConfig;
            remoteReady = true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Remote Config no disponible: " + e.Message);
        }
    }

    private async Task InitializeRemoteConfigAsync()
    {
        await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
        {
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
    }

    private void ApplyRemoteConfig(ConfigResponse response)
    {
        // Solo el Master propaga el cambio al resto del juego (por Room Properties).
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;

        string enabled = RemoteConfigService.Instance.appConfig.GetString("enabled_levels", "");
        if (string.IsNullOrEmpty(enabled)) return;

        int mask = 0;
        foreach (string part in enabled.Split(','))
        {
            int number;
            if (int.TryParse(part.Trim(), out number) && number >= 1 && number <= NetKeys.LEVEL_SCENES.Length)
            {
                mask |= 1 << (number - 1);
            }
        }
        SetMask(mask);
    }
#endif

    void Update()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;

#if TIEDUP_REMOTE_CONFIG
        if (remoteReady && Time.unscaledTime >= nextFetch)
        {
            nextFetch = Time.unscaledTime + fetchInterval;
            RemoteConfigService.Instance.FetchConfigs(new userAttributes(), new appAttributes());
        }
#endif

        // Prueba manual (simula un cambio de LiveOps): F5 = nivel 1, F6 = nivel 2
        if (Input.GetKeyDown(KeyCode.F5)) ToggleLevel(0);
        if (Input.GetKeyDown(KeyCode.F6)) ToggleLevel(1);
    }

    private void ToggleLevel(int levelIndex)
    {
        if (levelIndex >= NetKeys.LEVEL_SCENES.Length) return;
        SetMask(CurrentMask() ^ (1 << levelIndex));
    }

    private static void SetMask(int mask)
    {
        if (mask == CurrentMask()) return;
        RoomProps.Set(NetKeys.LEVEL_MASK_KEY, mask);
        Debug.Log("[LiveOps] Niveles habilitados: " + Describe(mask));
    }

    // ---------------------------------------------------------------- Consultas (cualquier cliente)

    public static int AllLevelsMask()
    {
        return (1 << NetKeys.LEVEL_SCENES.Length) - 1;
    }

    public static int CurrentMask()
    {
        return RoomProps.GetInt(NetKeys.LEVEL_MASK_KEY, AllLevelsMask());
    }

    public static bool IsLevelEnabled(int levelIndex)
    {
        return RoomProps.IsBitSet(CurrentMask(), levelIndex);
    }

    // Primer nivel habilitado despues de "afterIndex" (-1 si no hay ninguno).
    public static int NextEnabledLevel(int afterIndex)
    {
        for (int i = afterIndex + 1; i < NetKeys.LEVEL_SCENES.Length; i++)
        {
            if (IsLevelEnabled(i)) return i;
        }
        return -1;
    }

    public static string Describe(int mask)
    {
        string text = "";
        for (int i = 0; i < NetKeys.LEVEL_SCENES.Length; i++)
        {
            bool on = RoomProps.IsBitSet(mask, i);
            text += "Nivel " + (i + 1) + (on ? " [ON]  " : " [OFF]  ");
        }
        return text.Trim();
    }
}
