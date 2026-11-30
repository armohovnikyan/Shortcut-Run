using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Makes a button feel pressed: squeezes while held, springs back with a little overshoot when let go.
/// Punch() = a bounce for "it worked"; Shake() = a quick wiggle for "can't right now".
/// Scale and a Z wiggle only (no position change), so it never fights a layout group.
/// Runs on unscaled time and stops touching the transform once it has settled.
/// </summary>
public class UiPressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    [Tooltip("What is animated. Empty = this object.")]
    [SerializeField] private RectTransform target;
    [Tooltip("Squeezes only while this is interactable. Empty = the Selectable on this object, if any.")]
    [SerializeField] private Selectable selectable;

    [Header("Press")]
    [Tooltip("Size while held down.")]
    [SerializeField, Range(0.5f, 1f)] private float pressedScale = 0.88f;
    [Tooltip("How hard it springs to its size. Higher = snappier.")]
    [SerializeField, Min(1f)] private float stiffness = 450f;
    [Tooltip("How fast the bounce dies. Lower = more wobble.")]
    [SerializeField, Min(0f)] private float damping = 16f;

    [Header("Punch (it worked)")]
    [Tooltip("Kick given to the size: about how much bigger it gets for a moment.")]
    [SerializeField, Min(0f)] private float punchStrength = 7f;

    [Header("Shake (can't right now)")]
    [SerializeField, Min(0f)] private float shakeAngle = 9f;
    [SerializeField, Min(0.01f)] private float shakeDuration = 0.32f;

    private bool held;
    private float scale = 1f;
    private float velocity;
    private float shakeTime = -1f;
    private bool animating;

    private void Awake()
    {
        if (target == null) target = (RectTransform)transform;
        if (selectable == null) TryGetComponent(out selectable);
    }

    private void OnDisable()
    {
        held = false;
        scale = 1f;
        velocity = 0f;
        shakeTime = -1f;
        animating = false;
        if (target != null)
        {
            target.localScale = Vector3.one;
            target.localRotation = Quaternion.identity;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (selectable != null && !selectable.interactable) return;
        held = true;
        animating = true;
    }

    public void OnPointerUp(PointerEventData eventData) => held = false;
    public void OnPointerExit(PointerEventData eventData) => held = false;

    /// <summary>A springy bounce, bigger then back: the press did something.</summary>
    public void Punch()
    {
        velocity += punchStrength;
        animating = true;
    }

    /// <summary>A short left-right wiggle: pressed, but nothing can happen now.</summary>
    public void Shake()
    {
        shakeTime = 0f;
        animating = true;
    }

    private void Update()
    {
        if (!animating) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f); // a hitch must not explode the spring

        // Spring towards the held / normal size.
        float goal = held ? pressedScale : 1f;
        velocity += (goal - scale) * stiffness * dt;
        velocity *= Mathf.Exp(-damping * dt);
        scale += velocity * dt;

        float angle = 0f;
        if (shakeTime >= 0f)
        {
            shakeTime += dt;
            float t = shakeTime / shakeDuration;
            if (t >= 1f) shakeTime = -1f;
            else angle = Mathf.Sin(t * Mathf.PI * 6f) * (1f - t) * shakeAngle;
        }

        // Settled: snap exactly and stop, so the canvas isn't redrawn every frame for nothing.
        if (!held && shakeTime < 0f && Mathf.Abs(scale - 1f) < 0.001f && Mathf.Abs(velocity) < 0.01f)
        {
            scale = 1f;
            velocity = 0f;
            animating = false;
        }

        target.localScale = new Vector3(scale, scale, 1f);
        target.localRotation = Quaternion.Euler(0f, 0f, angle);
    }
}
