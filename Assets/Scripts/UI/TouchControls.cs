using GhostTag.Characters;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GhostTag.UI
{
    /// <summary>Floating left-thumb joystick. Writes to PlayerInputSource.TouchMove.</summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform Base;
        public RectTransform Knob;
        public float Radius = 90f;
        Vector2 _origin;

        public void OnPointerDown(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out _origin);
            Base.anchoredPosition = _origin; Base.gameObject.SetActive(true);
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var p);
            Vector2 d = Vector2.ClampMagnitude(p - _origin, Radius);
            Knob.anchoredPosition = d;
            PlayerInputSource.TouchMove = d / Radius;
        }

        public void OnPointerUp(PointerEventData e)
        {
            PlayerInputSource.TouchMove = Vector2.zero;
            Knob.anchoredPosition = Vector2.zero;
            Base.gameObject.SetActive(false);
        }
    }

    /// <summary>Round on-screen button (Jump / Punch).</summary>
    public class ActionButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool IsJump;
        Vector3 _scale;
        void Awake() => _scale = transform.localScale;
        public void OnPointerDown(PointerEventData e)
        {
            if (IsJump) PlayerInputSource.TouchJump = true; else PlayerInputSource.TouchPunch = true;
            transform.localScale = _scale * 0.9f;
        }
        public void OnPointerUp(PointerEventData e) { if (!IsJump) PlayerInputSource.TouchPunch = false; transform.localScale = _scale; }
    }
}
