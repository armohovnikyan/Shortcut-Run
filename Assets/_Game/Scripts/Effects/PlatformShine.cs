using UnityEngine;

/// <summary>
/// A shiny circle that appears in the middle of a platform's top and grows out to its edge, fading as it goes.
/// Two rings, the second a moment after the first, plus a quick soft flash in the centre.
/// Played by MultiplierPlatform when the player lands on it. Builds its quads the first time it plays.
/// </summary>
public class PlatformShine : MonoBehaviour
{
    [Tooltip("Additive, untextured-friendly particle material; the ring texture is set on it.")]
    [SerializeField] private Material material;
    [Tooltip("Glowing ring texture (white, alpha = shape).")]
    [SerializeField] private Texture2D ringTexture;
    [Tooltip("Soft round glow texture for the centre flash.")]
    [SerializeField] private Texture2D flashTexture;
    [Tooltip("The platform's mesh; its size sets how far the shine grows. Empty = the first renderer in the children.")]
    [SerializeField] private Renderer body;
    [Tooltip("Metres above the platform's pivot (its top surface), so the shine doesn't sink into it.")]
    [SerializeField] private float height = 0.03f;

    [Header("Animation")]
    [SerializeField, Min(0.05f)] private float duration = 0.65f;
    [Tooltip("Seconds after the first ring that the second one starts.")]
    [SerializeField, Min(0f)] private float secondRingDelay = 0.14f;
    [Tooltip("Size the rings start at, as a part of the platform's width.")]
    [SerializeField, Range(0f, 1f)] private float startSize = 0.1f;
    [Tooltip("Size the rings grow to, as a part of the platform's width. 1 = the rim.")]
    [SerializeField, Range(0.1f, 1.5f)] private float endSize = 0.75f;
    [SerializeField] private Color color = new Color(1f, 1f, 0.9f, 1f);

    private static Mesh quadMesh;
    private Renderer ringA, ringB, flash;
    private MaterialPropertyBlock block;
    private float age = -1f;
    private float diameter;

    /// <summary>Starts the shine from the centre. Playing it again restarts it.</summary>
    public void Play()
    {
        if (material == null) return;
        if (body == null) body = GetComponentInChildren<Renderer>(true); // before Build: not one of our quads
        if (ringA == null) Build();

        Bounds bounds = body != null ? body.bounds : new Bounds(transform.position, Vector3.one * 3f);
        // Bounds are in world metres but the quads are our children: undo our own scale (levels are scaled up).
        float scale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
        diameter = Mathf.Min(bounds.size.x, bounds.size.z) / scale;

        age = 0f;
        SetVisible(true);
        Animate();
    }

    private void Build()
    {
        block = new MaterialPropertyBlock();
        flash = MakeQuad("Shine Flash");
        ringA = MakeQuad("Shine Ring A");
        ringB = MakeQuad("Shine Ring B");
        SetVisible(false);
    }

    private Renderer MakeQuad(string quadName)
    {
        // Only a picture, no collider: it must never be stood on or hit.
        quadMesh ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var go = new GameObject(quadName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * height;
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // flat, facing up
        go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private void SetVisible(bool on)
    {
        if (ringA == null) return;
        ringA.enabled = on;
        ringB.enabled = on;
        flash.enabled = on;
    }

    private void Update()
    {
        if (age < 0f) return;
        age += Time.deltaTime;
        if (age >= duration + secondRingDelay)
        {
            age = -1f;
            SetVisible(false);
            return;
        }
        Animate();
    }

    private void Animate()
    {
        DrawRing(ringA, age / duration, 1f);
        DrawRing(ringB, (age - secondRingDelay) / duration, 0.6f);

        // Centre flash: pops up quickly and is gone by a third of the way.
        float f = Mathf.Clamp01(age / (duration * 0.35f));
        Draw(flash, flashTexture, diameter * endSize * Mathf.Lerp(0.3f, 0.75f, f), (1f - f) * (1f - f) * 0.9f);
    }

    private void DrawRing(Renderer ring, float t, float strength)
    {
        if (t < 0f || t > 1f) { Draw(ring, ringTexture, 0f, 0f); return; }
        float grow = 1f - (1f - t) * (1f - t) * (1f - t);   // fast out of the centre, slowing at the edge
        float fadeIn = Mathf.Clamp01(t / 0.12f);
        float fadeOut = 1f - t * t;
        // The ring texture's bright line sits at 85% of the quad, so 1.12 puts it at End Size of the platform's width.
        Draw(ring, ringTexture, diameter * 1.12f * Mathf.Lerp(startSize, endSize, grow), fadeIn * fadeOut * strength);
    }

    private void Draw(Renderer quad, Texture2D texture, float size, float alpha)
    {
        quad.transform.localScale = new Vector3(size, size, 1f);
        quad.GetPropertyBlock(block);
        if (texture != null) block.SetTexture("_BaseMap", texture);
        Color c = color;
        c.a *= Mathf.Clamp01(alpha);
        block.SetColor("_BaseColor", c);
        quad.SetPropertyBlock(block);
    }
}
