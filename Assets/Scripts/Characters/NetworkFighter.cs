using Fusion;
using GhostTag.Gameplay;
using UnityEngine;

namespace GhostTag.Characters
{
    /// <summary>Per-tick player input sent to the host. Move is world-space (camera already applied).</summary>
    public struct KKInput : INetworkInput
    {
        public const int Dash = 0, Light = 1;
        public Vector2 Move;
        public NetworkButtons Buttons;
    }

    /// <summary>
    /// Fusion side of a character. The host simulates everyone (bots too); a player's own phone predicts its character.
    /// Shows the human or ghost look from the replicated role, the flashlight beam, and fires one-shot events
    /// (dash, stunned, captured) from replicated counters on every phone.
    /// </summary>
    [RequireComponent(typeof(Fighter))]
    public class NetworkFighter : NetworkBehaviour
    {
        [Networked] public FighterState State { get; set; }
        [Networked] public NetworkButtons PrevButtons { get; set; }
        [Networked] public NetworkString<_16> Name { get; set; }
        [Networked] public NetworkBool IsBot { get; set; }
        [Networked] public int Slot { get; set; }

        public Fighter Fighter { get; private set; }
        public BotBrain Bot { get; set; }
        /// <summary>Host-side scripted controller (tests, tutorials); overrides the bot when set.</summary>
        public IFighterInput ScriptedInput { get; set; }

        public Transform Visual;          // human model
        public Transform GhostVisual;     // ghost model
        public GameObject TeamRing;
        public Light Flashlight;          // spot light on the human's hand
        public GameObject Beam;           // visible light cone

        FighterState _seen;
        int _shownRole = -1;
        bool _shownLight;

        void Awake()
        {
            Fighter = GetComponent<Fighter>();
            Fighter.Net = this;
        }

        public override void Spawned()
        {
            Fighter.S = State;
            _seen = State;
            Fighter.DisplayName = Object.HasInputAuthority ? "You" : Name.ToString();
            if (HasStateAuthority && IsBot && Bot == null) MakeBot(Random.Range(0.4f, 0.85f));
            Fighter.SyncLayer();
            ShowRole(true);
            MatchManager.Register(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => MatchManager.Unregister(this);

        public void MakeBot(float skill)
        {
            IsBot = true;
            Bot = GetComponent<BotBrain>();
            if (Bot == null) Bot = gameObject.AddComponent<BotBrain>();
            Bot.Skill = skill;
        }

        public override void FixedUpdateNetwork()
        {
            var match = MatchManager.Instance;
            ArenaSync.PoseForTick(Runner);

            var s = State;
            FighterCommand cmd = default;
            if (GetInput(out KKInput input))
            {
                cmd.Move = Vector2.ClampMagnitude(input.Move, 1f);
                cmd.Dash = input.Buttons.WasPressed(PrevButtons, KKInput.Dash);
                cmd.Light = input.Buttons.IsSet(KKInput.Light);
                PrevButtons = input.Buttons;
            }
            else if (HasStateAuthority && (ScriptedInput != null || Bot != null))
            {
                Fighter.S = s;
                cmd = (ScriptedInput ?? Bot).Read(Fighter, Runner.DeltaTime);
            }

            if (match == null || !match.IsPlaying) { Fighter.S = s; Fighter.SyncLayer(); return; }

            Fighter.S = s;
            Fighter.Simulate(cmd, Runner.DeltaTime, HasStateAuthority);
            State = Fighter.S;
        }

        public override void Render()
        {
            var s = State;
            Fighter.S = s;
            string want = Object.HasInputAuthority ? "You" : Name.ToString();
            if (Fighter.DisplayName != want) Fighter.DisplayName = want;

            if (s.Dashes > _seen.Dashes) Fighter.RaiseDashed();
            if (s.Stuns > _seen.Stuns) Fighter.RaiseStunned();
            if (s.Converted > _seen.Converted) Fighter.RaiseCaptured();
            _seen.Dashes = Mathf.Max(_seen.Dashes, s.Dashes);
            _seen.Stuns = Mathf.Max(_seen.Stuns, s.Stuns);
            _seen.Converted = Mathf.Max(_seen.Converted, s.Converted);

            Fighter.SyncLayer();
            ShowRole(false);
            bool lit = s.LightOn && !s.Ghost;
            if (lit != _shownLight)
            {
                _shownLight = lit;
                if (Flashlight != null) Flashlight.enabled = lit;
                if (Beam != null) Beam.SetActive(lit);
                Fighter.RaiseLight();
            }
            // a weak battery makes the beam flicker
            if (lit && Flashlight != null) Flashlight.intensity = s.Battery < 0.25f && Random.value < 0.25f ? 0.6f : 3.2f;
        }

        void ShowRole(bool force)
        {
            int role = State.Ghost ? 1 : 0;
            if (!force && role == _shownRole) return;
            _shownRole = role;
            if (Visual != null) Visual.gameObject.SetActive(role == 0);
            if (GhostVisual != null) GhostVisual.gameObject.SetActive(role == 1);
            var anim = GetComponent<FighterAnimator>();
            if (anim != null) anim.UseVisual(role == 1 ? GhostVisual : Visual);
        }
    }
}
