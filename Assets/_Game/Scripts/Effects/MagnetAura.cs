using UnityEngine;

/// <summary>
/// Shows that the board magnet is on: a glowing ring on the ground at the magnet's reach, and rings that keep
/// shrinking from it in to the runner, like boards being pulled in. Blinks in the last seconds before it ends.
/// Started by the magnet buff (BoardMagnetSO); stops by itself, or when the runner falls.
/// </summary>
[RequireComponent(typeof(Runner))]
public class MagnetAura : MonoBehaviour
{
    [Tooltip("Additive, untextured particle material.")]
    [SerializeField] private Material material;
    [SerializeField] private Color color = new Color(0.75f, 0.45f, 1f, 0.9f);
    [Tooltip("Metres above the runner's feet, so the rings don't sink into the road.")]
    [SerializeField] private float height = 0.12f;

    [Header("Edge ring")]
    [SerializeField, Min(0f)] private float edgeWidth = 0.12f;
    [Tooltip("How much the edge ring's brightness breathes, 0 = steady.")]
    [SerializeField, Range(0f, 1f)] private float edgeBreathe = 0.35f;

    [Header("Pull rings")]
    [SerializeField, Min(1)] private int pullRings = 3;
    [Tooltip("Seconds for one ring to travel from the edge in to the runner.")]
    [SerializeField, Min(0.1f)] private float pullTime = 0.9f;
    [Tooltip("Radius the rings disappear at.")]
    [SerializeField, Min(0f)] private float innerRadius = 0.6f;
    [SerializeField, Min(0f)] private float pullWidth = 0.07f;

    [Header("Ending")]
    [Tooltip("Seconds before the end it starts blinking.")]
    [SerializeField, Min(0f)] private float blinkTime = 1.5f;

    private const int Segments = 64;

    private Runner runner;
    private LineRenderer edge;
    private LineRenderer[] pulls;
    private readonly Vector3[] points = new Vector3[Segments];
    private float radius;
    private float timeLeft;
    private float age;

    private void Awake()
    {
        runner = GetComponent<Runner>();
        edge = MakeRing("Magnet Edge", edgeWidth);
        pulls = new LineRenderer[pullRings];
        for (int i = 0; i < pullRings; i++) pulls[i] = MakeRing($"Magnet Pull {i}", pullWidth);
        SetVisible(false);
    }

    /// <summary>Turns the aura on for `duration` seconds, sized to the magnet's `reach` in metres.</summary>
    public void Show(float duration, float reach)
    {
        radius = reach;
        timeLeft = duration;
        age = 0f;
        SetVisible(true);
    }

    private LineRenderer MakeRing(string ringName, float width)
    {
        var go = new GameObject(ringName);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = Segments;
        line.widthMultiplier = width;
        line.alignment = LineAlignment.TransformZ; // lie flat on the ground, not face the camera
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private void SetVisible(bool on)
    {
        if (edge == null) return;
        edge.enabled = on;
        foreach (LineRenderer pull in pulls) pull.enabled = on;
    }

    private void LateUpdate()
    {
        if (timeLeft <= 0f) return;

        timeLeft -= Time.deltaTime;
        age += Time.deltaTime;
        if (timeLeft <= 0f || runner.HasFallen)
        {
            timeLeft = 0f;
            SetVisible(false);
            return;
        }

        // Fade in over the first moment; blink near the end so the player sees it running out.
        float fade = Mathf.Clamp01(age / 0.2f);
        if (timeLeft < blinkTime) fade *= Mathf.Round(Mathf.Repeat(timeLeft * 6f, 1f)) * 0.75f + 0.25f;

        Vector3 centre = transform.position + Vector3.up * height;

        float breathe = 1f - edgeBreathe * 0.5f * (1f + Mathf.Sin(age * 6f));
        DrawRing(edge, centre, radius, color.a * breathe * fade);

        for (int i = 0; i < pulls.Length; i++)
        {
            // Evenly spaced in time; each travels edge → runner, brightest half-way.
            float t = Mathf.Repeat(age / pullTime + (float)i / pulls.Length, 1f);
            float r = Mathf.Lerp(radius, innerRadius, t * t);
            DrawRing(pulls[i], centre, r, color.a * Mathf.Sin(t * Mathf.PI) * fade);
        }
    }

    private void DrawRing(LineRenderer line, Vector3 centre, float r, float alpha)
    {
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            points[i] = centre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }
        line.SetPositions(points);
        Color c = color;
        c.a = Mathf.Clamp01(alpha);
        line.startColor = c;
        line.endColor = c;
    }
}
