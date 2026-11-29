using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
// bloque empujable: lo simula el dueño y los demas lo extrapolan
public class MovableBlock : MonoBehaviourPun, IPunObservable, IPunOwnershipCallbacks
{
    public static readonly List<MovableBlock> All = new List<MovableBlock>();

    public float requestCooldown = 0.5f;
    [Tooltip("Tope de lag (segundos) que usamos para extrapolar, para no pasarnos de largo.")]
    public float maxExtrapolationTime = 0.25f;

    private Rigidbody2D rb;
    private Vector2 spawnPosition;
    private bool wasMine;

    private Vector2 networkPosition;
    private Vector2 networkVelocity;
    private double lastPacketTime;
    private bool hasNetworkData;

    private bool wasMoving;
    private float nextFullSync;

    private float lastLocalTouchTime = -10f;
    private float lastRequestTime = -10f;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        spawnPosition = transform.position;
        networkPosition = spawnPosition;
        wasMine = photonView.IsMine;
        // si no soy el dueño es kinematico
        rb.isKinematic = !wasMine;
    }

    private void OnEnable()
    {
        All.Add(this);

        PhotonNetwork.AddCallbackTarget(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        PhotonNetwork.RemoveCallbackTarget(this);
    }

    private void FixedUpdate()
    {
        bool mine = photonView.IsMine;

        // cambio el dueño
        if (mine != wasMine)
        {
            wasMine = mine;
            rb.isKinematic = !mine;
            rb.velocity = Vector2.zero;
        }

        if (mine)
        {
            if (GameManager.Instance != null && transform.position.y < GameManager.Instance.killY)
            {
                // si cae al vacio vuelve a su lugar
                ResetToSpawn();
            }
            return;
        }

        if (!hasNetworkData) return;

        // extrapolacion: ultima posicion + velocidad * tiempo transcurrido
        float lag = (float)(PhotonNetwork.Time - lastPacketTime);
        lag = Mathf.Clamp(lag, 0f, maxExtrapolationTime);

        Vector2 extrapolatedPosition = networkPosition + (networkVelocity * lag);

        rb.MovePosition(Vector2.MoveTowards(rb.position, extrapolatedPosition, Time.fixedDeltaTime * 20f));
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            // solo se manda si se mueve (o cada 2 segundos)
            bool moving = rb.velocity.sqrMagnitude > 0.0004f;
            if (moving || wasMoving || Time.time > nextFullSync)
            {
                stream.SendNext(rb.position);
                stream.SendNext(rb.velocity);
                nextFullSync = Time.time + 2.0f;
            }
            wasMoving = moving;
        }
        else
        {
            networkPosition = (Vector2)stream.ReceiveNext();
            networkVelocity = (Vector2)stream.ReceiveNext();
            lastPacketTime = info.SentServerTime;
            hasNetworkData = true;
        }
    }

    // si un jugador lo toca y no es el dueño, pide el ownership
    private void OnCollisionStay2D(Collision2D collision)
    {
        PlayerController player = collision.collider.GetComponent<PlayerController>();
        if (player == null || !player.HasLocalControl) return;

        lastLocalTouchTime = Time.time;

        if (!photonView.IsMine && Time.time - lastRequestTime > requestCooldown)
        {
            lastRequestTime = Time.time;
            photonView.RequestOwnership();
        }
    }

    // el dueño actual lo cede si no lo esta usando
    public void OnOwnershipRequest(PhotonView targetView, Player requestingPlayer)
    {
        if (targetView != photonView) return;
        if (!photonView.IsMine) return;

        bool iAmUsingIt = Time.time - lastLocalTouchTime < 0.3f;
        if (iAmUsingIt) return;

        targetView.TransferOwnership(requestingPlayer);
    }

    public void OnOwnershipTransfered(PhotonView targetView, Player previousOwner)
    {
        if (targetView != photonView) return;
        // se descartan los datos del dueño anterior
        hasNetworkData = false;
        networkPosition = rb.position;
        networkVelocity = Vector2.zero;
    }

    public void OnOwnershipTransferFailed(PhotonView targetView, Player senderOfFailedRequest)
    {
    }

    public void ResetToSpawn()
    {
        if (!photonView.IsMine) return;
        rb.position = spawnPosition;
        transform.position = spawnPosition;
        rb.velocity = Vector2.zero;
        rb.angularVelocity = 0f;
    }
}
