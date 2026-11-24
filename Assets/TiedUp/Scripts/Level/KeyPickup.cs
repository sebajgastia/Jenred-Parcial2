using UnityEngine;

// Objeto colgando / llave.
// Dos jugadores pueden tocarla casi al mismo tiempo: los dos le avisan al Master y
// el Master se queda con el primer aviso que le llega. El resultado va a una Room Property.
public class KeyPickup : MonoBehaviour
{
    [Tooltip("Identificador unico de la llave dentro del nivel (0, 1, 2...).")]
    public int id;
    public GameObject visual;

    public bool Collected { get; private set; }

    private float baseY;

    void Start()
    {
        if (visual != null) baseY = visual.transform.localPosition.y;
    }

    void Update()
    {
        // Animacion local (flotar), no se sincroniza.
        if (visual == null || Collected) return;
        Vector3 p = visual.transform.localPosition;
        p.y = baseY + Mathf.Sin(Time.time * 3f) * 0.12f;
        visual.transform.localPosition = p;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (Collected) return;
        PlayerController player = other.GetComponent<PlayerController>();
        if (player == null || !player.photonView.IsMine) return;
        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportKey(id);
    }

    public void SetCollected(bool collected)
    {
        Collected = collected;
        if (visual != null) visual.SetActive(!collected);
    }
}
