using UnityEngine;

/// <summary>
/// Slides a UI element left and right across its parent, easing at each end — the "swipe" finger of the
/// start hint. Moves the element's horizontal anchors, so its own offset and pivot (e.g. the fingertip)
/// are kept and the path is the parent's width. Tilts a little in the direction it moves.
/// Unscaled time: it keeps moving during the countdown whatever the time scale.
/// </summary>
public class UiSideToSide : MonoBehaviour
{
    [Tooltip("What is moved. Empty = this object.")]
    [SerializeField] private RectTransform target;
    [Tooltip("Left and right ends, as a part of the parent's width (0 = its left edge, 1 = its right edge).")]
    [SerializeField] private Vector2 range = new Vector2(0f, 1f);
    [Tooltip("Seconds for one trip, left to right (and the same back).")]
    [SerializeField, Min(0.1f)] private float tripTime = 0.9f;
    [Tooltip("Degrees it leans back against the way it is going (like a dragged finger), at full speed. 0 = no lean.")]
    [SerializeField] private float lean = 0f;
    [Tooltip("Start at the right end (true) or the left end (false).")]
    [SerializeField] private bool startRight = true;

    private float baseAngle;
    private float time;

    private void Awake()
    {
        if (target == null) target = (RectTransform)transform;
        baseAngle = target.localEulerAngles.z;
    }

    private void OnEnable()
    {
        time = 0f;
        Apply();
    }

    private void OnDisable()
    {
        if (target != null) target.localRotation = Quaternion.Euler(0f, 0f, baseAngle);
    }

    private void Update()
    {
        time += Time.unscaledDeltaTime;
        Apply();
    }

    private void Apply()
    {
        // Cosine: slow at both ends, fastest in the middle — like a real swipe.
        float phase = time / tripTime * Mathf.PI + (startRight ? 0f : Mathf.PI);
        float side = 0.5f + 0.5f * Mathf.Cos(phase);            // 1 = right end, 0 = left end
        float x = Mathf.Lerp(range.x, range.y, side);
        target.anchorMin = new Vector2(x, target.anchorMin.y);
        target.anchorMax = new Vector2(x, target.anchorMax.y);

        float velocity = -Mathf.Sin(phase);                      // +1 = moving right at full speed
        // The hand trails behind the fingertip: moving right tips its top to the left (counter-clockwise).
        target.localRotation = Quaternion.Euler(0f, 0f, baseAngle + velocity * lean);
    }
}
