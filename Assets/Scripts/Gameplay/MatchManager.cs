using System;
using System.Collections.Generic;
using System.Linq;
using Fusion;
using GhostTag.Characters;
using UnityEngine;

namespace GhostTag.Gameplay
{
    /// <summary>
    /// Round flow, run by the host: (online) wait for players → countdown → climb away from the rising lava → last one standing (or everyone alive when the final stage ends) wins
    /// Ghost Tag → results → next round. Each human gets a fighter; bots fill the arena to six.
    /// Phase, timer and winner are networked; every phone keeps a local list of fighters for HUD/camera/VFX.
    /// Offline play runs the same code in Fusion Single mode.
    /// </summary>
    public class MatchManager : NetworkBehaviour, IPlayerJoined, IPlayerLeft
    {
        public static MatchManager Instance { get; private set; }

        public enum Phase { Waiting, Countdown, Playing, Results }

        public NetworkFighter PlayerPrefab;      // colour of the first human
        public NetworkFighter[] BotPrefabs;      // the other five colours
        public Transform[] SpawnPoints;          // humans start inside the manor
        public Transform[] GhostSpawnPoints;     // ghosts rise from the graveyard
        public int ArenaSize = 6;
        public float WaitSeconds = 8f;
        public float CountdownSeconds = 3f;
        public float ResultsSeconds = 6f;
        
        public Vector3 ArenaCentre;

        [Networked] public Phase State { get; set; }
        [Networked] public TickTimer Timer { get; set; }
        [Networked] public NetworkId WinnerId { get; set; }
        [Networked] public int Round { get; set; }
        [Networked] public int PlayingStartTick { get; set; }
        [Networked] public int RoundSeed { get; set; }
        [Networked] public int Survivors { get; set; }
        [Networked] public NetworkBool GhostsWon { get; set; }

        /// <summary>Round length: the lava's last stage plus a final showdown on the summit.</summary>
        public float RoundSeconds = 150f;
        /// <summary>Tests only: make this seat the starting ghost (-1 = random).</summary>
        public static int ForceGhostSlot = -1;

        /// <summary>Seconds since GO at a given network time (0 before the round starts).</summary>
        public float ElapsedAt(float time)
        {
            if (!IsReady || PlayingStartTick <= 0 || State is Phase.Waiting or Phase.Countdown) return 0f;
            return Mathf.Max(0f, time - PlayingStartTick * Runner.DeltaTime);
        }
        public float Elapsed => IsReady && Runner != null ? ElapsedAt(Runner.Tick * Runner.DeltaTime) : 0f;
        /// <summary>Several fighters survived to the end and share the win.</summary>
        public bool SharedWin => IsReady && State == Phase.Results;
        public float TimeLeft => Mathf.Max(0, RoundSeconds - Elapsed);
        public int HumansLeft => _fighters.Count(f => f != null && f.IsHuman);
        public int GhostCount => _fighters.Count(f => f != null && f.IsGhost);
        /// <summary>This phone's fighter is alive at the end of the round.</summary>
        public bool LocalWon => IsReady && State == Phase.Results && Player != null && (GhostsWon ? Player.IsGhost : Player.IsHuman);

        public bool IsReady => Object != null && Object.IsValid;
        public float CountdownLeft => IsReady ? (Timer.RemainingTime(Runner) ?? 0f) : 0f;
        public Fighter Player => _fighters.FirstOrDefault(f => f != null && f.IsLocalPlayer);
        public Fighter Winner { get; private set; }
        public int PlayerPlace { get; private set; }
        public bool IsPlaying => IsReady && State == Phase.Playing;
        public IReadOnlyList<Fighter> Fighters => _fighters;
        public int AliveCount => HumansLeft;
        public int HumanCount => Runner != null ? Runner.ActivePlayers.Count() : 1;
        public bool IsHost => Runner != null && Runner.IsServer;

        public event Action<Fighter> FighterSpawned;
        public event Action<Fighter> FighterEliminated;
        public event Action<Fighter> RoundWon;

