using UnityEngine;

// cada cliente avisa cuando su jugador entra o sale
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
        return player != null && player.HasLocalControl;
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

    // si cambia el master hay que volver a avisar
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
