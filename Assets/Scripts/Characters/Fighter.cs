using System;
using Fusion;
using UnityEngine;

namespace GhostTag.Characters
{
    /// <summary>What a controller (player or bot) wants this tick.</summary>
    public struct FighterCommand
    {
        public Vector2 Move;   // world-space (x = right, y = forward), camera already applied
        public bool Dash;      // pressed this tick
        public bool Light;     // held (humans: flashlight on)
    }

    public interface IFighterInput
    {
        FighterCommand Read(Fighter self, float dt);
    }

    /// <summary>
    /// Everything that changes while a player plays, networked as one struct (host is the authority; the local player's
    /// own character is predicted). Counters drive animation/VFX/sound on every phone.
    /// </summary>
    public struct FighterState : INetworkStruct
    {
        public Vector3 MoveVel, KnockVel;
        public float VerticalVel, Stun, DashTimer, DashCooldown, Battery, Exposure, GroundedGrace;
        public NetworkBool Grounded, Ghost, LightOn;
        public int Dashes, Converted, Stuns, Captures;
    }

    /// <summary>
    /// One Ghost Tag character. Humans run, dash and shine a flashlight (battery-limited) that stuns ghosts.
    /// Ghosts float a bit faster, lunge, glide through secret passages (separate physics layer) and capture humans by touch;
    /// a captured human turns into a ghost. Driven once per network tick by <see cref="NetworkFighter"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Fighter : MonoBehaviour
    {
        public const int HumanLayer = 8, GhostLayer = 9, GhostWallLayer = 10;

        [Header("Movement")]
        public float HumanSpeed = 5.2f;
        public float GhostSpeed = 6.4f;
        public float Acceleration = 40f;
        public float Gravity = -26f;
        public float TurnSpeed = 720f;
        public float DashSpeed = 11f;
        public float HumanDash = 0.22f, GhostDash = 0.35f;
        public float HumanDashCooldown = 4f, GhostDashCooldown = 1.8f;

        [Header("Flashlight")]
        public float LightRange = 7.5f;
        public float LightHalfAngle = 26f;
        public float BatterySeconds = 3f;        // full battery lasts this long
        public float RechargeSeconds = 7f;       // empty to full while off
        public float ExposureToStun = 1.0f;      // seconds of light to stun a ghost
        public float StunSeconds = 1.7f;

        [Header("Capture")]
        public float CaptureRange = 1.15f;

        public string DisplayName = "Player";
        public Color TeamColour = Color.white;

        public FighterState S;
        public NetworkFighter Net { get; internal set; }

        public bool IsGhost => S.Ghost;
        public bool IsHuman => !S.Ghost;
        public bool IsEliminated => false;   // nobody leaves the round in Ghost Tag; humans become ghosts
        public bool IsGrounded => S.Grounded || S.GroundedGrace > 0f;
        public float MoveSpeed => S.Ghost ? GhostSpeed : HumanSpeed;
        public float PlanarSpeed => new Vector2(S.MoveVel.x, S.MoveVel.z).magnitude;
        public float StunRemaining => S.Stun;
        public bool IsLocalPlayer => Net != null && Net.Object != null && Net.Object.HasInputAuthority;

        // Fired on every phone from replicated state (see NetworkFighter.Render)
        public event Action<Fighter> Dashed, Stunned, Captured, LightToggled;
        public event Action<Fighter, Vector3> Knocked;
        public static event Action<Fighter> AnyCaptured;

        CharacterController _cc;
        static readonly Collider[] Hits = new Collider[16];

        void Awake() => _cc = GetComponent<CharacterController>();

        void ApplyLayer()
        {
            int layer = S.Ghost ? GhostLayer : HumanLayer;
            if (gameObject.layer != layer) gameObject.layer = layer;
        }

        public void Simulate(FighterCommand cmd, float dt, bool authority)
        {
            ApplyLayer();
            S.Stun = Mathf.Max(0, S.Stun - dt);
            S.DashCooldown = Mathf.Max(0, S.DashCooldown - dt);
            S.DashTimer = Mathf.Max(0, S.DashTimer - dt);
            S.GroundedGrace = S.Grounded ? 0.1f : Mathf.Max(0, S.GroundedGrace - dt);
            bool stunned = S.Stun > 0;

            // movement
            Vector3 wish = new Vector3(cmd.Move.x, 0, cmd.Move.y);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            if (stunned) wish = Vector3.zero;
            S.MoveVel = Vector3.MoveTowards(S.MoveVel, wish * MoveSpeed, Acceleration * dt);
            if (wish.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish, Vector3.up), TurnSpeed * dt);

            if (cmd.Dash && S.DashCooldown <= 0 && !stunned)
            {
                S.DashTimer = S.Ghost ? GhostDash : HumanDash;
                S.DashCooldown = S.Ghost ? GhostDashCooldown : HumanDashCooldown;
                S.Dashes++;
            }
            Vector3 dash = S.DashTimer > 0 ? transform.forward * DashSpeed : Vector3.zero;

            // flashlight (humans)
            bool wantLight = !S.Ghost && cmd.Light && !stunned;
            if (wantLight && S.Battery > 0.02f) { S.LightOn = true; S.Battery = Mathf.Max(0, S.Battery - dt / BatterySeconds); }
            else { S.LightOn = false; S.Battery = Mathf.Min(1, S.Battery + dt / RechargeSeconds); }
            if (S.Ghost) S.Exposure = Mathf.Max(0, S.Exposure - dt * 0.6f);

            // gravity (stairs, ramps, the tunnel)
            if (IsGrounded && S.VerticalVel < 0) S.VerticalVel = -2f;
            S.VerticalVel += Gravity * dt;
            S.KnockVel = Vector3.MoveTowards(S.KnockVel, Vector3.zero, (4f * S.KnockVel.magnitude + 1f) * dt);

            _cc.Move((S.MoveVel + dash + S.KnockVel + Vector3.up * S.VerticalVel) * dt);
            S.Grounded = _cc.isGrounded;

            if (authority)
            {
                if (S.Ghost && !stunned) TryCapture();
                if (S.LightOn) ShineOnGhosts(dt);
            }
        }

