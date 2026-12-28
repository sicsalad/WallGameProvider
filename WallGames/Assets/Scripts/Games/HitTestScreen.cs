using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WallGames.Core;
using WallGames.Core.Input;

namespace WallGames.Games
{
    /// <summary>Full-screen test of the actual Unity input coordinate system.</summary>
    public sealed class HitTestScreen : MonoBehaviour
    {
        public const double MarkerLifetimeSeconds = 30;
        public static string ReturnScene { get; set; } = "MainMenu";
        private sealed class Marker { public Text Text; public double Expires; }
        private readonly Queue<Marker> markers = new Queue<Marker>();
        private WallHitBridge bridge;
        private RectTransform markerLayer;
        private Text status;
        private Font font;
        private bool leaving;

        private void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // A real camera plus a stretched opaque UI background means no other scene/background is exposed.
            var cam = new GameObject("Test camera", typeof(Camera)).GetComponent<Camera>();
            cam.transform.SetParent(transform, false); cam.transform.localPosition = new Vector3(0, 0, -10);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.025f,.045f,.075f);
            cam.rect = new Rect(0,0,1,1);
            if (EventSystem.current == null)
            {
                var system = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                system.transform.SetParent(transform, false);
                // InputSystemUIInputModule assigns its default actions on enable.
            }
            var root = new GameObject("Hit test canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 800);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var background = new GameObject("Teljes háttér", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(root.transform, false);
            Stretch((RectTransform)background.transform);
            var image = background.GetComponent<Image>();
            image.color = new Color(.025f,.045f,.075f); image.raycastTarget = false;
            markerLayer = (RectTransform)new GameObject("X találatok", typeof(RectTransform)).transform;
            markerLayer.SetParent(root.transform, false); Stretch(markerLayer);
            // A hit anywhere on the test surface, including its edge, remains visible for 30 seconds.
            status = Label(root.transform, "Info", "", 19, Color.white);
            Anchor(status.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(14,-12), new Vector2(710,62));
            status.alignment = TextAnchor.UpperLeft;
            var back = new GameObject("Vissza", typeof(RectTransform), typeof(Image), typeof(Button));
            back.transform.SetParent(root.transform, false);
            Anchor((RectTransform)back.transform, Vector2.one, Vector2.one, new Vector2(-12,-12), new Vector2(170,52));
            back.GetComponent<Image>().color = new Color(.12f,.33f,.52f);
            back.GetComponent<Button>().onClick.AddListener(Back);
            var backLabel = Label(back.transform, "Label", "← Vissza", 24, Color.white);
            Stretch(backLabel.rectTransform);
            markerLayer.SetAsLastSibling();
            bridge = gameObject.AddComponent<WallHitBridge>();
            bridge.GameplayHit += Mark;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
        private static void Anchor(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = position; rt.sizeDelta = size;
        }
        private Text Label(Transform parent, string name, string value, int size, Color color)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>();
            text.font = font; text.fontSize = size; text.text = value;
            text.color = color; text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false; text.fontStyle = FontStyle.Bold;
            return text;
        }

        private void Mark(Vector2 point)
        {
            if (leaving || WallGamesLifecycle.IsStopping || Screen.width <= 0 || Screen.height <= 0) return;
            var normalized = new Vector2(Mathf.Clamp01(point.x / Screen.width), Mathf.Clamp01(point.y / Screen.height));
            var text = Label(markerLayer, "Találat", "X", 35, new Color(1f,.84f,.12f));
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = normalized;
            rect.pivot = new Vector2(.5f,.5f); rect.sizeDelta = new Vector2(50,50);
            rect.anchoredPosition = Vector2.zero;
            // Keep the actual center at the hit coordinate; the glyph may be clipped at extreme edges.
            markers.Enqueue(new Marker { Text = text, Expires = Time.realtimeSinceStartupAsDouble + MarkerLifetimeSeconds });
        }

        private void Pointer(Vector2 position)
        {
            if (bridge != null && !bridge.RouteUI(position, false)) Mark(position);
        }

        private void Update()
        {
            if (leaving) return;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) Pointer(mouse.position.ReadValue());
            var touch = Touchscreen.current;
            if (touch != null)
                foreach (var t in touch.touches)
                    if (t.press.wasPressedThisFrame) Pointer(t.position.ReadValue());
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { Back(); return; }
            double now = Time.realtimeSinceStartupAsDouble;
            while (markers.Count > 0 && markers.Peek().Expires <= now) Destroy(markers.Dequeue().Text.gameObject);
            status.text = $"TESZTKÉPERNYŐ  •  {Screen.width} × {Screen.height} px\nUtolsó 30 másodperc: {markers.Count} találat  •  LiDAR / egér / érintés";
        }

        private void Back()
        {
            if (leaving) return;
            leaving = true;
            WallHitBridge.DiscardPendingHits();
            SceneManager.LoadScene(ReturnScene == "GameSelection" ? "GameSelection" : "MainMenu");
        }

        private void OnDestroy()
        {
            if (bridge != null) bridge.GameplayHit -= Mark;
            markers.Clear();
        }
    }
}