        static readonly List<Fighter> _fighters = new();
        static readonly string[] BotNames = { "Bonk", "Wobble", "Biff", "Thud", "Pow", "Zippy", "Kaboom", "Squish" };
        Phase _lastPhase = (Phase)(-1);
        int _lastRound = -1;
        bool _restartRequested;

        void Awake()
        {
            Instance = this;
            
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _fighters.Clear();
        }

        // -------------------------------------------------------------- fighter registry (every peer)
        public static void Register(NetworkFighter nf)
        {
            if (!_fighters.Contains(nf.Fighter)) _fighters.Add(nf.Fighter);
            nf.Fighter.Captured += OnFighterEliminated;
            if (Instance != null) Instance.FighterSpawned?.Invoke(nf.Fighter);
        }

        public static void Unregister(NetworkFighter nf)
        {
            nf.Fighter.Captured -= OnFighterEliminated;
            _fighters.Remove(nf.Fighter);
        }

        static void OnFighterEliminated(Fighter f)
        {
            var m = Instance;
            if (m == null) return;
            if (f.IsLocalPlayer) m.PlayerPlace = m.HumansLeft + 1;
            if (m.IsHost && Debug.isDebugBuild) Debug.Log($"[GT] Caught: {f.Net.Name} at {m.Elapsed:0.0}s ({m.HumansLeft} humans left)");
            m.FighterEliminated?.Invoke(f);
        }

        // -------------------------------------------------------------- host
        public override void Spawned()
        {
            if (!HasStateAuthority) return;
            if (Runner.IsSinglePlayer) StartRound();
            else { State = Phase.Waiting; Timer = TickTimer.CreateFromSeconds(Runner, WaitSeconds); }
        }

        public void PlayerJoined(PlayerRef player)
        {
            if (!HasStateAuthority) return;
            Debug.Log($"[GT] Player joined: {player} (humans now {HumanCount})");
        }

        public void PlayerLeft(PlayerRef player)
        {
            if (!HasStateAuthority) return;
            Debug.Log($"[GT] Player left: {player}");
            // their fighter keeps playing as a bot until the round ends
            foreach (var f in _fighters)
                if (f != null && f.Net != null && f.Net.Object.InputAuthority == player)
                {
                    f.Net.Object.RemoveInputAuthority();
                    f.Net.MakeBot(0.5f);
                }
        }

        /// <summary>Host: start the next round now (Play again button).</summary>
        public void RequestRestart() { if (HasStateAuthority) _restartRequested = true; }

        void StartRound()
        {
            foreach (var f in _fighters.ToArray())
                if (f != null && f.Net != null) Runner.Despawn(f.Net.Object);

            var spawns = SpawnPoints.OrderBy(_ => UnityEngine.Random.value).ToList();
            var ghostSpawns = GhostSpawnPoints.OrderBy(_ => UnityEngine.Random.value).ToList();
            var prefabs = new[] { PlayerPrefab }.Concat(BotPrefabs).ToList();

            // who plays: humans first, bots fill up to ArenaSize; then pick the starting ghost(s) at random
            var seats = new List<(PlayerRef owner, string name, bool bot)>();
            foreach (var p in Runner.ActivePlayers.OrderBy(p => p.RawEncoded))
                if (seats.Count < ArenaSize) seats.Add((p, $"Player {seats.Count + 1}", false));
            int botIndex = 0;
            while (seats.Count < ArenaSize) seats.Add((PlayerRef.None, BotNames[botIndex++ % BotNames.Length], true));
            int ghosts = seats.Count >= 5 ? 2 : 1;   // a full room (players + bots) starts with two ghosts
            var ghostSeats = new HashSet<int>(Enumerable.Range(0, seats.Count).OrderBy(_ => UnityEngine.Random.value).Take(ghosts));
            if (ForceGhostSlot >= 0 && ForceGhostSlot < seats.Count) ghostSeats = new HashSet<int> { ForceGhostSlot, (ForceGhostSlot + 1) % seats.Count }.Take(ghosts).ToHashSet();
            int hs = 0, gs = 0;
            for (int slot = 0; slot < seats.Count; slot++)
            {
                bool ghost = ghostSeats.Contains(slot);
                var at = ghost ? ghostSpawns[gs++ % ghostSpawns.Count] : spawns[hs++ % spawns.Count];
                Spawn(prefabs[slot % prefabs.Count], at, seats[slot].owner, seats[slot].name, seats[slot].bot, slot, ghost);
            }

            WinnerId = default;
            Survivors = 0; GhostsWon = false;
            PlayingStartTick = 0;
            RoundSeed = UnityEngine.Random.Range(1, int.MaxValue);
            Round++;
            State = Phase.Countdown;
            Timer = TickTimer.CreateFromSeconds(Runner, CountdownSeconds);
            Debug.Log($"[GT] Round {Round}: {HumanCount} player(s) + {ArenaSize - Mathf.Min(HumanCount, ArenaSize)} bot(s)");
        }