        /// <summary>Host: a ghost touching a human captures them.</summary>
        void TryCapture()
        {
            int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.9f, CaptureRange, Hits, 1 << HumanLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var other = Hits[i].GetComponentInParent<Fighter>();
                if (other == null || other == this || other.IsGhost) continue;
                other.Convert();
                Edit((ref FighterState s) => s.Captures++);
            }
        }

        /// <summary>Host: the flashlight cone builds up exposure on ghosts in view; enough exposure stuns and pushes them back.</summary>
        void ShineOnGhosts(float dt)
        {
            Vector3 eye = transform.position + Vector3.up * 1.0f;
            int n = Physics.OverlapSphereNonAlloc(eye, LightRange, Hits, 1 << GhostLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var g = Hits[i].GetComponentInParent<Fighter>();
                if (g == null || !g.IsGhost || g.StunRemaining > 0) continue;
                Vector3 to = g.transform.position + Vector3.up * 0.9f - eye;
                if (Vector3.Angle(transform.forward, new Vector3(to.x, 0, to.z)) > LightHalfAngle) continue;
                if (Physics.Raycast(eye, to.normalized, out var hit, to.magnitude, ~((1 << HumanLayer) | (1 << GhostLayer) | (1 << GhostWallLayer)), QueryTriggerInteraction.Ignore)) continue; // wall in the way
                Vector3 away = new Vector3(to.x, 0, to.z).normalized;
                g.AddExposure(dt * (1.6f - to.magnitude / LightRange), away);
            }
        }

        public void AddExposure(float amount, Vector3 away)
        {
            float need = ExposureToStun, stun = StunSeconds;
            Edit((ref FighterState s) =>
            {
                s.Exposure += amount;
                if (s.Exposure >= need)
                {
                    s.Exposure = 0; s.Stun = stun; s.Stuns++;
                    s.KnockVel = away * 7f; s.DashTimer = 0;
                }
            });
        }

        /// <summary>Host: this human was caught — they become a ghost (brief pause while they transform).</summary>
        public void Convert()
        {
            Edit((ref FighterState s) =>
            {
                if (s.Ghost) return;
                s.Ghost = true; s.LightOn = false; s.Stun = 1.2f; s.Converted++; s.DashCooldown = 1.5f; s.Exposure = 0;
            });
            ApplyLayer();
        }

        public void ApplyKnockback(Vector3 impulse, float stun = -1f) =>
            Edit((ref FighterState s) => { s.KnockVel += new Vector3(impulse.x, 0, impulse.z); if (stun > 0) s.Stun = Mathf.Max(s.Stun, stun); });

        delegate void StateEdit(ref FighterState s);

        // Writes straight through to the networked state, so a change made after this character already ticked isn't lost.
        void Edit(StateEdit edit)
        {
            bool net = Net != null && Net.Object != null && Net.Object.IsValid;
            if (net) S = Net.State;
            edit(ref S);
            if (net) Net.State = S;
        }

        // ---- replicated events (called by NetworkFighter.Render on every peer)
        internal void RaiseDashed() => Dashed?.Invoke(this);
        internal void RaiseStunned() { Stunned?.Invoke(this); Knocked?.Invoke(this, S.KnockVel); }
        internal void RaiseCaptured() { Captured?.Invoke(this); AnyCaptured?.Invoke(this); }
        internal void RaiseLight() => LightToggled?.Invoke(this);
        internal void SyncLayer() => ApplyLayer();
    }
}
