using UnityEngine;

// la camara sigue el centro de los jugadores vivos
public class CameraFollow : MonoBehaviour
{
    public float smoothTime = 0.25f;
    public Vector2 offset = new Vector2(0f, 1.5f);
    public float minY = -2f;

    private Vector3 velocity;

    void LateUpdate()
    {
        int count = 0;
        Vector2 sum = Vector2.zero;
        for (int i = 0; i < PlayerController.All.Count; i++)
        {
            PlayerController p = PlayerController.All[i];
            if (p.IsDead) continue;
            sum += (Vector2)p.transform.position;
            count++;
        }
        // sin jugadores vivos no se mueve
        if (count == 0) return;

        Vector2 center = sum / count + offset;
        if (center.y < minY) center.y = minY;

        Vector3 target = new Vector3(center.x, center.y, transform.position.z);
        transform.position = Vector3.SmoothDamp(transform.position, target, ref velocity, smoothTime);
    }
}
