using UnityEngine;

// Timed magnet: the board magnet stays on for a while — every board that comes within the radius is collected.
// Same radius and board layers as the one-shot magnet; the cooldown starts after the duration.
[CreateAssetMenu(fileName = "TimedMagnet", menuName = "Scriptable Objects/Buffs/Timed Magnet")]
public class TimedMagnetSO : BoardMagnetSO
{
    // Own header: without it this shows up under the base class's "Flight to the hands" header and reads like
    // a flight setting. It is not: it's how long the magnet keeps pulling.
    [Header("Magnet time")]
    [Tooltip("Seconds the magnet stays on and keeps pulling planks in. Not the planks' flight — that's Fly Speed. " +
             "The cooldown starts after this.")]
    [SerializeField, Min(0f)] private float duration = 5f;

    public override float Apply(Player player)
    {
        Sweep(player);
        ShowAura(player, duration);
        return duration;
    }

    // A fallen player keeps nothing: no pulling boards while falling.
    public override void TickEffect(Player player, float deltaTime)
    {
        if (!player.HasFallen) Sweep(player);
    }
}
