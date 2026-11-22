using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public Transform cameraPivot;          // Main Camera, child of Player
    public float moveSpeed = 6f;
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
        walkPhase += Time.deltaTime * walkBobFrequency * Mathf.PI * 2f * moving;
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

        if (PauseMenu.IsOpen || (GameManager.I != null && GameManager.I.DayOver)) { SetCursorLocked(false); SetRunning(false); return; }
        if (k.escapeKey.wasPressedThisFrame) SetCursorLocked(false);
        if (m.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);
        if (!CanAct) { SetRunning(false); return; }

        // Look
        Vector2 look = m.delta.ReadValue() * mouseSensitivity;
        transform.Rotate(0f, look.x, 0f);
        pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
        ApplyCameraRotation();

        // Move relative to facing
        float x = (k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0);
        float z = (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0);
        Vector3 move = (transform.right * x + transform.forward * z).normalized * (moveSpeed * MoveSpeedMultiplier);
        vy = cc.isGrounded ? -2f : vy + Physics.gravity.y * Time.deltaTime;
        move.y = vy;
        cc.Move(move * Time.deltaTime);
        SetRunning(cc.isGrounded && (x != 0f || z != 0f));
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
