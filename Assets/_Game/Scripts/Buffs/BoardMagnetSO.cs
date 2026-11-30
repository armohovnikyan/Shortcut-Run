using UnityEngine;

// Board magnet: one sweep — every board lying within the radius around the player is taken at once and flies
// to the player's hands, landing on the stack as it arrives.
[CreateAssetMenu(fileName = "BoardMagnet", menuName = "Scriptable Objects/Buffs/Board Magnet")]
public class BoardMagnetSO : BuffSO
{
    [Tooltip("Metres around the player. Every collectable board inside is picked up.")]
    [SerializeField, Min(0f)] private float radius = 6f;
    [Tooltip("Layers the collectable boards are on. Everything = works, but checks more colliders.")]
    [SerializeField] private LayerMask boardLayers = ~0;

    [Header("Flight to the hands")]
    [Tooltip("Metres per second the boards fly at. They join the stack when they arrive.")]
    [SerializeField, Min(0.1f)] private float flySpeed = 18f;
    [Tooltip("Height of the hop on the way, in metres.")]
    [SerializeField, Min(0f)] private float flyArc = 1.2f;
    [Tooltip("Seconds between boards leaving in one sweep, so a group comes in as a stream.")]
    [SerializeField, Min(0f)] private float flyStagger = 0.04f;

    // Shared buffer: the sweep runs at most once per press, never twice at the same time.
    private static readonly Collider[] hits = new Collider[256];

    public override float Apply(Player player)
    {
        Sweep(player);
        ShowAura(player, 0.6f); // a short flash: the sweep itself is instant
        return 0f;
    }

    /// <summary>The ring around the player that shows the magnet is on (MagnetAura on the player, if it has one).</summary>
    protected void ShowAura(Player player, float duration)
    {
        if (player.TryGetComponent(out MagnetAura aura)) aura.Show(duration, radius);
    }

    /// <summary>Collects every board inside the radius around the player right now.</summary>
    protected void Sweep(Player player)
    {
        int count = Physics.OverlapSphereNonAlloc(
            player.transform.position, radius, hits, boardLayers, QueryTriggerInteraction.Collide);
        if (count == hits.Length)
            Debug.LogWarning($"{name}: more than {hits.Length} colliders in the magnet radius — some boards may be missed.", this);

        int collected = 0;
        for (int i = 0; i < count; i++)
        {
            // TryCollect is false for a board already taken (its second collider, or still respawning).
            // Taken boards fly to the hands and join the stack when they get there (FlyingBoard).
            if (hits[i].TryGetComponent(out ICollectable board) && board.TryCollect())
            {
                FlyingBoard.Launch(hits[i], player, flySpeed, flyArc, collected * flyStagger);
                collected++;
            }
            hits[i] = null;
        }
    }
}

/// <summary>Which magnet GameManager hands the magnet button.</summary>
public enum MagnetKind { OneShot, Timed }
