using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public Transform cameraPivot;          // Main Camera, child of Player
    [Tooltip("Walking speed. Sprinting (bought in the night shop) is +50% on top, up to +100% with Sprint Speed upgrades.")]
    public float moveSpeed = 4f;
    [Header("Sprint (Shift, bought in the night shop)")]
    [Min(0.1f), Tooltip("Seconds of sprinting on a full bar, before Stamina upgrades (+25% each).")]
    public float baseStaminaSeconds = 3f;
    [Min(0f), Tooltip("Stamina starts refilling this long after you stop sprinting.")]
    public float staminaRegenDelay = 0.75f;
    [Min(0.1f), Tooltip("Seconds to refill an empty bar.")]
    public float staminaRefillSeconds = 3f;
    [Range(0f, 1f), Tooltip("After running the bar dry, you can't sprint again until it's back to this much.")]
    public float exhaustedResumeFraction = 0.3f;
    [Min(1f), Tooltip("Walk bob speeds up this much while sprinting.")]
    public float sprintBobMultiplier = 1.35f;
    public float Stamina01 { get; private set; } = 1f;   // full every time you enter the forest
    public bool Sprinting { get; private set; }
    public bool Exhausted { get; private set; }
    float lastSprintTime = float.NegativeInfinity;
    public float mouseSensitivity = 0.1f;
    public float maxPitch = 60f;
    [Header("Combat feedback")]
    [Range(0f, 1f), Tooltip("Camera recoil and damage shake. Set to 0 to turn camera shake off.")]
    public float screenShakeStrength = 0.65f;
    [Range(0f, 0.12f), Tooltip("Backward camera movement in metres. Use Shot Recoil Degrees for the upward kick.")]
    public float shotKickbackDistance = 0.08f;
    [Header("Upward shot recoil")]
    [Range(0f, 15f), Tooltip("How far the camera tilts UP after firing, before returning to your aim. Scaled by Screen Shake Strength.")]
    public float shotRecoilDegrees = 6f;
    [Min(0.01f)] public float shotRecoilRiseSeconds = 0.045f;
    [Min(0f)] public float shotRecoilHoldSeconds = 0.035f;
    [Min(0.01f)] public float shotRecoilReturnSeconds = 0.25f;
    public float ShotRecoilPeakSeconds => Mathf.Max(0.01f, shotRecoilRiseSeconds) + Mathf.Max(0f, shotRecoilHoldSeconds);
    float shotRecoilElapsed, shotRecoilFrom, shotRecoilPitch;
    bool shotRecoiling;
    [Header("Walking motion")]
    [Range(0f, 1f)] public float walkBobStrength = 0.6f;
    [Min(0f)] public float walkBobHeight = 0.025f;
    [Min(0.1f)] public float walkBobFrequency = 1.8f;
    public Vector2 WalkMotion { get; private set; }
    Vector3 cameraRestPosition;
    float kickback, walkPhase, walkWeight;
    Vector3 cameraKick;

    public void KickAfterShot()
    {
        kickback = Mathf.Clamp(shotKickbackDistance, 0f, 0.12f);
        shotRecoilFrom = shotRecoilPitch;
        shotRecoilElapsed = 0f;
        shotRecoiling = true;
    }

    public void AddCameraKick(Vector3 degrees)
    {
        cameraKick = Vector3.ClampMagnitude(cameraKick + degrees, 5f);
    }

    void LateUpdate()
    {
        if (!cameraPivot) return;
        bool active = CanAct && !PauseMenu.IsOpen;
        if (!active)
        {
            cameraKick = Vector3.zero;
            kickback = walkWeight = shotRecoilPitch = 0f;
            shotRecoiling = false;
        }
        if (shotRecoiling)
        {
            shotRecoilElapsed += Time.deltaTime;
            float rise = Mathf.Max(0.01f, shotRecoilRiseSeconds);
            float recover = Mathf.Max(0.01f, shotRecoilReturnSeconds);
            float peak = -shotRecoilDegrees; // Negative local X tilts the view upward.
            if (shotRecoilElapsed < rise)
                shotRecoilPitch = Mathf.Lerp(shotRecoilFrom, peak, Mathf.SmoothStep(0f, 1f, shotRecoilElapsed / rise));
            else if (shotRecoilElapsed < ShotRecoilPeakSeconds)
                shotRecoilPitch = peak;
            else
                shotRecoilPitch = Mathf.Lerp(peak, 0f, Mathf.SmoothStep(0f, 1f, (shotRecoilElapsed - ShotRecoilPeakSeconds) / recover));
            if (shotRecoilElapsed >= ShotRecoilPeakSeconds + recover)
            {
                shotRecoilPitch = 0f;
                shotRecoiling = false;
            }
        }
        Vector3 speed = cc.velocity;
        speed.y = 0f;
        float moving = active && cc.isGrounded ? Mathf.Clamp01(speed.magnitude / Mathf.Max(0.1f, moveSpeed)) : 0f;
        walkWeight = Mathf.MoveTowards(walkWeight, moving, Time.deltaTime * 6f);
        walkPhase += Time.deltaTime * walkBobFrequency * Mathf.PI * 2f * moving * (Sprinting ? sprintBobMultiplier : 1f);
        WalkMotion = new Vector2(Mathf.Sin(walkPhase), Mathf.Sin(walkPhase * 2f)) * walkWeight;
        ApplyCameraRotation();
        Vector3 bob = new Vector3(WalkMotion.x * 0.5f, WalkMotion.y, 0f) * (walkBobHeight * walkBobStrength);
        cameraPivot.localPosition = cameraRestPosition + bob + cameraPivot.localRotation * Vector3.back * (kickback * screenShakeStrength);
        kickback = Mathf.Lerp(kickback, 0f, 1f - Mathf.Exp(-22f * Time.deltaTime));
        cameraKick = Vector3.Lerp(cameraKick, Vector3.zero, 1f - Mathf.Exp(-18f * Time.deltaTime));
    }
    public float MoveSpeedMultiplier { get; set; } = 1f;

    void ApplyCameraRotation()
    {
        Vector3 recoil = cameraKick + new Vector3(shotRecoilPitch, 0f, 0f);
        cameraPivot.localRotation = Quaternion.Euler(new Vector3(pitch, 0f, 0f) + recoil * screenShakeStrength);
    }

    public bool CanAct =>
        !CurtainTransition.IsPlaying && Cursor.lockState == CursorLockMode.Locked &&
        !(GameManager.I != null && GameManager.I.DayOver);

    CharacterController cc;
    float vy, pitch;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (cameraPivot) cameraRestPosition = cameraPivot.localPosition;
    }
    void OnEnable()  => SetCursorLocked(true);
    void OnDisable()
    {
        SetCursorLocked(false);   // frees the mouse when you go back to the kitchen
        SetRunning(false);
        Sprinting = false;
        cameraKick = Vector3.zero;
        shotRecoiling = false;
        shotRecoilPitch = 0f;
        kickback = walkWeight = 0f;
        WalkMotion = Vector2.zero;
        if (cameraPivot)
        {
            cameraPivot.localPosition = cameraRestPosition;
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
    }

    bool running;
    void SetRunning(bool on)
    {
        if (on == running) return;
        running = on;
        if (on) AudioManager.Instance?.PlayLoopingSFX("running");
        else AudioManager.Instance?.StopLoopingSFX("running");
    }

    void Update()
    {
        var k = Keyboard.current; var m = Mouse.current;
        if (k == null || m == null) return;

        if (PauseMenu.IsOpen || (GameManager.I != null && GameManager.I.DayOver)) { SetCursorLocked(false); SetRunning(false); Sprinting = false; return; }
        if (k.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
        if (m.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);
        if (!CanAct) { SetRunning(false); Sprinting = false; return; }

        // Look
        Vector2 look = m.delta.ReadValue() * mouseSensitivity;
        transform.Rotate(0f, look.x, 0f);
        pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
        ApplyCameraRotation();

        // Move relative to facing
        float x = (k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0);
        float z = (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0);
        UpdateStamina(k.shiftKey.isPressed && (x != 0f || z != 0f));
        float speed = moveSpeed * MoveSpeedMultiplier * (Sprinting ? Upgrades.SprintSpeedMultiplier : 1f);
        Vector3 move = (transform.right * x + transform.forward * z).normalized * speed;
        vy = cc.isGrounded ? -2f : vy + Physics.gravity.y * Time.deltaTime;
        move.y = vy;
        cc.Move(move * Time.deltaTime);
        SetRunning(cc.isGrounded && (x != 0f || z != 0f));
    }

    // Hold Shift while moving to sprint (not while aiming). Running the bar dry locks sprint until it refills a bit.
    void UpdateStamina(bool wantsSprint)
    {
        float dt = Time.deltaTime;
        Sprinting = wantsSprint && Upgrades.Has(UpgradeId.Sprint) && !Exhausted && MoveSpeedMultiplier >= 1f;
        if (Sprinting)
        {
            lastSprintTime = Time.time;
            Stamina01 -= dt / (baseStaminaSeconds * Upgrades.StaminaMultiplier);
            if (Stamina01 <= 0f)
            {
                Stamina01 = 0f;
                Exhausted = true;
            }
        }
        else if (Time.time >= lastSprintTime + staminaRegenDelay)
            Stamina01 = Mathf.Min(1f, Stamina01 + dt / staminaRefillSeconds);
        if (Exhausted && Stamina01 >= exhaustedResumeFraction) Exhausted = false;
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
