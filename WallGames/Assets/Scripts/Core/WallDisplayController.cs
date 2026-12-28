using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WallGames.Core
{
    /// <summary>One persistent controller for the real desktop monitor, not a fixed game resolution.</summary>
    public sealed class WallDisplayController : MonoBehaviour
    {
        private const string DisplayKey = "WallGames.Display";
        private const string WindowedKey = "WallGames.MenuWindowed";
        private const string DisplayIndexKey = "WallGames.DisplayIndex";
        private readonly List<DisplayInfo> displays = new List<DisplayInfo>();
        private bool moving, initialized, requireFullScreen;
        private float nextCheck;
        public static WallDisplayController Instance { get; private set; }
        public bool IsMoving => moving;
        public bool FullScreen => Screen.fullScreenMode == FullScreenMode.FullScreenWindow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (Instance != null) return;
            var go = new GameObject("[WallGames display controller]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<WallDisplayController>();
        }

        private void OnEnable() => SceneManager.sceneLoaded += SceneLoaded;
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (Instance == this) Instance = null;
        }

        private static bool IsGame(string scene) => scene == "BalloonPop3D" || scene == "HitTest";
        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            requireFullScreen = IsGame(scene.name);
            if (initialized && requireFullScreen && !moving) ApplyCurrent(true);
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            yield return null;
            initialized = true;
#if UNITY_STANDALONE && !UNITY_EDITOR
            RefreshDisplays();
            if (displays.Count == 0) yield break;
            bool fromEasyWall = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EASYWALL_DISPLAY_WORKAREA"));
            var chosen = FindStartupDisplay();
            requireFullScreen = IsGame(SceneManager.GetActiveScene().name);
            bool full = fromEasyWall || requireFullScreen || PlayerPrefs.GetInt(WindowedKey, 0) == 0;
            yield return Move(chosen, full);
#endif
        }

        private void RefreshDisplays()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            displays.Clear();
            Screen.GetDisplayLayout(displays);
#endif
        }

        private static string Key(DisplayInfo display) =>
            display.name + "|" + display.workArea.x + "|" + display.workArea.y;

        private DisplayInfo FindStartupDisplay()
        {
            var requested = Environment.GetEnvironmentVariable("EASYWALL_DISPLAY_WORKAREA");
            if (!string.IsNullOrEmpty(requested))
            {
                var parts = requested.Split(';');
                if (parts.Length == 4 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y) &&
                    int.TryParse(parts[2], out int w) && int.TryParse(parts[3], out int h))
                {
                    var requestedArea = new RectInt(x, y, w, h);
                    int exact = displays.FindIndex(display => display.workArea.Equals(requestedArea));
                    if (exact >= 0 && displays.FindLastIndex(display => display.workArea.Equals(requestedArea)) == exact)
                        return displays[exact];
                    // Work areas can differ by a few pixels if desktop/DPI state changed.
                    int near = displays.FindIndex(display => display.workArea.Contains(new Vector2Int(x + w / 2, y + h / 2)));
                    if (near >= 0 && displays.FindLastIndex(display => display.workArea.Contains(new Vector2Int(x + w / 2, y + h / 2))) == near)
                        return displays[near];
                    if (int.TryParse(Environment.GetEnvironmentVariable("EASYWALL_DISPLAY_INDEX"), out var requestedIndex) &&
                        requestedIndex >= 0 && requestedIndex < displays.Count) return displays[requestedIndex];
                }
            }
            var saved = PlayerPrefs.GetString(DisplayKey, "");
            int savedIndex = PlayerPrefs.GetInt(DisplayIndexKey, -1);
            if (savedIndex >= 0 && savedIndex < displays.Count && Key(displays[savedIndex]) == saved) return displays[savedIndex];
            foreach (var display in displays) if (Key(display) == saved) return display;
            var current = Screen.mainWindowDisplayInfo;
            foreach (var display in displays) if (display.Equals(current)) return display;
            return displays[0];
        }

        public void NextDisplay()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (moving) return;
            RefreshDisplays();
            if (displays.Count < 2) return;
            var current = Screen.mainWindowDisplayInfo;
            int index = displays.FindIndex(d => d.Equals(current));
            StartCoroutine(Move(displays[(index + 1) % displays.Count], requireFullScreen || FullScreen));
#endif
        }

        public void ToggleMenuWindow()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (moving || requireFullScreen) return;
            bool full = !FullScreen;
            PlayerPrefs.SetInt(WindowedKey, full ? 0 : 1);
            PlayerPrefs.Save();
            ApplyCurrent(full);
#endif
        }

        private void ApplyCurrent(bool full)
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (moving) return;
            RefreshDisplays();
            if (displays.Count == 0) return;
            var current = Screen.mainWindowDisplayInfo;
            var index = displays.FindIndex(d => d.Equals(current));
            StartCoroutine(Move(index >= 0 ? displays[index] : displays[0], full));
#endif
        }

        private IEnumerator Move(DisplayInfo display, bool full)
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            moving = true;
            try
            {
                // FullScreenWindow is borderless desktop fullscreen; never use ExclusiveFullScreen.
                if (full || requireFullScreen)
                {
                    Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
                    yield return null;
                    yield return Screen.MoveMainWindowTo(ref display, Vector2Int.zero);
                    yield return null;
                    var actual = Screen.mainWindowDisplayInfo;
                    Screen.SetResolution(Mathf.Max(1, actual.width), Mathf.Max(1, actual.height), FullScreenMode.FullScreenWindow);
                    yield return null;
                }
                else
                {
                    int w = Mathf.Min(1280, Mathf.Max(1, display.workArea.width - 80));
                    int h = Mathf.Min(800, Mathf.Max(1, display.workArea.height - 100));
                    Screen.SetResolution(w, h, FullScreenMode.Windowed);
                    yield return null;
                    yield return Screen.MoveMainWindowTo(ref display, new Vector2Int(Mathf.Max(0, (display.width - w) / 2), Mathf.Max(0, (display.height - h) / 2)));
                    yield return null;
                }
                var selected = Screen.mainWindowDisplayInfo;
                PlayerPrefs.SetString(DisplayKey, Key(selected));
                RefreshDisplays();
                PlayerPrefs.SetInt(DisplayIndexKey, displays.FindIndex(d => d.Equals(selected)));
                PlayerPrefs.Save();
            }
            finally { moving = false; }
#else
            yield break;
#endif
        }

        private void Update()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (!initialized || moving || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            var display = Screen.mainWindowDisplayInfo;
            // Keep the render buffer native even after a physical desktop/display change.
            if (requireFullScreen && !FullScreen || Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen ||
                FullScreen && display.width > 0 && display.height > 0 &&
                (Screen.width != display.width || Screen.height != display.height))
                ApplyCurrent(true);
#endif
        }

        public string DisplayLabel()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            RefreshDisplays();
            var current = Screen.mainWindowDisplayInfo;
            int index = displays.FindIndex(d => d.Equals(current));
            string name = string.IsNullOrWhiteSpace(current.name) ? "Kijelző" : current.name;
            return $"{Mathf.Max(1,index+1)}/{Mathf.Max(1,displays.Count)} • {name}";
#else
            return "Unity Editor – Game nézet";
#endif
        }

        public string ResolutionLabel()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            var d = Screen.mainWindowDisplayInfo;
            return $"Kijelző: {d.width} × {d.height}  |  Játék: {Screen.width} × {Screen.height}";
#else
            return $"Game nézet: {Screen.width} × {Screen.height}";
#endif
        }
    }
}
