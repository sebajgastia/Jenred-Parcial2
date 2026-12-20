using System.Collections.Generic;
using Photon.Pun;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
// avatar de cada jugador: lo simula su dueño y los demas lo interpolan
public class PlayerController : MonoBehaviourPun, IPunObservable
{
    // lista de todos los avatares de la escena
    public static readonly List<PlayerController> All = new List<PlayerController>();
    public static PlayerController Local { get; private set; }

    // latencia del ultimo paquete recibido (se muestra en pantalla)
    public static float LastPacketLatencyMs { get; private set; }

    // la animacion no se manda por red: se sincronizan flags y cada cliente
    // le pasa los valores a su Animator
    [SerializeField] private Animator animator;
    private bool isMoving;
    private bool isRising;
    private const byte FLAG_MOVING = 8;
    private const byte FLAG_RISING = 16;

    [Header("Movimiento")]
    public float moveSpeed = 6f;
    public float jumpVelocity = 12f;
    public float airAcceleration = 40f;
    public float airDrag = 8f;
    public float coyoteTime = 0.1f;
    public float jumpBufferTime = 0.12f;

    [Header("Soga")]
    [Tooltip("Distancia maxima entre dos jugadores atados.")]
    public float ropeLength = 5f;
    [Tooltip("Que tan rapido la soga corrige el exceso de distancia (0-1).")]
    public float ropeStiffness = 0.6f;
    [Tooltip("Velocidad maxima con la que la soga puede arrastrar a un jugador.")]
    public float ropePullMax = 20f;

    [Header("Red")]
    [Tooltip("Velocidad de suavizado para la interpolacion")]
    public float interpolationSpeed = 15f;
    [Tooltip("Si la diferencia es mayor a esto, teletransportamos en vez de interpolar (respawn).")]
    public float snapDistance = 4f;

    [Header("Visual")]
    public SpriteRenderer body;
    public TMP_Text nameLabel;

    public int Slot { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool IsDead { get; private set; }
    private bool HasActiveOwner => photonView.Owner != null && !photonView.Owner.IsInactive;
    public bool ParticipatesInRope => !IsDead && HasActiveOwner;
    public bool HasLocalControl => PhotonNetwork.InRoom && photonView.IsMine && HasActiveOwner &&
        photonView.OwnerActorNr == PhotonNetwork.LocalPlayer.ActorNumber;
    public Collider2D Collider { get { return col; } }
    public Vector2 Position { get { return rb.position; } }

    private Rigidbody2D rb;
    private Collider2D col;
    private float localGravityScale;

    private float horizontal;
    private float lastJumpPressedTime = -10f;
    private float lastGroundedTime = -10f;
    private bool facingRight = true;
    private float pendingBounce;

    private Vector2 targetPosition;
    private bool hasNetworkData;

    private Vector2 lastSentPosition;
    private byte lastSentFlags = 255;
    private float nextFullSync;

    private const int PACKET_SIZE = 9;
    private const byte FLAG_GROUNDED = 1;
    private const byte FLAG_FACING_RIGHT = 2;
    private const byte FLAG_DEAD = 4;

    [SerializeField] private SpriteRenderer avatarIcon;
    private string avatarIdSolicitado;

    // despues de reaparecer los companeros tardan en llegar a su punto, no se tira de la soga
    private const float RopeGraceTime = 1f;
    private float ropeFreeUntil;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<Collider2D>();
        localGravityScale = rb.gravityScale;
        RefreshPhysicsAuthority(HasLocalControl);
    }

