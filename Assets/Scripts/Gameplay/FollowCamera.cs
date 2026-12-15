using UnityEngine;

namespace GhostTag.Gameplay
{
    /// <summary>
    /// High three-quarter camera over the manor (walls are cut-away height, so rooms read like a dollhouse).
    /// Follows your character; after the round it frames the winners. No camera stick needed.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public Vector3 Offset = new(0, 15f, -9.5f);
        public float Smooth = 6f;
        public Transform OverrideTarget;
        public Vector3 ArenaCentre;

        void LateUpdate()
        {
            var m = MatchManager.Instance;
            Transform target = OverrideTarget;
            if (target == null && m != null)
            {
                if (m.Player != null) target = m.Player.transform;
                else foreach (var f in m.Fighters) if (f != null) { target = f.transform; break; }
            }
            Vector3 focus = target != null ? target.position : ArenaCentre;
            bool results = m != null && m.IsReady && m.State == MatchManager.Phase.Results;
            Vector3 want = focus + Offset * (results ? 0.7f : 1f);
            float k = 1 - Mathf.Exp(-Smooth * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, want, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(focus + Vector3.up * 0.8f - transform.position), k);
        }

        public void SnapTo(Vector3 focus)
        {
            transform.position = focus + Offset;
            transform.rotation = Quaternion.LookRotation(focus + Vector3.up * 0.8f - transform.position);
        }
    }
}
