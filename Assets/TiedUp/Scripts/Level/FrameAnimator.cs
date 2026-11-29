using UnityEngine;

// pasa los frames de un sprite sheet en bucle (sierras, fuego)
[RequireComponent(typeof(SpriteRenderer))]
public class FrameAnimator : MonoBehaviour
{
    public Sprite[] frames;
    public float fps = 12f;

    private SpriteRenderer target;

    void Awake()
    {
        target = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        if (frames == null || frames.Length == 0) return;
        int index = (int)(Time.time * fps) % frames.Length;
        target.sprite = frames[index];
    }
}