        void Spawn(NetworkFighter prefab, Transform at, PlayerRef owner, string name, bool bot, int slot, bool ghost)
        {
            Vector3 face = ArenaCentre - at.position; face.y = 0;
            var rot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : at.rotation;
            PlayerRef? input = owner == PlayerRef.None ? null : owner;
            Runner.Spawn(prefab, at.position, rot, input, (r, o) =>
            {
                var nf = o.GetComponent<NetworkFighter>();
                nf.Name = name; nf.IsBot = bot; nf.Slot = slot;
                nf.State = new FighterState { Battery = 1f, Ghost = ghost };
            });
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            switch (State)
            {
                case Phase.Waiting:
                    if ((Timer.ExpiredOrNotRunning(Runner) && HumanCount >= GhostTag.Net.NetSession.RequiredHumans) || HumanCount >= ArenaSize) StartRound();
                    break;
                case Phase.Countdown:
                    if (Timer.Expired(Runner)) { State = Phase.Playing; PlayingStartTick = Runner.Tick; }
                    break;
                case Phase.Playing:
                    if (HumansLeft == 0 || Elapsed >= RoundSeconds)
                    {
                        var humans = _fighters.Where(f => f != null && f.IsHuman).ToList();
                        Survivors = humans.Count;
                        GhostsWon = humans.Count == 0;
                        var w = humans.Count == 1 ? humans[0] : null;   // last human standing
                        WinnerId = w != null ? w.Net.Object.Id : default;
                        State = Phase.Results;
                        Timer = TickTimer.CreateFromSeconds(Runner, ResultsSeconds);
                        Debug.Log($"[GT] Round {Round} over after {Elapsed:0} s: {(GhostsWon ? "ghosts caught everyone" : humans.Count + " human(s) survived")}");
                    }
                    break;
                case Phase.Results:
                    if (_restartRequested || (!Runner.IsSinglePlayer && Timer.Expired(Runner))) { _restartRequested = false; StartRound(); }
                    break;
            }
        }

        // -------------------------------------------------------------- every peer
        public override void Render()
        {
            if (Round != _lastRound) { _lastRound = Round; Winner = null; PlayerPlace = 0; }
            if (State == _lastPhase) return;
            _lastPhase = State;
            if (State != Phase.Results) return;
            Winner = null;
            if (WinnerId.IsValid && Runner.TryFindObject(WinnerId, out var wo)) Winner = wo.GetComponent<Fighter>();
            if (LocalWon) PlayerPlace = 1;
            foreach (var f in _fighters)
            {
                if (f == null) continue;
                var anim = f.GetComponentInChildren<FighterAnimator>();
                if (anim == null) continue;
                if (f.IsGhost == GhostsWon) anim.PlayVictory(); else anim.PlayDefeat();
            }
            RoundWon?.Invoke(Winner);
        }

        public Fighter NearestOpponent(Fighter self)
        {
            Fighter best = null; float bestD = float.MaxValue;
            foreach (var f in _fighters)
            {
                if (f == null || f == self || f.IsEliminated) continue;
                float d = (f.transform.position - self.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = f; }
            }
            return best;
        }
    }
}
