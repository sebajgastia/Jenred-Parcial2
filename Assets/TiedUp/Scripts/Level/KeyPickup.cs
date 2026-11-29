using UnityEngine;

// el jugador local avisa y el master decide quien la agarro
public class KeyPickup : MonoBehaviour
{
    [Tooltip("Identificador unico de la llave dentro del nivel (0, 1, 2...).")]
    public int id;
    public GameObject visual;

    public bool Collected { get; private set; }

    private float baseY;
    private float nextReportTime;

    void Start()
    {
        if (visual != null) baseY = visual.transform.localPosition.y;
    }

    void Update()
    {
        if (visual == null || Collected) return;
        Vector3 p = visual.transform.localPosition;
        p.y = baseY + Mathf.Sin(Time.time * 3f) * 0.12f;
        visual.transform.localPosition = p;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryReportPickup(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryReportPickup(other);
    }

    private void TryReportPickup(Collider2D other)
    {
        if (Collected || Time.time < nextReportTime || GameManager.Instance == null ||
            !GameManager.Instance.CanMove) return;
        PlayerController player = other.GetComponent<PlayerController>();
        if (player == null || !player.HasLocalControl) return;
        if (LevelNetwork.Instance != null)
        {
            // como maximo un aviso cada 0.3s
            nextReportTime = Time.time + 0.3f;
            LevelNetwork.Instance.ReportKey(id);
        }
    }

    public void SetCollected(bool collected)
    {
        Collected = collected;
        if (visual != null) visual.SetActive(!collected);
    }
}
