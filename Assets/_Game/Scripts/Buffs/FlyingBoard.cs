using UnityEngine;

/// <summary>
/// A board pulled by the magnet. A look-alike copy of the board flies in a short arc to the top of the
/// runner's stack (following the runner as it moves), and only lands on the stack — CollectBoards — when it
/// gets there. The board itself is already taken (hidden, respawning) when the flight starts.
/// </summary>
public class FlyingBoard : MonoBehaviour
{
    private Runner target;
    private Vector3 start;
    private Quaternion startRotation;
    private float duration;
    private float arcHeight;
    private float delay;
    private float time;

    /// <summary>Starts a flight from `board` (already collected) to `target`'s stack.</summary>
    /// <param name="speed">Metres per second; short hops are given a minimum time so they still read as a pull.</param>
    /// <param name="delay">Seconds before it lifts off, to string a group of boards out into a stream.</param>
    public static void Launch(Component board, Runner target, float speed, float arcHeight, float delay)
    {
        var flying = new GameObject("FlyingBoard").AddComponent<FlyingBoard>();
        Transform root = flying.transform;
        root.SetPositionAndRotation(board.transform.position, board.transform.rotation);
        CopyLook(board.transform, root);

        flying.target = target;
        flying.start = root.position;
        flying.startRotation = root.rotation;
        flying.arcHeight = arcHeight;
        flying.delay = delay;
        float distance = Vector3.Distance(flying.start, target.BoardStackTop);
        flying.duration = Mathf.Clamp(distance / Mathf.Max(speed, 0.01f), 0.2f, 0.7f);
    }

    // Mesh renderers only (the board's hidden renderers are copied as shown): no colliders, no scripts.
    private static void CopyLook(Transform board, Transform root)
    {
        foreach (MeshRenderer source in board.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!source.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;

            var part = new GameObject(source.name);
            part.transform.SetParent(root, false);
            part.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            part.transform.localScale = source.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var copy = part.AddComponent<MeshRenderer>();
            copy.sharedMaterials = source.sharedMaterials;
            copy.shadowCastingMode = source.shadowCastingMode;
        }
    }

    private void Update()
    {
        // Runner gone (level unloaded): nothing to land on.
        if (target == null) { Destroy(gameObject); return; }

        if (delay > 0f) { delay -= Time.deltaTime; return; }

        time += Time.deltaTime;
        float t = Mathf.Clamp01(time / duration);

        // Speeds up towards the hands, like being pulled, with a small hop on the way.
        float pull = t * t;
        Vector3 end = target.BoardStackTop;
        transform.position = Vector3.LerpUnclamped(start, end, pull) + Vector3.up * (arcHeight * 4f * t * (1f - t));
        transform.rotation = Quaternion.Slerp(startRotation, target.transform.rotation, t);

        if (t < 1f) return;

        // A runner that fell meanwhile keeps nothing.
        if (!target.HasFallen) target.CollectBoards(1);
        Destroy(gameObject);
    }
}
