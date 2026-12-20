using UnityEngine;

/// <summary>
/// Fits this RectTransform into Screen.safeArea, so nothing hides under a notch, camera hole
/// or the home bar. Put it on a full-screen panel (anchors 0..1); its children keep their own anchors.
/// Leave full-screen backgrounds/dims OUTSIDE it so they still cover the whole screen.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SafeArea : MonoBehaviour
{
    [Tooltip("Respect the left/right insets (landscape notches). Portrait games usually only need top/bottom.")]
    [SerializeField] private bool horizontal = true;
    [SerializeField] private bool top = true;
    [Tooltip("The home-bar inset at the bottom. Turn off if bottom buttons look too high.")]
    [SerializeField] private bool bottom = true;

    private RectTransform rect;
    private Rect lastSafe;
    private Vector2Int lastScreen;

    private void Awake() => rect = (RectTransform)transform;

    private void OnEnable() => Apply();

    private void Update()
    {
        if (Screen.safeArea != lastSafe || Screen.width != lastScreen.x || Screen.height != lastScreen.y)
            Apply();
    }

    private void Apply()
    {
        if (rect == null) rect = (RectTransform)transform;
        lastSafe = Screen.safeArea;
        lastScreen = new Vector2Int(Screen.width, Screen.height);
        if (Screen.width <= 0 || Screen.height <= 0) return;

        Vector2 min = new Vector2(lastSafe.xMin / Screen.width, lastSafe.yMin / Screen.height);
        Vector2 max = new Vector2(lastSafe.xMax / Screen.width, lastSafe.yMax / Screen.height);
        if (!horizontal) { min.x = 0f; max.x = 1f; }
        if (!bottom) min.y = 0f;
        if (!top) max.y = 1f;

        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
