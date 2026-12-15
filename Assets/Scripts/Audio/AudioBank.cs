using UnityEngine;

namespace GhostTag.Audio
{
    /// <summary>All game sounds in one asset (Resources/GT_AudioBank), so any scene can play them.</summary>
    [CreateAssetMenu(menuName = "Ghost Tag/Audio Bank")]
    public class AudioBank : ScriptableObject
    {
        public AudioClip Dash, GhostDash, Boo, Capture, Scream, LightOn, Stun, Thunder, Creak, Flicker, Wind;
        public AudioClip Count, Go, Victory, Defeat, Click;
        public AudioClip MenuMusic, BattleMusic;
        [Range(0, 1)] public float MusicVolume = 0.45f;
    }
}
