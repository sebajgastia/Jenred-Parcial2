using Photon.Pun;
using UnityEngine;

// Plataforma temporal: unos segundos despues de que un jugador se para, se cae.
// Sincronizacion por TIMESTAMP (clase Sync, "la carrera empieza a las 19:02:050"):
// el Master no manda "caete ya", manda CUANDO se cae (en PhotonNetwork.Time).
// Asi se cae en el mismo instante para todos, sin importar la latencia de cada uno.
public class TemporaryPlatform : MonoBehaviour
{
    [Tooltip("Identificador unico de la plataforma dentro del nivel (0, 1, 2...).")]
    public int id;
    public float fallDelay = 1f;
    public float respawnDelay = 3f;

    public Collider2D solid;
    public SpriteRenderer visual;

    private double fallAt = -1;      // Momento de caída en el reloj de gameplay del nivel
    private bool reported;
    private Vector3 visualBasePosition;

    void Start()
    {
        if (visual != null) visualBasePosition = visual.transform.localPosition;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (reported || fallAt > 0) return;

        PlayerController player = collision.collider.GetComponent<PlayerController>();
        if (player == null || !player.HasLocalControl) return;
        if (player.transform.position.y < transform.position.y) return; // solo si esta parado arriba

        if (LevelNetwork.Instance == null) return;
        reported = true;
        LevelNetwork.Instance.ReportPlatform(id);
    }

    // Lo llaman todos los clientes cuando llega el RPC del Master.
    public void ScheduleFall(double fallTime)
    {
        fallAt = fallTime;
    }

    public void ResetNow()
    {
        fallAt = -1;
        reported = false;
        SetSolid(true);
        if (visual != null) visual.transform.localPosition = visualBasePosition;
    }

    void Update()
    {
        if (fallAt < 0) return;

        GameManager game = GameManager.Instance;
        if (game != null && game.IsWaitingForTeam) return;
        double now = game != null ? game.GameplayTime : PhotonNetwork.Time;

        if (now < fallAt)
        {
            // Aviso visual local: tiembla antes de caerse
            if (visual != null)
            {
                visual.transform.localPosition = visualBasePosition +
                    new Vector3(Mathf.Sin(Time.time * 60f) * 0.04f, 0f, 0f);
            }
        }
        else if (now < fallAt + respawnDelay)
        {
            SetSolid(false);
        }
        else
        {
            ResetNow();
        }
    }

    private void SetSolid(bool value)
    {
        if (solid != null && solid.enabled != value) solid.enabled = value;
        if (visual != null && visual.enabled != value) visual.enabled = value;
    }
}
