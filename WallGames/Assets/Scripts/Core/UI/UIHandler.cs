using System;
using System.Collections.Generic;
using System.Xml;
using UnityEngine;
using UnityEngine.UI;

namespace WallGames.Core.UI
{
    public class UIHandler : MonoBehaviour
    {
        [Header("HTML Source")]
        [SerializeField] private TextAsset htmlDefinition;
        [SerializeField] private bool buildOnStart = true;
        [SerializeField] private bool clearExistingOnBuild = true;

        [Header("Build Target")]
        [SerializeField] private RectTransform targetRoot;

        [Header("Generated")]
        [SerializeField] private string generatedRootName = "GeneratedHtmlUi";

        private readonly Dictionary<string, GameObject> _elements = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private RectTransform _generatedRoot;
        private bool _rebuildOnOrientationChange;
        private ScreenOrientation _lastOrientation;
        private int _lastScreenWidth;
        private int _lastScreenHeight;

        private void Start()
        {
            if (htmlDefinition == null)
                htmlDefinition = Resources.Load<TextAsset>("WallGames/ui/snail-ui");

            if (buildOnStart)
                RebuildFromHtml(clearExistingOnBuild);

            _lastOrientation = Screen.orientation;
            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;
        }

        private void Update()
        {
            if (!_rebuildOnOrientationChange)
                return;

            var current = Screen.orientation;
            var width = Screen.width;
            var height = Screen.height;
            var isConcreteOrientation =
                current == ScreenOrientation.Portrait ||
                current == ScreenOrientation.PortraitUpsideDown ||
                current == ScreenOrientation.LandscapeLeft ||
                current == ScreenOrientation.LandscapeRight;
            var orientationChanged = current != _lastOrientation && isConcreteOrientation;
            var sizeChanged = width != _lastScreenWidth || height != _lastScreenHeight;

            if (!orientationChanged && !sizeChanged)
                return;

            _lastOrientation = current;
            _lastScreenWidth = width;
            _lastScreenHeight = height;
            RebuildFromHtml(true);
        }

        public void RebuildFromHtml(bool clearOld = true)
        {
            if (htmlDefinition == null || string.IsNullOrWhiteSpace(htmlDefinition.text))
                return;

            var root = ResolveTargetRoot();
            if (root == null)
                return;

            if (clearOld)
                ClearGeneratedUi();

            _elements.Clear();
            _generatedRoot = HtmlUiBuilder.Build(htmlDefinition.text, this, root, generatedRootName);
            ParseUiConfig(htmlDefinition.text);
        }

        public void ChangeHtml(TextAsset newHtml, bool clearOld = true)
        {
            htmlDefinition = newHtml;
            RebuildFromHtml(clearOld);
        }

        public void RegisterElement(string id, GameObject element)
        {
            if (string.IsNullOrWhiteSpace(id) || element == null)
                return;

            _elements[id.Trim()] = element;
        }

        public GameObject GetElement(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            _elements.TryGetValue(id.Trim(), out var element);
            return element;
        }

        public bool IsVisible(string id)
        {
            var element = GetElement(id);
            return element != null && element.activeSelf;
        }

        public void SetVisible(string id, bool isVisible)
        {
            var element = GetElement(id);
            if (element != null)
                element.SetActive(isVisible);
        }

        public void ToggleVisible(string id)
        {
            var element = GetElement(id);
            if (element != null)
                element.SetActive(!element.activeSelf);
        }

        public void SetText(string id, string value)
        {
            var payload = value ?? string.Empty;
            var element = GetElement(id);
            var updated = false;

            if (element != null)
                updated = ApplyTextToElement(element, payload) || updated;

            // Fallback: update all same-name objects in active scenes to avoid hidden duplicate binding issues.
            if (!string.IsNullOrWhiteSpace(id))
            {
                var all = Resources.FindObjectsOfTypeAll<Transform>();
                foreach (var t in all)
                {
                    if (t == null || t.gameObject == null)
                        continue;

                    if (!t.gameObject.scene.IsValid())
                        continue;

                    if (!string.Equals(t.gameObject.name, id.Trim(), StringComparison.Ordinal))
                        continue;

                    updated = ApplyTextToElement(t.gameObject, payload) || updated;
                }
            }

            if (!updated && !string.IsNullOrWhiteSpace(id))
                Debug.LogWarning($"[UIHandler] SetText target not found or has no text component: {id}");
        }

        public void SetInteractable(string id, bool interactable)
        {
            var element = GetElement(id);
            if (element == null)
                return;

            var selectable = element.GetComponent<Selectable>() ?? element.GetComponentInChildren<Selectable>(true);
            if (selectable != null)
                selectable.interactable = interactable;
        }

        public string GetText(string id)
        {
            var element = GetElement(id);
            if (element == null)
                return null;

            var text = element.GetComponent<Text>() ?? element.GetComponentInChildren<Text>(true);
            if (text != null)
                return text.text;

            var tmp = element.GetComponent("TextMeshProUGUI") ?? element.GetComponentInChildren(System.Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro"), true);
            if (tmp != null)
            {
                var prop = tmp.GetType().GetProperty("text");
                if (prop != null)
                    return prop.GetValue(tmp) as string;
            }

            return null;
        }

        private static bool ApplyTextToElement(GameObject element, string payload)
        {
            if (element == null)
                return false;

            var text = element.GetComponent<Text>() ?? element.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.text = payload;
                return true;
            }

            var tmp = ResolveTmpComponent(element);
            if (tmp == null)
                return false;

            var prop = tmp.GetType().GetProperty("text");
            if (prop == null || !prop.CanWrite)
                return false;

            prop.SetValue(tmp, payload);
            return true;
        }

        private static Component ResolveTmpComponent(GameObject go)
        {
            if (go == null)
                return null;

            var tmpType = System.Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
            if (tmpType == null)
                return null;

            return go.GetComponent(tmpType) ?? go.GetComponentInChildren(tmpType, true);
        }

        public void ClearGeneratedUi()
        {
            if (_generatedRoot != null)
            {
                Destroy(_generatedRoot.gameObject);
                _generatedRoot = null;
            }

            _elements.Clear();
        }

        private RectTransform ResolveTargetRoot()
        {
            if (targetRoot != null)
                return targetRoot;

            var canvas = FindFirstObjectByType<Canvas>();
            if (canvas != null)
            {
                targetRoot = canvas.GetComponent<RectTransform>();
                return targetRoot;
            }

            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var generatedCanvas = canvasGo.GetComponent<Canvas>();
            generatedCanvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            targetRoot = canvasGo.GetComponent<RectTransform>();
            return targetRoot;
        }

        private void ParseUiConfig(string html)
        {
            _rebuildOnOrientationChange = false;

            if (string.IsNullOrWhiteSpace(html))
                return;

            try
            {
                var xml = new XmlDocument();
                xml.LoadXml(html);

                var configNode = xml.SelectSingleNode("/ui/config");
                if (configNode?.Attributes == null)
                    return;

                var raw = configNode.Attributes["rebuildOnOrientationChange"]?.Value;
                if (bool.TryParse(raw, out var parsed))
                    _rebuildOnOrientationChange = parsed;
            }
            catch (Exception)
            {
                _rebuildOnOrientationChange = false;
            }
        }
    }
}
