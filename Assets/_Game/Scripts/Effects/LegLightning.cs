using UnityEngine;

/// <summary>
/// Electric bolts crackling off the runner's legs while the run boost buff is on (Runner.HasSpeedBonus).
/// Each leg is a knee → foot pair of bones; bolts start at random points along the shin and shoot back and
/// out from the runner. The bolt shapes change every Flicker Interval, and some bolts skip a flicker, so they
/// crackle. Shapes are kept relative to the leg, so they stay on it at full running speed.
/// Each bolt is two lines: a wide faint glow and a thin bright core.
/// </summary>
[RequireComponent(typeof(Runner))]
public class LegLightning : MonoBehaviour
{
    [System.Serializable]
    private struct Leg
    {
        public Transform knee;
        public Transform foot;
    }

    [Tooltip("Knee (Mixamo: LeftLeg / RightLeg) and foot bones of each leg.")]
    [SerializeField] private Leg[] legs;
    [Tooltip("Additive, untextured particle material.")]
    [SerializeField] private Material material;

    [Header("Bolts")]
    [SerializeField, Min(1)] private int boltsPerLeg = 3;
    [Tooltip("Metres, shortest and longest.")]
    [SerializeField] private Vector2 length = new Vector2(0.3f, 0.75f);
    [Tooltip("Kinks per bolt.")]
    [SerializeField, Range(2, 16)] private int segments = 7;
    [Tooltip("How far the kinks stray from a straight line, as a part of the bolt's length.")]
    [SerializeField, Range(0f, 0.6f)] private float jaggedness = 0.22f;
    [Tooltip("Seconds between new bolt shapes.")]
    [SerializeField, Min(0.01f)] private float flickerInterval = 0.05f;
    [Tooltip("Chance a bolt is shown in each flicker.")]
    [SerializeField, Range(0f, 1f)] private float showChance = 0.65f;

    [Header("Look")]
    [SerializeField] private Color coreColor = Color.white;
    [SerializeField] private Color glowColor = new Color(0.35f, 0.8f, 1f, 0.55f);
    [SerializeField, Min(0f)] private float coreWidth = 0.03f;
    [SerializeField, Min(0f)] private float glowWidth = 0.12f;

    private Runner runner;
    private Bolt[] bolts;
    private float flickerTimer;
    private bool shown;

    private class Bolt
    {
        public int leg;
        public float along;          // where on the shin it starts, 0 = knee, 1 = foot
        public Vector3[] offsets;    // runner-rotation space, from the start point
        public Vector3[] points;
        public LineRenderer core;
        public LineRenderer glow;
        public bool visible;
    }

    private void Awake()
    {
        runner = GetComponent<Runner>();
        if (legs == null || legs.Length == 0 || material == null) { enabled = false; return; }

        bolts = new Bolt[legs.Length * boltsPerLeg];
        for (int i = 0; i < bolts.Length; i++)
        {
            var bolt = new Bolt
            {
                leg = i / boltsPerLeg,
                offsets = new Vector3[segments + 1],
                points = new Vector3[segments + 1],
            };
            bolt.glow = MakeLine($"Lightning Glow {i}", glowWidth, glowColor);
            bolt.core = MakeLine($"Lightning {i}", coreWidth, coreColor);
            bolts[i] = bolt;
        }
        Show(false);
    }

    private LineRenderer MakeLine(string lineName, float width, Color color)
    {
        var go = new GameObject(lineName);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.positionCount = segments + 1;
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        // Thick at the leg, thinning out to a point.
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.6f), new Keyframe(1f, 0f));
        line.widthMultiplier = width;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
            new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(color.a, 0.6f), new GradientAlphaKey(0f, 1f) });
        line.colorGradient = gradient;
        line.enabled = false;
        return line;
    }

    private void LateUpdate()
    {
        bool on = runner.HasSpeedBonus && !runner.HasFallen;
        if (on != shown) Show(on);
        if (!on) return;

        flickerTimer -= Time.deltaTime;
        if (flickerTimer <= 0f)
        {
            flickerTimer = flickerInterval;
            foreach (Bolt bolt in bolts) Reshape(bolt);
        }

        // Every frame: put the shapes back on the legs, wherever they are now.
        Quaternion facing = transform.rotation;
        foreach (Bolt bolt in bolts)
        {
            if (!bolt.visible) continue;
            Leg leg = legs[bolt.leg];
            Vector3 start = Vector3.Lerp(leg.knee.position, leg.foot.position, bolt.along);
            for (int p = 0; p < bolt.points.Length; p++) bolt.points[p] = start + facing * bolt.offsets[p];
            bolt.core.SetPositions(bolt.points);
            bolt.glow.SetPositions(bolt.points);
        }
    }

    private void Show(bool on)
    {
        shown = on;
        flickerTimer = 0f;
        foreach (Bolt bolt in bolts)
        {
            bolt.visible = false;
            bolt.core.enabled = false;
            bolt.glow.enabled = false;
        }
    }

    // A new random bolt: from the shin, mostly backwards and out to the leg's side, a little down.
    private void Reshape(Bolt bolt)
    {
        bolt.visible = Random.value < showChance;
        bolt.core.enabled = bolt.visible;
        bolt.glow.enabled = bolt.visible;
        if (!bolt.visible) return;

        bolt.along = Random.Range(0.25f, 1f);
        float side = Vector3.Dot(legs[bolt.leg].foot.position - transform.position, transform.right) >= 0f ? 1f : -1f;
        Vector3 direction = new Vector3(side * Random.Range(0.3f, 1f), Random.Range(-0.5f, 0.35f), -Random.Range(0.6f, 1.2f)).normalized;
        float boltLength = Random.Range(length.x, length.y);

        // Two directions across the bolt, for the kinks.
        Vector3 across1 = Vector3.Cross(direction, Vector3.up);
        if (across1.sqrMagnitude < 0.01f) across1 = Vector3.right;
        across1.Normalize();
        Vector3 across2 = Vector3.Cross(direction, across1);

        int last = bolt.offsets.Length - 1;
        for (int p = 0; p <= last; p++)
        {
            float t = (float)p / last;
            // Straight at the start, wildest in the middle.
            float wild = (p == 0 ? 0f : jaggedness * boltLength * Mathf.Sin(t * Mathf.PI) + jaggedness * 0.3f * boltLength * t);
            bolt.offsets[p] = direction * (boltLength * t)
                              + across1 * Random.Range(-wild, wild)
                              + across2 * Random.Range(-wild, wild);
        }
    }
}
