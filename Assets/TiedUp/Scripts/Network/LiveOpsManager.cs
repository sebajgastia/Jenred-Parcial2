using Photon.Pun;
using UnityEngine;
#if TIEDUP_REMOTE_CONFIG
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.RemoteConfig;
#endif

// el master habilita o deshabilita niveles (Remote Config o F5/F6)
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

        if (Input.GetKeyDown(KeyCode.F5)) ToggleLevel(0);
        if (Input.GetKeyDown(KeyCode.F6)) ToggleLevel(1);
    }

    // prueba rapida: F5 y F6 prenden o apagan niveles
    private void ToggleLevel(int levelIndex)
    {
        if (levelIndex >= NetKeys.LEVEL_SCENES.Length) return;
        SetMask(CurrentMask() ^ (1 << levelIndex));
    }

    // la mascara se guarda en la Room Property
    private static void SetMask(int mask)
    {
        if (mask == CurrentMask()) return;
        RoomProps.Set(NetKeys.LEVEL_MASK_KEY, mask);
    }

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

    // siguiente nivel habilitado, -1 si no hay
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
