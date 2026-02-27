using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// PlayerController — handles all player physics and touch-based orbit locking.
///
/// Setup:
///   1. Create a player GameObject with a Rigidbody2D (Dynamic) and a Collider2D.
///   2. Attach this script to it.
///   3. Tag every "sun" / anchor object in the scene with the "Sun" tag.
///   4. Ensure GameManager is present in the scene (see GameManager.cs).
///
/// Gameplay loop:
///   • Player launches from the first Sun automatically.
///   • TAP  → attach a DistanceJoint2D to the nearest Sun and orbit it.
///   • TAP again → release the joint; player flies off tangentially.
///   • Reaching a new Sun (via trigger or distance check) awards points.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{
    // -------------------------------------------------------------------------
    // Inspector-exposed settings
    // -------------------------------------------------------------------------

    [Header("Launch")]
    [Tooltip("Initial velocity applied on game start.")]
    [SerializeField] private Vector2 _launchVelocity = new Vector2(3f, 5f);

    [Header("Orbit Joint")]
    [Tooltip("How far from the Sun centre the joint anchors (orbit radius).")]
    [SerializeField] private float _orbitRadius = 2.5f;

    [Tooltip("Maximum world-space distance within which a Sun can be locked on to.")]
    [SerializeField] private float _maxLockDistance = 10f;

    [Header("Scoring")]
    [Tooltip("Points awarded per completed orbit (360°).")]
    [SerializeField] private int _pointsPerOrbit = 10;

    // -------------------------------------------------------------------------
    // Private state
    // -------------------------------------------------------------------------

    private Rigidbody2D         _rb;
    private Camera              _cam;
    private DistanceJoint2D     _joint;
    private Transform           _lockedSun;

    // Orbit-completion tracking
    private float   _accumulatedAngle;
    private Vector2 _previousDirection;
    private bool    _isOrbiting;

    // Scored suns (prevent double-scoring the same sun consecutively)
    private Transform _lastScoredSun;

    // -------------------------------------------------------------------------
    // Lifecycle
    // -------------------------------------------------------------------------

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _rb.gravityScale = 0f;                    // top-down / space; no gravity
        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        _rb.interpolation          = RigidbodyInterpolation2D.Interpolate;
        _cam = Camera.main;
    }

    private void Start()
    {
        var sr = GetComponent<SpriteRenderer>();
        Debug.Log($"[PlayerController] Start — sprite={(sr != null && sr.sprite != null ? sr.sprite.name : "NULL")}" +
                  $", pos={transform.position}, vel={_launchVelocity}" +
                  $", gmState={GameManager.Instance?.State}");
        // Velocity is applied by GameManager.StartGame() via ResetPlayer() — not auto-launched here.
    }

    // -------------------------------------------------------------------------
    // Input — Update (touch-optimised, no mouse fallback to save CPU)
    // -------------------------------------------------------------------------

    private void Update()
    {
        if (GameManager.Instance == null || GameManager.Instance.State != GameManager.GameState.Playing)
            return;

        ProcessTouchInput();

        if (_isOrbiting)
            TrackOrbitProgress();
        else
            CheckOutOfBounds();
    }

    private void LateUpdate()
    {
        if (_cam == null) return;

        Vector3 target;
        float   speed;

        if (GameManager.Instance != null && GameManager.Instance.State == GameManager.GameState.Playing)
        {
            target = new Vector3(transform.position.x, transform.position.y, -10f);
            speed  = 8f;
        }
        else
        {
            target = new Vector3(0f, 0f, -10f);
            speed  = 4f;
        }

        _cam.transform.position = Vector3.Lerp(
            _cam.transform.position, target, speed * Time.unscaledDeltaTime);
    }

    /// <summary>
    /// Reads Unity Touch input.  Responds only to the FIRST touch that BEGINS
    /// this frame to avoid accidental multi-touch triggers.
    /// </summary>
    private void ProcessTouchInput()
    {
        if (Input.touchCount == 0) return;

        // Iterate only registered touches — more efficient than Input.GetTouch(0)
        // when multi-touch is possible.
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);

            if (touch.phase == TouchPhase.Began)
            {
                OnTap();
                break; // handle only the first qualifying touch per frame
            }
        }
    }

    // -------------------------------------------------------------------------
    // Tap logic — attach / detach joint
    // -------------------------------------------------------------------------

    private void OnTap()
    {
        if (_isOrbiting)
            ReleaseOrbit();
        else
            TryLockToNearestSun();
    }

    /// <summary>
    /// Finds the nearest GameObject tagged "Sun" within <see cref="_maxLockDistance"/>,
    /// then attaches a DistanceJoint2D so the player orbits it.
    /// </summary>
    private void TryLockToNearestSun()
    {
        GameObject[] suns = GameObject.FindGameObjectsWithTag("Sun");

        if (suns.Length == 0)
        {
            Debug.LogWarning("[PlayerController] No GameObjects tagged 'Sun' found in scene.");
            return;
        }

        // Linear scan — scene sun count is expected to be small (< 20).
        float     bestDist = float.MaxValue;
        Transform bestSun  = null;

        foreach (GameObject sun in suns)
        {
            float dist = Vector2.Distance(transform.position, sun.transform.position);
            if (dist < bestDist && dist <= _maxLockDistance)
            {
                bestDist = dist;
                bestSun  = sun.transform;
            }
        }

        if (bestSun == null)
        {
            Debug.Log("[PlayerController] No Sun within lock distance.");
            return;
        }

        AttachJoint(bestSun);
    }

    private void AttachJoint(Transform sun)
    {
        // Remove any stale joint before creating a new one.
        DetachJoint();

        _lockedSun = sun;

        _joint = gameObject.AddComponent<DistanceJoint2D>();
        _joint.connectedBody    = sun.GetComponent<Rigidbody2D>(); // null-safe; sun can be kinematic
        _joint.autoConfigureConnectedAnchor = false;
        _joint.connectedAnchor  = Vector2.zero;                    // joint at sun centre
        _joint.distance         = _orbitRadius;
        _joint.maxDistanceOnly  = false;                           // enforce exact radius
        _joint.enableCollision  = false;

        // Seed orbit tracking
        _previousDirection  = ((Vector2)transform.position - (Vector2)sun.position).normalized;
        _accumulatedAngle   = 0f;
        _isOrbiting         = true;

        // Award score for reaching a new sun
        ScoreNewSun(sun);

        Debug.Log($"[PlayerController] Locked to '{sun.name}' at distance {_orbitRadius:F2}.");
    }

    private void ReleaseOrbit()
    {
        DetachJoint();
        _isOrbiting = false;
        _lockedSun  = null;

        Debug.Log("[PlayerController] Released orbit.");
    }

    private void DetachJoint()
    {
        if (_joint != null)
        {
            Destroy(_joint);
            _joint = null;
        }
    }

    // -------------------------------------------------------------------------
    // Orbit-completion tracking
    // -------------------------------------------------------------------------

    /// <summary>
    /// Accumulates the signed angle swept since locking on.
    /// Awards points for every full 360° orbit.
    /// </summary>
    private void TrackOrbitProgress()
    {
        if (_lockedSun == null) return;

        Vector2 currentDirection = ((Vector2)transform.position - (Vector2)_lockedSun.position).normalized;

        // SignedAngle gives direction-aware delta in [-180, 180].
        float delta = Vector2.SignedAngle(_previousDirection, currentDirection);
        _accumulatedAngle += Mathf.Abs(delta);
        _previousDirection = currentDirection;

        if (_accumulatedAngle >= 360f)
        {
            _accumulatedAngle -= 360f;
            GameManager.Instance?.AddScore(_pointsPerOrbit);
            Debug.Log($"[PlayerController] Orbit complete! +{_pointsPerOrbit} pts.");
        }
    }

    // -------------------------------------------------------------------------
    // Out-of-bounds detection
    // -------------------------------------------------------------------------

    private const float MAX_DIST_FROM_SUN = 18f;

    /// <summary>
    /// Kills the player when they drift farther than MAX_DIST_FROM_SUN units
    /// from every sun in the scene.  Prevents the player from flying off-screen
    /// after a bad release.
    /// </summary>
    private void CheckOutOfBounds()
    {
        GameObject[] suns = GameObject.FindGameObjectsWithTag("Sun");
        if (suns.Length == 0) return;

        bool tooFar = true;
        foreach (GameObject sun in suns)
        {
            if (Vector2.Distance(transform.position, sun.transform.position) <= MAX_DIST_FROM_SUN)
            {
                tooFar = false;
                break;
            }
        }

        if (tooFar) TriggerDeath();
    }

    // -------------------------------------------------------------------------
    // Scoring helpers
    // -------------------------------------------------------------------------

    private void ScoreNewSun(Transform sun)
    {
        if (sun == _lastScoredSun) return; // already scored this sun
        _lastScoredSun = sun;
        GameManager.Instance?.AddScore(_pointsPerOrbit);
    }

    // -------------------------------------------------------------------------
    // Collision / trigger — game-over detection
    // -------------------------------------------------------------------------

    private void OnCollisionEnter2D(Collision2D col)
    {
        // Hitting a sun or any obstacle ends the game.
        if (col.gameObject.CompareTag("Sun") || col.gameObject.CompareTag("Obstacle"))
        {
            TriggerDeath();
        }
    }

    private void TriggerDeath()
    {
        if (GameManager.Instance == null) return;
        ReleaseOrbit();
        _rb.linearVelocity = Vector2.zero;
        GameManager.Instance.GameOver();
    }

    // -------------------------------------------------------------------------
    // Public API (called by UI buttons or GameManager)
    // -------------------------------------------------------------------------

    /// <summary>Reset player state when the scene restarts without a full reload.</summary>
    public void ResetPlayer(Vector2 startPosition, Vector2 startVelocity)
    {
        DetachJoint();
        _isOrbiting       = false;
        _lockedSun        = null;
        _lastScoredSun    = null;
        _accumulatedAngle = 0f;

        transform.position = startPosition;
        _rb.linearVelocity = startVelocity;

        // Snap the camera immediately so there is no visible slide from the old position.
        if (_cam != null)
            _cam.transform.position = new Vector3(startPosition.x, startPosition.y, -10f);
    }

    // -------------------------------------------------------------------------
    // Gizmos — visible in Scene view during development
    // -------------------------------------------------------------------------

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        // Draw lock-distance ring around player
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, _maxLockDistance);

        // Draw orbit radius ring around locked sun
        if (_lockedSun != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(_lockedSun.position, _orbitRadius);
        }
    }
#endif
}
