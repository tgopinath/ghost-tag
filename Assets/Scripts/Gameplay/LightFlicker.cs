using UnityEngine;

namespace GhostTag.Gameplay
{
    /// <summary>Spooky flickering lamp (local only, purely visual). Flickers harder while a ghost is nearby.</summary>
    [RequireComponent(typeof(Light))]
    public class LightFlicker : MonoBehaviour
    {
        public float BaseIntensity = 1.6f;
        public float Calm = 0.05f, Spooked = 0.7f;
        Light _l; float _seed, _off;

        void Awake() { _l = GetComponent<Light>(); _seed = Random.value * 100; BaseIntensity = _l.intensity; }

        void Update()
        {
            float spook = 0f;
            var m = MatchManager.Instance;
            if (m != null)
                foreach (var f in m.Fighters)
                    if (f != null && f.IsGhost && (f.transform.position - transform.position).sqrMagnitude < 36f) { spook = 1; break; }
            float amt = Mathf.Lerp(Calm, Spooked, spook);
            _off -= Time.deltaTime;
            if (_off <= 0 && Random.value < amt * Time.deltaTime * 6f) _off = Random.Range(0.05f, 0.25f);
            float n = Mathf.PerlinNoise(_seed, Time.time * 6f);
            _l.intensity = _off > 0 ? BaseIntensity * 0.1f : BaseIntensity * (1 - amt * 0.4f + n * amt * 0.4f);
        }
    }
}