    // el avatar local usa fisica, los remotos son kinematicos y se mueven por interpolacion
    private void RefreshPhysicsAuthority(bool localControl)
    {
        if (rb.isKinematic == localControl)
        {
            rb.isKinematic = !localControl;
            rb.gravityScale = localControl ? localGravityScale : 0f;
            rb.velocity = Vector2.zero;
            horizontal = 0f;
            pendingBounce = 0f;
            lastJumpPressedTime = -10f;
            lastGroundedTime = -10f;
            hasNetworkData = false;
            nextFullSync = 0f;
        }
        bool simulate = HasActiveOwner && !IsDead &&
            (GameManager.Instance == null || !GameManager.Instance.IsFinalVictory);
        if (rb.simulated != simulate)
        {
            rb.simulated = simulate;
            if (simulate) ColorGate.RefreshAll();
        }

        if (localControl) Local = this;
        else if (Local == this) Local = null;
    }
    private void UpdateAnimation()
    {
        if (animator == null)
            return;

        animator.SetBool("IsGrounded", IsGrounded && !isRising);
        animator.SetBool("IsMoving", isMoving);
        animator.SetBool("IsRising", isRising);
    }

    private void OnEnable()
    {
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        if (Local == this) Local = null;
    }

    private void Start()
    {
        targetPosition = rb.position;
        Slot = -1;
        RefreshIdentity();
        InvokeRepeating("RefreshIdentity", 0.5f, 0.5f);
    }

    public void ShowNamePlaceholder(string value)
    {
        if (nameLabel != null && photonView.Owner == null) nameLabel.text = value;
    }

    // color, nombre y avatar salen de propiedades que Photon ya sincroniza
    private void RefreshIdentity()
    {
        if (photonView.Owner == null) return;

        int slot = RoomProps.GetSlot(photonView.Owner);
        if (slot != Slot)
        {
            Slot = slot;
            if (body != null)
            {
                Color c = NetKeys.ColorOfSlot(Slot);
                c.a = body.color.a;
                body.color = c;
            }
            ColorGate.RefreshAll();
        }

        if (nameLabel != null) nameLabel.text = photonView.Owner.NickName;
        if (avatarIcon == null) return;

        photonView.Owner.CustomProperties.TryGetValue(NetKeys.AVATAR_KEY, out object value);
        string avatarId = value as string;

        if (avatarIdSolicitado == avatarId) return;

        avatarIdSolicitado = avatarId;
        avatarIcon.sprite = null;

        if (string.IsNullOrEmpty(avatarId)) return;

        StartCoroutine(NicknameApi.CargarIconoPokemon(avatarId, icono =>
        {
            if (avatarIcon != null && avatarIdSolicitado == avatarId)
                avatarIcon.sprite = icono;
        }));
    }

    // el input solo lo lee el jugador local
    void Update()
    {
        if (!HasLocalControl)
            return;

        bool canMove = !IsDead && !ChatUI.IsTyping && (GameManager.Instance == null || GameManager.Instance.CanMove);

        if (!canMove)
        {
            horizontal = 0f;
            return;
        }

        horizontal = Input.GetAxisRaw("Horizontal");
        if (horizontal > 0.01f) facingRight = true;
        else if (horizontal < -0.01f) facingRight = false;
        if (body != null) body.flipX = !facingRight;

        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
        {
            lastJumpPressedTime = Time.time;
        }

        // pozo sin fondo: si cae por debajo del limite, muere
        if (GameManager.Instance != null && transform.position.y < GameManager.Instance.killY)
        {
            Die();
        }
    }

    private void FixedUpdate()
    {
        bool localControl = HasLocalControl;
        RefreshPhysicsAuthority(localControl);
        if (!rb.simulated) return;
        if (!localControl)
        {
            InterpolateRemote();
            return;
        }

        if (IsDead) return;

        // en el suelo se mueve directo, en el aire acelera de a poco
        IsGrounded = CheckGrounded();
        if (IsGrounded) lastGroundedTime = Time.time;

        Vector2 velocity = rb.velocity;

        if (IsGrounded)
        {
            velocity.x = horizontal * moveSpeed;
        }
        else if (Mathf.Abs(horizontal) > 0.01f)
        {
            velocity.x = Mathf.MoveTowards(velocity.x, horizontal * moveSpeed, airAcceleration * Time.fixedDeltaTime);
        }
        else
        {
            velocity.x = Mathf.MoveTowards(velocity.x, 0f, airDrag * Time.fixedDeltaTime);
        }

        // salto con coyote time y buffer para que se sienta mejor
        bool wantsJump = Time.time - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime;
        if (wantsJump && canJump)
        {
            velocity.y = jumpVelocity;
            lastJumpPressedTime = -10f;
            lastGroundedTime = -10f;
        }

        // rebote del trampolin
        if (pendingBounce > 0f)
        {
            velocity.y = pendingBounce;
            pendingBounce = 0f;
            lastGroundedTime = -10f;
        }

        ApplyRope(ref velocity);

        rb.velocity = velocity;
        isMoving = Mathf.Abs(velocity.x) > 0.05f;
        isRising = velocity.y > 0.05f;
        UpdateAnimation();
    }

