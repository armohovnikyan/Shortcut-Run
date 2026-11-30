using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Idle = nothing prepared. Ready = the menu: level + runners in place, waiting for Play.
public enum RunState { Idle, Ready, Countdown, Racing, Bonus, Ended }

/// <summary>What the run produced. RewardCalculator turns it into coins.</summary>
public struct RunResult
{
    public bool Finished;   // false = the player fell during the race: game over, no reward
    public int Place;       // 1 = first
    public int Multiplier;  // 1 = finish platform; raised by the bonus round (1st place only)
    public int Boards;      // boards in hand when the finish flow started (0 after a bonus fall)
}

/// <summary>
/// Runs ONE race on a level it's given (by GameManager): Prepare = runners spawned and idle (the menu),
/// StartRun = PLAY pressed → countdown → race → (bonus) → ended.
/// Knows nothing about UI, camera, coins or level loading — it only raises events; those systems listen.
/// </summary>
public class RunManager : MonoBehaviour
{
    [SerializeField] private Player playerPrefab;
    [Tooltip("Models dealt to the NPCs, a different one each until they run out. Empty = NPCs keep their prefab model.")]
    [SerializeField] private GameObject[] npcSkins;
    [SerializeField, Min(0)] private int countdownSeconds = 3;
    [Tooltip("How often race places are recalculated, in seconds.")]
    [SerializeField, Min(0.02f)] private float standingsInterval = 0.2f;
    [Tooltip("Bonus only: seconds the player keeps falling before being dragged back to the last platform.")]
    [SerializeField, Min(0f)] private float bonusFallDelay = 0.6f;

    [Tooltip("NPC board collecting: start level and board numbers. Empty = NPCs never collect on purpose.")]
    [SerializeField] private NpcBoardCollectingSO npcBoardCollecting;

    [Tooltip("Print countdown, places, finishes and the result to the Console (no UI needed to test).")]
    [SerializeField] private bool logEvents = true;

    private Level level;
    private RunnerSpawner spawner;
    private RaceStandings standings;
    private Countdown countdown;
    private BonusRound bonus;
    private float standingsTimer;
    private int lastPlayerPlace;
    private Runner leader;

    public RunState State { get; private set; }
    public Player Player => spawner?.Player;
    /// <summary>Every runner of this run, the player included. Empty before Prepare.</summary>
    public IReadOnlyList<Runner> Runners => spawner != null ? spawner.Runners : (IReadOnlyList<Runner>)Array.Empty<Runner>();
    /// <summary>Current countdown, for UI that wants smooth progress (Remaining / Progress01).</summary>
    public Countdown Countdown => countdown;

    public event Action<Player> PlayerSpawned;
    public event Action<int> CountdownTick;           // 3, 2, 1
    public event Action RaceStarted;                  // "GO!"
    public event Action<int> PlayerPlaceChanged;      // live place during the race
    public event Action<Runner> LeaderChanged;        // 1st place right now (the crown); null = no race
    public event Action<Runner, int> RunnerFinished;  // runner, finishing place
    public event Action BonusStarted;                 // player came 1st: platforms are rising
    public event Action<int> MultiplierReached;       // 2 … 15
    public event Action<Transform> PlayerFinishStarted; // finish flow begins; the platform's view point (camera anchor)
    public event Action<RunResult> RunEnded;          // player reached its stand point, or fell in the race

    private void OnDestroy() => Unsubscribe();

    // ---------- Public API (called by GameManager) ----------

