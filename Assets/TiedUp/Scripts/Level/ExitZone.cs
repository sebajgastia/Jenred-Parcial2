using UnityEngine;

// Salida del nivel. Condicion de victoria: TODOS los jugadores adentro (y todas las llaves).
// Cada dueño avisa si su avatar entro o salio; el Master lleva la cuenta y decide.
public class ExitZone : MonoBehaviour
{
    public SpriteRenderer visual;
    public Color lockedColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
    public Color openColor = new Color(0.4f, 1f, 0.5f, 0.6f);

    public static ExitZone Instance { get; private set; }

    private bool localInside;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private bool IsLocalPlayer(Collider2D other)
    {
        PlayerController player = other.GetComponent<PlayerController>();
        return player != null && player.photonView.IsMine;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsLocalPlayer(other) || localInside) return;
        localInside = true;
        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportExit(true);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!IsLocalPlayer(other) || !localInside) return;
        localInside = false;
        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportExit(false);
    }

    public void ResendLocalState()
    {
        if (localInside && LevelNetwork.Instance != null) LevelNetwork.Instance.ReportExit(true);
    }

    public void ForceLeaveLocal()
    {
        if (!localInside) return;
        localInside = false;
        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportExit(false);
    }

    public void SetUnlocked(bool unlocked)
    {
        if (visual != null) visual.color = unlocked ? openColor : lockedColor;
    }
}
