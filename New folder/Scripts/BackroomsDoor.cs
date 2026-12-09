using UnityEngine;

// Smooth swinging door with an animated lever handle.
//  open : lever presses down -> door starts to swing (while the lever is still down) -> lever springs back
//  close: door swings shut -> latch "click" (lever dips briefly and returns)
// The generator (BackroomsLevel0_Doors.cs) adds this to every door it builds and calls Toggle()
// when the player presses the interact key.
public sealed class BackroomsDoor : MonoBehaviour
{
    [Tooltip("The object that rotates around the hinge (the door leaf).")]
    public Transform hinge;
    [Tooltip("The lever handles; they turn about the door-local Z axis.")]
    public Transform lever;
    [Tooltip("Degrees the lever is pressed down.")]
    public float leverPressAngle = 38f;

    public bool IsOpen { get; private set; }

    // door swing
    float angle;        // current yaw of the hinge (degrees)
    float from, to;     // animation start / end
    float t = 1f;       // 0..1 swing progress
    float duration = 0.9f;
    float startDelay;   // seconds before the swing starts (lever goes down first)

    // lever
    enum LeverMode { Idle, Open, Click }
    LeverMode leverMode = LeverMode.Idle;
    float leverTime;
    float leverAngle;

    const float PressTime = 0.14f;     // lever goes down
    const float HoldUntil = 0.34f;     // lever stays down (door is already moving)
    const float ReleaseEnd = 0.68f;    // lever back at rest
    const float ClickDown = 0.07f, ClickEnd = 0.30f;

    static float Smoother(float x) { x = Mathf.Clamp01(x); return x * x * x * (x * (x * 6f - 15f) + 10f); }   // soft start and stop

    public void SetImmediate(float yaw, bool open)
    {
        angle = from = to = yaw;
        t = 1f;
        startDelay = 0f;
        IsOpen = open;
        leverMode = LeverMode.Idle;
        leverAngle = 0f;
        Apply();
    }

    // openYaw: signed target angle used when opening. fullTime: seconds for a full swing.
    public void Toggle(float openYaw, float fullTime)
    {
        bool wasClosed = !IsOpen && t >= 1f && Mathf.Abs(angle) < 1f;
        IsOpen = !IsOpen;
        from = angle;
        to = IsOpen ? openYaw : 0f;
        float frac = Mathf.Abs(openYaw) > 0.01f ? Mathf.Clamp01(Mathf.Abs(to - from) / Mathf.Abs(openYaw)) : 1f;
        duration = Mathf.Max(0.25f, fullTime * Mathf.Max(0.35f, frac));
        t = 0f;

        if (IsOpen && wasClosed)
        {
            // latched door: press the lever first, the door follows a moment later
            leverMode = LeverMode.Open;
            leverTime = 0f;
            startDelay = PressTime * 0.85f;
        }
        else
        {
            startDelay = 0f;
            if (leverMode == LeverMode.Click) leverMode = LeverMode.Idle;
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;

        // --- door swing
        if (t < 1f)
        {
            if (startDelay > 0f) startDelay -= dt;
            else
            {
                t = Mathf.Min(1f, t + dt / duration);
                angle = Mathf.LerpUnclamped(from, to, Smoother(t));
                if (t >= 1f && !IsOpen && Mathf.Abs(to) < 0.01f)
                {
                    // door reached the frame: the latch clicks
                    leverMode = LeverMode.Click;
                    leverTime = 0f;
                }
            }
        }

        // --- lever
        float target = 0f;
        switch (leverMode)
        {
            case LeverMode.Open:
                leverTime += dt;
                if (leverTime < PressTime) target = Smoother(leverTime / PressTime);
                else if (leverTime < HoldUntil) target = 1f;
                else if (leverTime < ReleaseEnd)
                {
                    float x = (leverTime - HoldUntil) / (ReleaseEnd - HoldUntil);
                    // spring back with a tiny overshoot past the rest position
                    target = 1f - Smoother(x) - 0.06f * Mathf.Sin(Mathf.PI * x);
                }
                else { leverMode = LeverMode.Idle; target = 0f; }
                break;

            case LeverMode.Click:
                leverTime += dt;
                if (leverTime < ClickDown) target = 0.45f * Smoother(leverTime / ClickDown);
                else if (leverTime < ClickEnd) target = 0.45f * (1f - Smoother((leverTime - ClickDown) / (ClickEnd - ClickDown)));
                else { leverMode = LeverMode.Idle; target = 0f; }
                break;
        }
        leverAngle = target * leverPressAngle;

        Apply();
    }

    void Apply()
    {
        if (hinge != null) hinge.localRotation = Quaternion.Euler(0f, angle, 0f);
        if (lever != null) lever.localRotation = Quaternion.Euler(0f, 0f, leverAngle);   // +Z turns the lever tip (it points toward the hinge) down
    }
}
