using GhostTag.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace GhostTag.Characters
{
    /// <summary>
    /// Ghost Tag bot (host only), navigating the manor with the baked NavMesh.
    /// Ghost: hunts the nearest human (ghosts may use the secret passages), lunges when close.
    /// Human: wanders between hiding spots; when a ghost gets close it either turns and shines the flashlight
    /// (if the battery allows and the ghost is right there) or flees to the spot furthest from all ghosts, dashing if needed.
    /// Humans can't path through ghost-only passages (NavMesh area "GhostOnly").
    /// </summary>
    public class BotBrain : MonoBehaviour, IFighterInput
    {
        public const int GhostOnlyArea = 3;
        [Range(0, 1)] public float Skill = 0.6f;

        NavMeshPath _path;
        float _side;
        void Awake() { _path = new NavMeshPath(); _side = Random.value < 0.5f ? 55f : -55f; }
        Vector3[] _corners = new Vector3[32];
        int _cornerCount, _corner;
        float _replan, _think, _standTimer;
        Vector3 _goal;
        bool _hasGoal, _facingGhost;

        int AreaMask(Fighter self) => self.IsGhost ? NavMesh.AllAreas : NavMesh.AllAreas & ~(1 << GhostOnlyArea);

        public FighterCommand Read(Fighter self, float dt)
        {
            var cmd = new FighterCommand();
            var m = MatchManager.Instance;
            if (m == null || !m.IsPlaying || self.StunRemaining > 0) return cmd;
            Vector3 pos = self.transform.position;
            _replan -= dt; _think -= dt;

            if (self.IsGhost)
            {
                var prey = Nearest(self, wantGhost: false, out float d);
                if (prey == null) return cmd;
                if (_replan <= 0) { Plan(self, prey.transform.position); _replan = Mathf.Lerp(0.8f, 0.3f, Skill); }
                cmd.Move = Steer(pos);
                // close and in line of sight: go straight for them and lunge
                if (d < 4f && Walkable(self, pos, prey.transform.position))
                {
                    Vector3 to = prey.transform.position - pos; to.y = 0;
                    if (prey.S.LightOn && d > 2f) to = Quaternion.Euler(0, _side, 0) * to;   // circle round the beam
                    cmd.Move = new Vector2(to.x, to.z).normalized;
                    if (d < 3.6f && Random.value < Skill * 0.35f) cmd.Dash = true;
                }
                return cmd;
            }

            // ---- human
            var ghost = Nearest(self, wantGhost: true, out float gd);
            bool seen = ghost != null && gd < 10f && Clear(pos, ghost.transform.position);
            if (seen && gd < Mathf.Lerp(3.5f, 5.5f, Skill) && self.S.Battery > 0.35f && ghost.StunRemaining <= 0)
            {
                // stand and shine: face the ghost with the light on (a skilled bot backs away while doing it)
                Vector3 to = ghost.transform.position - pos; to.y = 0;
                Vector2 face = new Vector2(to.x, to.z).normalized;
                cmd.Move = face * 0.25f;            // a small step towards turns the character to face it
                cmd.Light = true;
                _facingGhost = true;
                if (gd < 1.8f && self.S.DashCooldown <= 0) { cmd.Move = -face; cmd.Dash = true; cmd.Light = false; }
                return cmd;
            }
            _facingGhost = false;
            if (ghost != null && (seen || gd < 6f))
            {
                if (_replan <= 0 || !_hasGoal) { _goal = FleePoint(self, ghost.transform.position); Plan(self, _goal); _replan = Mathf.Lerp(1.4f, 0.6f, Skill); }
                cmd.Move = Steer(pos);
                if (gd < 2.5f && Random.value < Skill * 0.3f) cmd.Dash = true;
                return cmd;
            }
            // nothing nearby: drift between hiding spots
            if (!_hasGoal || (pos - _goal).sqrMagnitude < 2f || _think <= 0)
            {
                _goal = RandomPoint(pos, 14f); Plan(self, _goal); _think = Random.Range(5f, 9f);
            }
            cmd.Move = Steer(pos) * 0.65f;
            return cmd;
        }

        void Plan(Fighter self, Vector3 target)
        {
            _hasGoal = true; _goal = target; _corner = 0; _cornerCount = 0;
            if (!NavMesh.SamplePosition(self.transform.position, out var a, 2f, AreaMask(self))) return;
            if (!NavMesh.SamplePosition(target, out var b, 3f, AreaMask(self))) return;
            if (NavMesh.CalculatePath(a.position, b.position, AreaMask(self), _path) && _path.status != NavMeshPathStatus.PathInvalid)
            {
                _cornerCount = _path.GetCornersNonAlloc(_corners);
                _corner = _cornerCount > 1 ? 1 : 0;
            }
        }

        // stuck detection: if we've been trying to move but haven't, sidestep briefly and re-plan
        Vector3 _lastPos; float _stuckTimer, _unstick; Vector2 _sidestep;

        Vector2 Steer(Vector3 pos)
        {
            _stuckTimer += Time.fixedDeltaTime;
            if (_stuckTimer > 1f)
            {
                if ((pos - _lastPos).sqrMagnitude < 0.09f && _cornerCount > 0)
                {
                    _unstick = 0.45f; _sidestep = Random.insideUnitCircle.normalized; _replan = 0; _corner = Mathf.Min(_corner + 1, _cornerCount);
                }
                _lastPos = pos; _stuckTimer = 0;
            }
            if (_unstick > 0) { _unstick -= Time.fixedDeltaTime; return _sidestep; }
            while (_corner < _cornerCount)
            {
                Vector3 c = _corners[_corner] - pos; c.y = 0;
                if (c.magnitude > 0.6f) return new Vector2(c.x, c.z).normalized;
                _corner++;
            }
            Vector3 g = _goal - pos; g.y = 0;
            return g.magnitude > 0.8f ? new Vector2(g.x, g.z).normalized : Vector2.zero;
        }

        Fighter Nearest(Fighter self, bool wantGhost, out float dist)
        {
            Fighter best = null; dist = float.MaxValue;
            foreach (var f in MatchManager.Instance.Fighters)
            {
                if (f == null || f == self || f.IsGhost != wantGhost) continue;
                float d = Vector3.Distance(f.transform.position, self.transform.position);
                if (Mathf.Abs(f.transform.position.y - self.transform.position.y) > 2f) d += 8f;   // other floor: further than it looks
                if (d < dist) { dist = d; best = f; }
            }
            return best;
        }

        Vector3 FleePoint(Fighter self, Vector3 ghost)
        {
            Vector3 pos = self.transform.position, best = pos; float bestScore = float.MinValue;
            for (int i = 0; i < 10; i++)
            {
                var p = RandomPoint(pos, 12f);
                float score = Vector3.Distance(p, ghost) * 1.5f - Vector3.Distance(p, pos) * 0.3f;
                if (Vector3.Dot((p - pos).normalized, (ghost - pos).normalized) > 0.3f) score -= 10f;   // don't run past it
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        Vector3 RandomPoint(Vector3 around, float radius)
        {
            for (int i = 0; i < 8; i++)
            {
                var r = Random.insideUnitCircle * radius;
                if (NavMesh.SamplePosition(around + new Vector3(r.x, 0, r.y), out var hit, 3f, NavMesh.AllAreas & ~(1 << GhostOnlyArea))) return hit.position;
            }
            return around;
        }

        /// <summary>Straight walkable line on the NavMesh at the same level (no shortcuts through walls or trenches).</summary>
        bool Walkable(Fighter self, Vector3 a, Vector3 b)
        {
            if (Mathf.Abs(a.y - b.y) > 0.6f) return false;
            if (!NavMesh.SamplePosition(a, out var ha, 1f, AreaMask(self)) || !NavMesh.SamplePosition(b, out var hb, 1f, AreaMask(self))) return false;
            return !NavMesh.Raycast(ha.position, hb.position, out _, AreaMask(self));
        }

        static bool Clear(Vector3 a, Vector3 b)
        {
            a.y += 1f; b.y += 1f;
            int mask = ~((1 << Fighter.HumanLayer) | (1 << Fighter.GhostLayer) | (1 << Fighter.GhostWallLayer));
            return !Physics.Linecast(a, b, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
