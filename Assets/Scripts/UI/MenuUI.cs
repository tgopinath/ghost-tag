using Fusion;
using GhostTag.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GhostTag.UI
{
    /// <summary>Title screen built at runtime: Quick Play (online, up to 6 players + bots) and Play vs Bots (offline).</summary>
    public class MenuUI : MonoBehaviour
    {
        Text _status;
        GameObject _buttons;
        Font _font;
        bool _busy;

        static readonly Color Ink = new(0.13f, 0.12f, 0.2f);
        static readonly Color Gold = new(0.97f, 0.77f, 0.19f);

        void Start()
        {
            Application.targetFrameRate = 60;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("Menu", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;
            var root = (RectTransform)canvasGo.transform;

            var title = Label(root, "GHOST TAG", 150, new Vector2(0.5f, 0.74f), new Vector2(1700, 200));
            title.color = Gold;
            Label(root, "Hide from the ghosts — or catch every human", 50, new Vector2(0.5f, 0.6f), new Vector2(1600, 80));

            _buttons = new GameObject("Buttons", typeof(RectTransform));
            _buttons.transform.SetParent(root, false);
            var br = (RectTransform)_buttons.transform; br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
            Button(br, "QUICK PLAY", "online · up to 6 players", new Vector2(0.5f, 0.4f), Gold, () => Go(GameMode.AutoHostOrClient));
            Button(br, "PLAY VS BOTS", "offline", new Vector2(0.5f, 0.22f), new Color(0.25f, 0.66f, 0.96f), () => Go(GameMode.Single));

            _status = Label(root, NetSession.LastError ?? "", 44, new Vector2(0.5f, 0.08f), new Vector2(1600, 70));

            // sound on/off (remembered)
            var sound = new GameObject("Sound", typeof(RectTransform));
            var sr = (RectTransform)sound.transform; sr.SetParent(root, false);
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(1, 1); sr.anchoredPosition = new Vector2(-40, -40); sr.sizeDelta = new Vector2(300, 90);
            sound.AddComponent<Image>().color = new Color(1, 1, 1, 0.85f);
            var st = Label(sr, "", 40, new Vector2(0.5f, 0.5f), new Vector2(300, 90)); st.color = Ink; st.GetComponent<Outline>().enabled = false;
            void Refresh() => st.text = GhostTag.Audio.GameAudio.Muted ? "SOUND: OFF" : "SOUND: ON";
            Refresh();
            sound.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(() =>
            {
                GhostTag.Audio.GameAudio.Muted = !GhostTag.Audio.GameAudio.Muted;
                GhostTag.Audio.GameAudio.Click(); Refresh();
            });
        }

        async void Go(GameMode mode)
        {
            if (_busy) return;
            _busy = true;
            _buttons.SetActive(false);
            _status.text = mode == GameMode.Single ? "Loading…" : "Finding a match…";
            var r = await NetSession.Begin(mode);
            if (this == null) return; // scene changed: we're in the arena
            if (!r.Ok)
            {
                _status.text = NetSession.LastError;
                _buttons.SetActive(true);
                _busy = false;
            }
        }

        Text Label(Transform parent, string text, int size, Vector2 anchor, Vector2 box)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.sizeDelta = box;
            var t = go.AddComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.fontStyle = FontStyle.Bold; t.color = Color.white;
            t.text = text; t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = go.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(4, -4);
            return t;
        }

        void Button(Transform parent, string label, string sub, Vector2 anchor, Color c, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label, typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.sizeDelta = new Vector2(720, 150);
            go.AddComponent<Image>().color = c;
            var btn = go.AddComponent<UnityEngine.UI.Button>();
            btn.onClick.AddListener(GhostTag.Audio.GameAudio.Click);
            btn.onClick.AddListener(onClick);
            var t = Label(rt, label, 64, new Vector2(0.5f, 0.6f), new Vector2(720, 90)); t.color = Ink; t.GetComponent<Outline>().enabled = false;
            var s = Label(rt, sub, 32, new Vector2(0.5f, 0.22f), new Vector2(720, 50)); s.color = Ink; s.GetComponent<Outline>().enabled = false;
        }
    }
}
