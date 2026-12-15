using UnityEngine;

namespace GhostTag.Gameplay
{
    /// <summary>Continuously rotating part (rotating platform, spinner arm). Angle is a function of network time.</summary>
    public class Rotator : MonoBehaviour, IRotatingPart, IMovingSurface, ITimePosed
    {
        public Transform Part;
        public Vector3 LocalAxis = Vector3.up;
        public float DegreesPerSecond = 90f;
        Quaternion _rest;

        public Vector3 WorldAngularVelocityDeg => Part.TransformDirection(LocalAxis) * DegreesPerSecond;
        public Vector3 Pivot => Part.position;
        public float YawRate => WorldAngularVelocityDeg.y;
        public Vector3 VelocityAt(Vector3 p) => Vector3.Cross(WorldAngularVelocityDeg * Mathf.Deg2Rad, p - Pivot);

        void Reset() => Part = transform;
        void Awake() { if (Part == null) Part = transform; _rest = Part.localRotation; }
        public void Pose(float time) => Part.localRotation = _rest * Quaternion.AngleAxis(DegreesPerSecond * time % 360f, LocalAxis);
    }
}
