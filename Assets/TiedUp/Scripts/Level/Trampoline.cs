using UnityEngine;

// el trampolin impulsa al jugador que lo pisa
public class Trampoline : MonoBehaviour
{
    public float bounceVelocity = 17f;
    public Transform visual;

    private float squash;

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerController player = other.GetComponent<PlayerController>();
        if (player == null) return;

        squash = 1f;
        // solo el dueño del avatar aplica el rebote
        if (player.photonView.IsMine) player.Bounce(bounceVelocity);
    }

    void Update()
    {
        if (visual == null) return;
        // efecto de aplastado
        squash = Mathf.MoveTowards(squash, 0f, Time.deltaTime * 4f);
        visual.localScale = new Vector3(1f + squash * 0.15f, 1f - squash * 0.5f, 1f);
    }
}