    // la soga limita la distancia con el vecino: se saca la velocidad que lo aleja
    private void ApplyRope(ref Vector2 velocity)
    {
        if (!ParticipatesInRope || Time.time < ropeFreeUntil) return;
        for (int i = 0; i < All.Count; i++)
        {
            PlayerController other = All[i];
            if (!IsRopeNeighbour(other)) continue;

            Vector2 toMe = rb.position - other.Position;
            float distance = toMe.magnitude;
            if (distance <= ropeLength || distance < 0.001f) continue;

            // si yo estoy apoyado y el otro no, es el otro el que se mueve
            if (IsGrounded && !other.IsGrounded) continue;

            Vector2 direction = toMe / distance;
            float excess = distance - ropeLength;
            float correction = Mathf.Min(excess / Time.fixedDeltaTime * ropeStiffness, ropePullMax);

            float radial = Vector2.Dot(velocity, direction);
            if (radial > -correction)
            {
                velocity += direction * (-correction - radial);
            }
        }
    }

    // estan atados si no hay otro jugador entre ellos en el orden de la soga
    public bool IsRopeNeighbour(PlayerController other)
    {
        if (other == this || !ParticipatesInRope || !other.ParticipatesInRope ||
            gameObject.scene != other.gameObject.scene) return false;
        bool comesBefore = CompareRopeOrder(this, other) < 0;
        PlayerController first = comesBefore ? this : other;
        PlayerController last = comesBefore ? other : this;

        for (int i = 0; i < All.Count; i++)
        {
            PlayerController candidate = All[i];
            if (candidate.ParticipatesInRope && candidate.gameObject.scene == gameObject.scene &&
                CompareRopeOrder(first, candidate) < 0 && CompareRopeOrder(candidate, last) < 0) return false;
        }
        return true;
    }

    public static int CompareRopeOrder(PlayerController first, PlayerController second)
    {
        int slotOrder = first.Slot.CompareTo(second.Slot);

        if (slotOrder != 0) return slotOrder;
        int actorOrder = first.photonView.OwnerActorNr.CompareTo(second.photonView.OwnerActorNr);
        return actorOrder != 0 ? actorOrder : first.photonView.ViewID.CompareTo(second.photonView.ViewID);
    }

    public void Bounce(float bounceVelocity)
    {
        if (!HasLocalControl || IsDead) return;
        pendingBounce = bounceVelocity;
    }

    // solo el dueño decide que murio y le avisa al master
    public void Die()
    {
        if (!HasLocalControl || IsDead) return;
        if (GameManager.Instance != null && GameManager.Instance.LevelFinished) return;

        SetDead(true);
        rb.velocity = Vector2.zero;
        rb.simulated = false;

        if (LevelNetwork.Instance != null) LevelNetwork.Instance.ReportDeath();
    }

    // el master decide cuando reaparecen y cada dueño vuelve a su punto
    public void Respawn(Vector2 position)
    {
        if (!HasLocalControl) return;

        SetDead(false);
        ropeFreeUntil = Time.time + RopeGraceTime;
        rb.position = position;
        transform.position = position;
        rb.velocity = Vector2.zero;
        horizontal = 0f;
        lastJumpPressedTime = -10f;
        lastGroundedTime = -10f;
        pendingBounce = 0f;
    }