    /// <summary>The menu: spawns the runners on the level, idle, and waits for StartRun().</summary>
    /// <param name="levelNumber">1 = first level. NPC board collecting starts at the SO's start level.</param>
    public void Prepare(Level newLevel, int levelNumber = 1)
    {
        Cleanup();
        level = newLevel;
        level.PlaceJumpPads(); // before the spawn, so nothing starts on a pad that is about to move

        bool collects = npcBoardCollecting != null && levelNumber >= npcBoardCollecting.StartLevel;
        spawner = new RunnerSpawner(level, playerPrefab, npcSkins, collects ? npcBoardCollecting : null);
        Player player = spawner.SpawnAll();
        if (player == null) return;

        if (level.BonusPlatforms != null) level.BonusPlatforms.HideAll(); // also puts them back down on a replay of the same level instance
        standings = new RaceStandings(level, spawner.Runners);
        if (level.FinishLine != null) level.FinishLine.RunnerCrossed += OnRunnerCrossed;
        else Debug.LogError($"{level.name}: Level has no Finish Line — nobody can finish.", level);
        foreach (Runner runner in spawner.Runners) runner.Fell += OnRunnerFell;

        State = RunState.Ready;
        lastPlayerPlace = 0;
        PlayerSpawned?.Invoke(player);
        Log($"prepared {level.name}: {spawner.Runners.Count} runners");
    }

    /// <summary>PLAY pressed: countdown, then the race.</summary>
    public void StartRun()
    {
        if (State != RunState.Ready || Player == null) return;

        State = RunState.Countdown;
        countdown = new Countdown(countdownSeconds);
        countdown.Ticked += seconds => { Log(seconds.ToString()); CountdownTick?.Invoke(seconds); };
        countdown.Finished += BeginRace;
        countdown.Start();
    }

    /// <summary>Removes this run's runners. The level itself belongs to LevelLoader.</summary>
    public void Cleanup()
    {
        StopAllCoroutines(); // a pending bonus drag-back must not act on destroyed runners
        Unsubscribe();
        spawner?.DestroyAll();
        spawner = null;
        standings = null;
        SetLeader(null);
        countdown = null;
        bonus = null;
        level = null;
        State = RunState.Idle;
    }

    // ---------- Flow ----------

    private void Update()
    {
        if (State == RunState.Countdown) countdown.Tick(Time.deltaTime);
        else if (State == RunState.Racing) UpdateStandings(false);
        else if (State == RunState.Bonus && bonus.Tick(Player))
            FinishPlayer(1, bonus.Multiplier, Player.BoardCount, bonus.StandPoint, false);
    }

    private void BeginRace()
    {
        State = RunState.Racing;
        foreach (Runner runner in spawner.Runners) runner.BeginRace();
        Log("GO!");
        RaceStarted?.Invoke();
        UpdateStandings(true);
    }

    private void UpdateStandings(bool now)
    {
        standingsTimer -= Time.deltaTime;
        if (!now && standingsTimer > 0f) return;
        standingsTimer = standingsInterval;

        standings.Refresh();
        ReportLeader();
        int place = standings.GetPlace(Player);
        if (place == lastPlayerPlace) return;
        lastPlayerPlace = place;
        Log($"player place: {place}");
        PlayerPlaceChanged?.Invoke(place);
    }

    // Whoever is first right now. Finished runners stay ahead of racing ones, so the winner keeps it.
    private void ReportLeader() => SetLeader(standings.Order.Count > 0 ? standings.Order[0] : null);

    private void SetLeader(Runner first)
    {
        if (first == leader) return;
        leader = first;
        LeaderChanged?.Invoke(first);
    }

    private void OnRunnerCrossed(Runner runner)
    {
        // NPCs finish like the player at any point after GO — also after the player's own run has ended
        // (finished, in the bonus, or fell): they still drop their boards and walk to their place.
        // The player can only finish while racing.
        bool raceStarted = State == RunState.Racing || State == RunState.Bonus || State == RunState.Ended;
        if (!raceStarted || (runner == Player && State != RunState.Racing)) return;

        int place = standings.MarkFinished(runner);
        ReportLeader();
        Log($"{runner.name} finished #{place}");
        RunnerFinished?.Invoke(runner, place);

        if (runner == Player) OnPlayerFinished(place);
        else runner.FinishAt(StandPointFor(place), place);
    }

