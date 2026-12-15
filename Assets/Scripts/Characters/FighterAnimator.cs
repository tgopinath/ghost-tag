using UnityEngine;

namespace GhostTag.Characters
{
    /// <summary>
    /// Drives the active model's Animator (Speed, Punch = ghost lunge, Scared, Victory, Defeat) and adds procedural motion:
    /// ghosts float and bob with a wobble, humans lean into runs; a stunned ghost spins dizzily.
    /// </summary>
    public class FighterAnimator : MonoBehaviour
    {
        public Fighter Fighter;
        public Animator Animator;
        public Transform VisualRoot;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int GroundedId = Animator.StringToHash("Grounded");
        static readonly int PunchId = Animator.StringToHash("Punch");
        static readonly int ScaredId = Animator.StringToHash("Scared");
        static readonly int VictoryId = Animator.StringToHash("Victory");
        static readonly int DefeatId = Animator.StringToHash("Defeat");

        Vector3 _baseScale = Vector3.one, _basePos;
        float _lunge, _phase;

        void Awake()
        {
            if (Fighter == null) Fighter = GetComponentInParent<Fighter>();
            Fighter.Dashed += f => { if (f.IsGhost) { Trigger(PunchId); _lunge = 1f; } };
            Fighter.Captured += _ => Trigger(ScaredId);
            _phase = Random.value * 10f;
        }

        public void UseVisual(Transform root)
        {
            if (root == null) return;
            if (VisualRoot != null && VisualRoot != root) { VisualRoot.localScale = _baseScale; VisualRoot.localPosition = _basePos; VisualRoot.localRotation = Quaternion.identity; }
            VisualRoot = root;
            _baseScale = root.localScale; _basePos = root.localPosition;
            Animator = root.GetComponentInChildren<Animator>(true);
        }

        public void PlayScared() => Trigger(ScaredId);
        public void PlayVictory() => Trigger(VictoryId);
        public void PlayDefeat() => Trigger(DefeatId);

        void Trigger(int id)
        {
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null && Has(id)) Animator.SetTrigger(id);
        }

        bool Has(int id)
        {
            foreach (var p in Animator.parameters) if (p.nameHash == id) return true;
            return false;
        }

        void LateUpdate()
        {
            if (Animator != null && Animator.isActiveAndEnabled && Animator.runtimeAnimatorController != null)
            {
                if (Has(SpeedId)) Animator.SetFloat(SpeedId, Fighter.PlanarSpeed / Mathf.Max(0.01f, Fighter.MoveSpeed));
                if (Has(GroundedId)) Animator.SetBool(GroundedId, true);
            }
            if (VisualRoot == null) return;
            _lunge = Mathf.MoveTowards(_lunge, 0, Time.deltaTime * 3f);
            float t = Time.time + _phase;
            if (Fighter.IsGhost)
            {
                float bob = 0.35f + Mathf.Sin(t * 2.6f) * 0.15f;
                float spin = Fighter.StunRemaining > 0 ? t * 540f : 0f;
                VisualRoot.localPosition = _basePos + new Vector3(0, bob, _lunge * 0.4f);
                VisualRoot.localRotation = Quaternion.Euler(Mathf.Clamp01(Fighter.PlanarSpeed / Fighter.MoveSpeed) * 14f + _lunge * 18f, spin, Mathf.Sin(t * 3.1f) * 6f);
                float sq = 1 + Mathf.Sin(t * 5.2f) * 0.04f;
                VisualRoot.localScale = new Vector3(_baseScale.x * sq, _baseScale.y / sq, _baseScale.z * sq);
            }
            else
            {
                VisualRoot.localPosition = _basePos;
                VisualRoot.localRotation = Quaternion.Euler(Mathf.Clamp01(Fighter.PlanarSpeed / Fighter.MoveSpeed) * 8f - (Fighter.StunRemaining > 0 ? 12f : 0f), 0, 0);
                VisualRoot.localScale = _baseScale;
            }
        }
    }
}