    private void SetDead(bool dead)
    {
        if (IsDead == dead) return;
        IsDead = dead;

        if (body != null) body.enabled = !dead;
        if (nameLabel != null) nameLabel.gameObject.SetActive(!dead);
        RefreshPhysicsAuthority(HasLocalControl);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!HasLocalControl) return;
        if (other.GetComponent<Hazard>() != null) Die();
    }

    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[8];

    // en el suelo si hay un contacto que lo empuja hacia arriba o algo solido justo abajo
    private bool CheckGrounded()
    {
        int count = rb.GetContacts(groundContacts);
        for (int i = 0; i < count; i++)
        {
            if (groundContacts[i].collider != null && groundContacts[i].collider.isTrigger) continue;
            if (groundContacts[i].normal.y > 0.5f) return true;
        }

        Bounds bounds = col.bounds;
        Vector2 center = new Vector2(bounds.center.x, bounds.min.y - 0.05f);
        Vector2 size = new Vector2(bounds.size.x * 0.8f, 0.2f);

        Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, 0f);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == col || hits[i].isTrigger) continue;
            if (hits[i].attachedRigidbody != null && hits[i].attachedRigidbody.GetComponent<PlayerController>() != null) continue;
            return true;
        }
        return false;
    }

    // paquete de 9 bytes: x (4), y (4) y flags (1).
    // solo se manda si algo cambio o cada 2 segundos
    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            Vector2 position = rb.position;
            byte flags = 0;
            if (IsGrounded) flags |= FLAG_GROUNDED;
            if (facingRight) flags |= FLAG_FACING_RIGHT;
            if (IsDead) flags |= FLAG_DEAD;

            if (isMoving) flags |= FLAG_MOVING;
            if (isRising) flags |= FLAG_RISING;

            bool changed = (position - lastSentPosition).sqrMagnitude > 0.0001f || flags != lastSentFlags;
            if (changed || Time.time > nextFullSync)
            {
                byte[] writeBuffer = new byte[PACKET_SIZE];

                System.BitConverter.TryWriteBytes(new System.Span<byte>(writeBuffer, 0, 4), position.x);

                System.BitConverter.TryWriteBytes(new System.Span<byte>(writeBuffer, 4, 4), position.y);

                writeBuffer[8] = flags;

                stream.SendNext(writeBuffer);

                lastSentPosition = position;
                lastSentFlags = flags;

                nextFullSync = Time.time + 2.0f;
            }
        }
        else
        {
            // los demas clientes guardan el destino y lo interpolan
            byte[] readBuffer = (byte[])stream.ReceiveNext();
            float x = System.BitConverter.ToSingle(readBuffer, 0);
            float y = System.BitConverter.ToSingle(readBuffer, 4);
            byte flags = readBuffer[8];

            targetPosition = new Vector2(x, y);
            IsGrounded = (flags & FLAG_GROUNDED) != 0;
            isMoving = (flags & FLAG_MOVING) != 0;
            isRising = (flags & FLAG_RISING) != 0;
            UpdateAnimation();
            facingRight = (flags & FLAG_FACING_RIGHT) != 0;
            if (body != null) body.flipX = !facingRight;
            SetDead((flags & FLAG_DEAD) != 0);

            if (!hasNetworkData && rb.simulated)
            {
                hasNetworkData = true;
                rb.position = targetPosition;
                transform.position = targetPosition;
            }

            // latencia = tiempo actual - momento en que se envio
            double latency = PhotonNetwork.Time - info.SentServerTime;
            LastPacketLatencyMs = (float)latency * 1000f;
        }
    }

    // si esta muy lejos se teletransporta (respawn), si no se suaviza
    private void InterpolateRemote()
    {
        if (!hasNetworkData) return;

        if ((targetPosition - rb.position).sqrMagnitude > snapDistance * snapDistance)
        {
            rb.position = targetPosition;
            return;
        }

        Vector2 nextPosition = Vector2.Lerp(rb.position, targetPosition, Time.fixedDeltaTime * interpolationSpeed);
        rb.MovePosition(nextPosition);
    }
}