    private void OnPlayerFinished(int place)
    {
        // 1st place keeps running into the bonus round (finish = x1). Everyone else finishes here.
        if (place == 1 && level.BonusPlatforms != null)
            StartBonus();
        else
            FinishPlayer(place, 1, Player.BoardCount, StandPointFor(place), false);
    }

    private void StartBonus()
    {
        State = RunState.Bonus;
        level.BonusPlatforms.RiseAll();

        bonus = new BonusRound(StandPointFor(1), level.BonusPlatforms.LastMultiplier);
        bonus.MultiplierReached += multiplier =>
        {
            Log($"reached x{multiplier}");
            MultiplierReached?.Invoke(multiplier);
        };
        bonus.PlatformReached += platform => platform.PlayReached();

        Log("1st place — bonus round");
        BonusStarted?.Invoke();
    }

    // The finish flow. RunEnded (reward UI) fires once the player stands on its point and the finish animation starts.
    private void FinishPlayer(int place, int multiplier, int boards, Transform standPoint, bool dragged)
    {
        State = RunState.Ended;
        var result = new RunResult { Finished = true, Place = place, Multiplier = multiplier, Boards = boards };
        PlayerFinishStarted?.Invoke(ViewPointFor(standPoint));

        if (dragged) Player.DragTo(standPoint, place, () => EndRun(result));
        else Player.FinishAt(standPoint, place, () => EndRun(result));
    }

    private void OnRunnerFell(Runner runner)
    {
        standings.MarkOut(runner);
        if (runner != Player) return;

        if (State == RunState.Racing)
        {
            // Race fall: game over, no reward.
            State = RunState.Ended;
            EndRun(new RunResult { Finished = false, Place = standings.GetPlace(runner) });
        }
        else if (State == RunState.Bonus)
        {
            // Bonus fall: back to the last reached platform, no board bonus.
            State = RunState.Ended;
            StartCoroutine(DragBackAfterFall());
        }
    }

    private IEnumerator DragBackAfterFall()
    {
        Log($"fell in the bonus — back to x{bonus.Multiplier}");
        yield return new WaitForSeconds(bonusFallDelay);
        FinishPlayer(1, bonus.Multiplier, 0, bonus.StandPoint, true);
    }

    private void EndRun(RunResult result)
    {
        Log(result.Finished
            ? $"RUN ENDED: place {result.Place}, x{result.Multiplier}, boards {result.Boards}"
            : "RUN ENDED: player fell - game over");
        RunEnded?.Invoke(result);
    }

    private void Log(string message)
    {
        if (logEvents) Debug.Log($"[Run] {message}", this);
    }

    // More finishers than stand points: the extras share the last one.
    private Transform StandPointFor(int place)
    {
        Transform[] points = level.StandPoints;
        if (points == null || points.Length == 0) return level.FinishLine.transform;
        return points[Mathf.Clamp(place - 1, 0, points.Length - 1)];
    }

    // The finish platform has a stand point per place but one view of its own, so the camera frames the
    // platform, not the player's spot on it. A bonus platform has its own. Null = the camera just stops.
    private Transform ViewPointFor(Transform standPoint)
    {
        MultiplierPlatform platform = standPoint.GetComponentInParent<MultiplierPlatform>();
        if (platform != null) return platform.ViewPoint;

        Transform[] points = level.StandPoints;
        bool onFinishPlatform = points == null || points.Length == 0 || Array.IndexOf(points, standPoint) >= 0;
        return onFinishPlatform ? level.FinishViewPoint : null;
    }

    private void Unsubscribe()
    {
        if (level != null && level.FinishLine != null) level.FinishLine.RunnerCrossed -= OnRunnerCrossed;
        if (spawner == null) return;
        foreach (Runner runner in spawner.Runners)
            if (runner != null) runner.Fell -= OnRunnerFell;
    }
}
