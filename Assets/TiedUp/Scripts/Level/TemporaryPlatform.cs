using Photon.Pun;
using UnityEngine;

// plataforma que cae un rato despues de pisarla
public class TemporaryPlatform : MonoBehaviour
{
    [Tooltip("Identificador unico de la plataforma dentro del nivel (0, 1, 2...).")]
    public int id;
    public float fallDelay = 1f;
    public float respawnDelay = 3f;

    public Collider2D solid;
    public SpriteRenderer visual;

    private double fallAt = -1;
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
        // solo cuenta si la pisan desde arriba
        if (player.transform.position.y < transform.position.y) return;

        if (LevelNetwork.Instance == null) return;
        reported = true;
        LevelNetwork.Instance.ReportPlatform(id);
    }

    // el master manda el momento exacto de la caida (tiempo de Photon) para que todos la vean caer a la vez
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

        // tiembla antes de caer
        if (now < fallAt)
        {
            if (visual != null)
            {
                visual.transform.localPosition = visualBasePosition +
                    new Vector3(Mathf.Sin(Time.time * 60f) * 0.04f, 0f, 0f);
            }
        }
        // cayo: sin collider
        else if (now < fallAt + respawnDelay)
        {
            SetSolid(false);
        }
        else
        {
            // vuelve a aparecer
            ResetNow();
        }
    }

    private void SetSolid(bool value)
    {
        if (solid != null && solid.enabled != value) solid.enabled = value;
        if (visual != null && visual.enabled != value) visual.enabled = value;
    }
}
