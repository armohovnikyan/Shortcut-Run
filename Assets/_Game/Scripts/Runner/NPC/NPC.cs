using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class NPC : Runner, IKillAble
{
    [Space]
    [Header("Knockout")]
    [SerializeField] private float knockoutHeight = 4.5f;
    [SerializeField] private float knockoutDistance = 8f;
    [SerializeField] private float knockoutDuration = 2.8f;
    [Tooltip("Plays during the knockout flight. Should be a stopped, world-space child of the NPC.")]
    [SerializeField] private ParticleSystem knockoutTrail;
    [Header("Jump pads")]
    [Tooltip("A jump pad ahead within this many metres is used, if the jump (plus the boards in hand) lands on road further along the route.")]
    [SerializeField, Min(1f)] private float padSeekDistance = 12f;
    [Tooltip("This close to the pad the NPC leaves the NavMesh path and runs straight onto it.")]
    [SerializeField, Min(0.5f)] private float padRunUp = 3f;

    private const float PadScanInterval = 0.25f;
    private const float PadGiveUpAfter = 5f;

    private JumpPad[] _pads;
    private JumpPad _pad;            // pad the NPC is going for
    private JumpPad _padIgnored;     // tried and didn't jump — not again
    private Vector3 _padDirection;   // launch direction (flat)
    private int _padLandingIndex;    // checkpoint ahead of where the jump comes down
    private bool _padSteerToRoute;   // after the arc: turn to that checkpoint and bridge there (route bends)
    private bool _agentToPad;        // the agent's destination is the pad
    private bool _padRun;            // agent off, running straight onto the pad / flying
    private bool _padJumped;
    private float _padScanTimer, _padTimeLeft;

    private NavMeshAgent _agent;
    private WaypointNavigator _navigator;
    private int _agentTargetIndex = -1; // checkpoint the agent is currently walking to
    private bool _leftRoadInShortcut;   // the current shortcut has gone off the road (bridge or jump)
    private Vector3[] _checkpoints;
    private BoardCollector _collector;  // null = this level has no board collecting
    private NpcBoardCollectingSO _collectSettings;
    private CollectableBoard _agentDetour; // board the agent is currently walking to instead of a checkpoint
    private NavMeshPath _scratchPath; // created in Awake: Unity forbids NavMeshPath in field initializers

    public bool IsKnockedOut { get; private set; }
    /// <summary>Hit off the road by a boosted runner (BotKnocker). For effects; the run hears it as a fall (Fell).</summary>
    public event Action<NPC> KnockedOut;

    protected override void Awake()
    {
        base.Awake();
        _agent = GetComponent<NavMeshAgent>();
        _scratchPath = new NavMeshPath();
    }

    /// <summary>Called once by the spawner right after Instantiate (Level.BuildNpcCheckpoints) —
    /// NPC has no other way to know its route. The last checkpoint should lie past the finish line.
    /// Joins the route at the next checkpoint ahead of where it was spawned, not at the track start.</summary>
    public void SetPath(Vector3[] checkpoints)
    {
        _checkpoints = checkpoints;
        _navigator = new WaypointNavigator(checkpoints, WaypointNavigator.NextIndexFrom(checkpoints, transform.position));
        _agentTargetIndex = -1;
        _collector = null;
    }

    /// <summary>Turns on board collecting for this NPC (after SetPath). Not called = the NPC never detours for boards.</summary>
    public void SetBoardCollecting(NpcBoardCollectingSO settings, CollectableBoard[] boards)
    {
        if (settings == null || boards == null || boards.Length == 0 || _checkpoints == null) return;
        _collectSettings = settings;
        _collector = new BoardCollector(settings, boards, _checkpoints);
    }

    /// <summary>The level's jump pads (after they were placed for this run). Not called = the NPC ignores pads.</summary>
    public void SetJumpPads(JumpPad[] pads) => _pads = pads;

    protected override void OnBeginRace()
    {
        if (_navigator == null)
        {
            Debug.LogWarning($"{name}: no path — the spawner must call SetPath before the race starts.", this);
            return;
        }
        FollowRoute();
    }

    protected override void StopMoving()
    {
        _agent.enabled = false;
    }

    protected override void OnSpeedChanged()
    {
        _agent.speed = CurrentSpeed;
    }

    private void Update()
    {
        // Knocked out: the knockout arc owns the transform — don't let FollowRoute re-enable the agent.
        if (!IsRunning || _navigator == null || IsKnockedOut) return;

        // Priority collecting with a board in reach: no shortcut now (it would spend the boards it needs).
        bool holdShortcuts = _collector != null && _collector.SuppressShortcuts;
        float reach = holdShortcuts ? 0f : BridgeReach;
        _navigator.Tick(transform.position, reach);

        bool onRoute = _navigator.State == NavigationState.FollowingRoute && _agent.enabled && !_padRun;
        // Priority collecting: boards come before a pad, so the collector keeps looking even with a pad picked.
        bool priority = _collector != null && _collector.Priority;
        _collector?.Tick(transform.position, BoardCount, _navigator.CurrentIndex,
            onRoute && (_pad == null || priority), Time.deltaTime, IsReachable);

        if (onRoute && _collector != null && _collector.SuppressShortcuts) DropPad(false); // a board to fetch: walk to it, not to the pad
        else if (onRoute) SeekPad(reach);
        else if (!_padRun) DropPad(false); // an ordinary shortcut started first

        // Finishing is reported by the level's FinishLine, not here. Finished only means
        // "last checkpoint reached" — the agent just keeps walking to it.
        if (_padRun || _navigator.State == NavigationState.Shortcutting)
            Shortcut();
        else
            FollowRoute();
    }

    // Agent off = RunnerMotion owns the height (bridging, jumping) until the shortcut ends.
    private void Shortcut()
    {
        if (_agent.enabled)
        {
            _agent.enabled = false;
            _agentTargetIndex = -1;
            _agentDetour = null;
            _leftRoadInShortcut = false;
            ResumeMotion();
        }
        // Jump pad run: straight onto the pad, then keep the launch direction until back on road.
        Vector3 target = _navigator.CurrentCheckpoint;
        if (_padRun)
        {
            if (!_padJumped) target = PadCentre(_pad);
            else if (_padSteerToRoute && motion.State != MotionState.Jumping) target = _navigator.CurrentCheckpoint; // arc done: bridge back to the route
            else target = transform.position + _padDirection * 10f; // in the air: keep the launch direction
            target.y = transform.position.y;
        }
        MoveTowards(target, CurrentSpeed);
        transform.position = TickMotion(transform.position);

        if (_padRun && !_padJumped)
        {
            _padTimeLeft -= Time.deltaTime;
            if (motion.State == MotionState.Jumping)
            {
                _padJumped = true;
                _navigator.BeginShortcutTo(_padLandingIndex);
            }
            else if (SqrDistanceXZ(PadCentre(_pad)) < 0.04f || _padTimeLeft <= 0f)
            {
                DropPad(true); // stood on its centre and nothing happened — back to the route
                return;
            }
        }

        // Back on real road after the gap: hand over to the agent right here, at the road edge.
        // Waiting until the checkpoint (mid-road) is close would switch the agent on over the gap,
        // and its Warp would snap the NPC onto the NavMesh — a jump across the rest of the gap.
        bool onRoad = motion.State == MotionState.OnRoad && !motion.IsOnPlacedBoard;
        if (!onRoad) _leftRoadInShortcut = true;
        else if (_leftRoadInShortcut)
        {
            _navigator.EndShortcut();
            if (_padRun) DropPad(false);
        }
    }

    // ---------- Jump pads ----------

    // Looks for a pad worth taking, or times out the one it is walking to.
    private void SeekPad(float reach)
    {
        if (_pads == null || _pads.Length == 0) return;

        if (_pad != null)
        {
            _padTimeLeft -= Time.deltaTime;
            if (_padTimeLeft <= 0f) DropPad(true);
            return;
        }

        _padScanTimer -= Time.deltaTime;
        if (_padScanTimer > 0f) return;
        _padScanTimer = PadScanInterval;

        Vector3 position = transform.position;
        foreach (JumpPad pad in _pads)
        {
            if (pad == null || pad == _padIgnored || !pad.isActiveAndEnabled) continue;

            Vector3 centre = PadCentre(pad);
            Vector3 toPad = centre - position;
            if (Mathf.Abs(toPad.y) > 1.5f) continue; // another level of the track
            toPad.y = 0f;
            float distance = toPad.magnitude;
            if (distance > padSeekDistance || distance < 0.5f) continue;
            if (Vector3.Dot(toPad, transform.forward) <= 0f) continue; // behind

            // The pad lies along the road; which way is "forward" is the way the NPC comes at it.
            Vector3 direction = pad.transform.forward;
            direction.y = 0f;
            direction.Normalize();
            float along = Vector3.Dot(direction, toPad / distance);
            if (Mathf.Abs(along) < 0.5f) continue; // would cross it sideways
            if (along < 0f) direction = -direction;

            if (!TryFindPadLanding(centre, direction, pad.Duration, reach, out int landingIndex, out bool steer)) continue;
            if (landingIndex < _navigator.CurrentIndex) continue; // would throw it backwards
            if (!HasPath(centre, padSeekDistance * 2f)) continue;

            _pad = pad;
            _padDirection = direction;
            _padLandingIndex = landingIndex;
            _padSteerToRoute = steer;
            _padTimeLeft = PadGiveUpAfter;
            return;
        }
    }

    /// <summary>
    /// Where the jump comes back onto the route. Tried in this order:
    /// 1. Straight ahead: road under the end of the arc, or within the boards' bridge reach on the same line.
    ///    The NPC keeps the pad's direction (steerToRoute = false).
    /// 2. Sideways (the route bends after the pad): a route checkpoint within the boards' bridge reach of the
    ///    arc's end. The NPC turns to it after the arc and bridges there (steerToRoute = true).
    /// reach = 0 (no boards, or priority collecting) leaves only a landing that costs no boards.
    /// </summary>
    private bool TryFindPadLanding(Vector3 padCentre, Vector3 direction, float airTime, float reach,
                                   out int landingIndex, out bool steerToRoute)
    {
        float jump = CurrentSpeed * airTime;
        steerToRoute = false;

        for (float d = Mathf.Max(1f, jump - 1f); d <= jump + reach + 0.01f; d += 0.5f)
        {
            Vector3 point = padCentre + direction * d;
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 1f, NavMesh.AllAreas)) continue;

            Vector3 off = hit.position - point;
            if (off.x * off.x + off.z * off.z > 0.25f) continue; // road is beside the line, not under it
            landingIndex = WaypointNavigator.NextIndexFrom(_checkpoints, hit.position);
            return true;
        }

        landingIndex = -1;
        if (reach <= 0f) return false;

        // Sideways: the farthest checkpoint along the route the boards can bridge to from the arc's end.
        Vector3 arcEnd = padCentre + direction * jump;
        float reachSqr = reach * reach;
        for (int i = _navigator.CurrentIndex; i < _checkpoints.Length; i++)
        {
            Vector3 checkpoint = _checkpoints[i];
            if (Mathf.Abs(checkpoint.y - padCentre.y) > 1.5f) continue;      // another level of the track
            if (Vector3.Dot(checkpoint - padCentre, direction) <= 0f) continue; // behind the pad

            Vector3 toCheckpoint = checkpoint - arcEnd;
            toCheckpoint.y = 0f;
            if (toCheckpoint.sqrMagnitude <= reachSqr) landingIndex = i;
        }

        steerToRoute = landingIndex >= 0;
        return steerToRoute;
    }

    private void DropPad(bool ignoreIt)
    {
        if (_pad == null) return;
        if (ignoreIt) _padIgnored = _pad;
        _pad = null;
        _padRun = false;
        _padJumped = false;
        if (_agentToPad)
        {
            _agentToPad = false;
            _agentTargetIndex = -1; // the agent's destination was the pad: set the checkpoint again
        }
    }

    private static Vector3 PadCentre(JumpPad pad) => pad.GetComponent<Collider>().bounds.center;

    // The agent walks to the checkpoint just ahead — never straight to the finish, so it can't take
    // "the other way round" a loop. No NavMesh path to it = a gap between sections: cross it as a shortcut.
    private void FollowRoute()
    {
        if (!_agent.enabled)
        {
            _agent.enabled = true;
            _agent.Warp(transform.position);
        }
        if (!_agent.isOnNavMesh) return;

        // Jump pad: walk up to it, then run straight onto it with the agent off (Shortcut does the rest).
        if (_pad != null)
        {
            Vector3 padCentre = PadCentre(_pad);
            if (SqrDistanceXZ(padCentre) <= padRunUp * padRunUp)
            {
                _padRun = true;
                _padJumped = false;
                _padTimeLeft = PadGiveUpAfter;
                return;
            }
            if (!_agentToPad)
            {
                _agentToPad = true;
                _agentDetour = null;
                _agent.SetDestination(padCentre);
            }
            return;
        }

        // Board detour: walk to the board; when it's gone the checkpoint is set again below (back on the route).
        CollectableBoard detour = _collector?.Target;
        if (detour != null)
        {
            if (_agentDetour != detour)
            {
                _agentDetour = detour;
                _agent.SetDestination(detour.transform.position);
            }
            return;
        }
        if (_agentDetour != null)
        {
            _agentDetour = null;
            _agentTargetIndex = -1;
        }

        if (_agentTargetIndex != _navigator.CurrentIndex)
        {
            _agentTargetIndex = _navigator.CurrentIndex;
            _agent.SetDestination(_navigator.CurrentCheckpoint);
            return; // path is computed over the next frames
        }

        if (!_agent.pathPending && _agent.pathStatus != NavMeshPathStatus.PathComplete)
            _navigator.ForceShortcut();
    }

    // A walkable NavMesh path to the board that isn't much longer than the detour limit.
    private bool IsReachable(Vector3 point) => HasPath(point, _collectSettings.MaxDetour * 1.5f);

    private bool HasPath(Vector3 point, float maxLength)
    {
        if (!_agent.enabled || !_agent.isOnNavMesh) return false;
        if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) return false;
        if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, _scratchPath)
            || _scratchPath.status != NavMeshPathStatus.PathComplete) return false;

        float length = 0f;
        Vector3[] corners = _scratchPath.corners;
        for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        return length <= maxLength;
    }

    // ---------- IKillAble ----------

    public bool TryKnockOut(Vector3 launchDirection)
    {
        // Only mid-race: not during the countdown, not once finished, not while already falling or flying.
        if (HasFallen || !IsRunning) return false;

        IsKnockedOut = true;
        _agent.enabled = false;
        OnFell(); // out of the race — the run manager takes it out of the standings
        KnockedOut?.Invoke(this);
        if (knockoutTrail != null) knockoutTrail.Play();
        StartCoroutine(KnockoutRoutine(launchDirection));
        return true;
    }

    private IEnumerator KnockoutRoutine(Vector3 launchDirection)
    {
        launchDirection.y = 0f;
        launchDirection.Normalize();

        Vector3 startPos = transform.position;
        float elapsed = 0f;

        while (elapsed < knockoutDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / knockoutDuration);

            float height = 4f * knockoutHeight * t * (1f - t);
            Vector3 horizontal = launchDirection * knockoutDistance * t;

            transform.position = startPos + horizontal + Vector3.up * height;
            yield return null;
        }

        ReleaseTrail();
        gameObject.SetActive(false);
    }

    // Deactivating the NPC would cut the trail off mid-air: let it go, stop emitting and destroy itself once faded.
    // Kept under the NPC's parent so it still goes away with the level.
    private void ReleaseTrail()
    {
        if (knockoutTrail == null) return;

        knockoutTrail.transform.SetParent(transform.parent, true);
        ParticleSystem.MainModule main = knockoutTrail.main;
        main.stopAction = ParticleSystemStopAction.Destroy;
        knockoutTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        knockoutTrail = null;
    }
}