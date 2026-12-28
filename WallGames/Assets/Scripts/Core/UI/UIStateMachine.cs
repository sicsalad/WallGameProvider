using System;
using System.Collections.Generic;
using WallGames.Core.Events;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WallGames.Core.UI
{
    [Serializable]
    public sealed class UIStateMachineConfig
    {
        public string initialState;
        public UIStateDefinition[] states;
    }

    [Serializable]
    public sealed class UIStateDefinition
    {
        public string id;
        public string[] nextStates;
        public string onEnterEvent;
        public string onExitEvent;
        public UIStateElementRule[] elements;
    }

    [Serializable]
    public sealed class UIStateElementRule
    {
        public string elementId;
        public bool setActive;
        public bool active;
        public bool setVisible;
        public bool visible;
        public bool setInteractable;
        public bool interactable;
    }

    public class UIStateMachine : MonoBehaviour
    {
        [SerializeField] private UIHandler uiHandler;
        [SerializeField] private TextAsset configAsset;

        private readonly Dictionary<string, UIStateDefinition> _states = new Dictionary<string, UIStateDefinition>(StringComparer.OrdinalIgnoreCase);
        private string _currentState = string.Empty;
        private string _returnScene = string.Empty;
        private static string _previousScene = string.Empty;
        private Action<AppEventArg> _scenePreviousOrQuitHandler;
        private Action<AppEventArg> _sceneReturnHandler;

        public string CurrentState => _currentState;

        private void Awake()
        {
            if (uiHandler == null)
                uiHandler = FindFirstObjectByType<UIHandler>();

            if (configAsset == null)
                configAsset = Resources.Load<TextAsset>("CityTrack/ui/ar-ui-states");

            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;

            LoadConfig();
        }

        private void OnEnable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;

            _scenePreviousOrQuitHandler = _ => GoToPreviousSceneOrQuit();
            _sceneReturnHandler = _ => ReturnToSavedScene();

            AppEvents.Subscribe("ui.scene.previous-or-quit", _scenePreviousOrQuitHandler);
            AppEvents.Subscribe("ui.scene.load-temporary", OnLoadTemporaryScene);
            AppEvents.Subscribe("ui.scene.return", _sceneReturnHandler);
            AppEvents.Subscribe("ui.state.transition", OnExternalTransitionRequest);
        }

        private void OnDisable()
        {
            if (_scenePreviousOrQuitHandler != null)
                AppEvents.Unsubscribe("ui.scene.previous-or-quit", _scenePreviousOrQuitHandler);
            AppEvents.Unsubscribe("ui.scene.load-temporary", OnLoadTemporaryScene);
            if (_sceneReturnHandler != null)
                AppEvents.Unsubscribe("ui.scene.return", _sceneReturnHandler);
            AppEvents.Unsubscribe("ui.state.transition", OnExternalTransitionRequest);

            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        }

        private void Start()
        {
            if (_states.Count == 0)
                return;

            if (string.IsNullOrWhiteSpace(_currentState))
            {
                var initial = ResolveInitialState();
                if (!string.IsNullOrWhiteSpace(initial))
                    ForceState(initial);
            }
        }

        public bool TryTransition(string nextState)
        {
            if (string.IsNullOrWhiteSpace(nextState) || !_states.TryGetValue(nextState, out _))
                return false;

            if (string.IsNullOrWhiteSpace(_currentState))
            {
                ForceState(nextState);
                return true;
            }

            if (!_states.TryGetValue(_currentState, out var currentDef) || currentDef == null)
                return false;

            if (currentDef.nextStates != null)
            {
                foreach (var allowed in currentDef.nextStates)
                {
                    if (string.Equals(allowed, nextState, StringComparison.OrdinalIgnoreCase))
                    {
                        ForceState(nextState);
                        return true;
                    }
                }
            }

            return false;
        }

        public void ForceState(string stateId)
        {
            if (string.IsNullOrWhiteSpace(stateId))
                return;

            if (!_states.TryGetValue(stateId, out var nextDef) || nextDef == null)
                return;

            if (_states.TryGetValue(_currentState, out var currentDef) && currentDef != null && !string.IsNullOrWhiteSpace(currentDef.onExitEvent))
                AppEvents.Publish(currentDef.onExitEvent, new AppEventArg().Add("state", _currentState));

            _currentState = stateId;
            ApplyState(nextDef);

            AppEvents.Publish("ui.state.changed", new AppEventArg().Add("state", _currentState));
            if (!string.IsNullOrWhiteSpace(nextDef.onEnterEvent))
                AppEvents.Publish(nextDef.onEnterEvent, new AppEventArg().Add("state", _currentState));
        }

        public void GoToPreviousSceneOrQuit()
        {
            if (!string.IsNullOrWhiteSpace(_previousScene) && Application.CanStreamedLevelBeLoaded(_previousScene))
            {
                SceneManager.LoadScene(_previousScene);
                return;
            }

            global::WallGames.Core.WallGamesLifecycle.Quit();
        }

        public void LoadTemporaryScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
                return;

            _returnScene = SceneManager.GetActiveScene().name;
            SceneManager.LoadScene(sceneName);
        }

        public void ReturnToSavedScene()
        {
            if (string.IsNullOrWhiteSpace(_returnScene) || !Application.CanStreamedLevelBeLoaded(_returnScene))
                return;

            var scene = _returnScene;
            _returnScene = string.Empty;
            SceneManager.LoadScene(scene);
        }

        private void ApplyState(UIStateDefinition state)
        {
            if (state?.elements == null || uiHandler == null)
                return;

            foreach (var rule in state.elements)
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.elementId))
                    continue;

                if (rule.setActive)
                    uiHandler.SetVisible(rule.elementId, rule.active);

                if (rule.setVisible)
                    SetGraphicVisibility(rule.elementId, rule.visible);

                if (rule.setInteractable)
                    uiHandler.SetInteractable(rule.elementId, rule.interactable);
            }
        }

        private void SetGraphicVisibility(string elementId, bool visible)
        {
            var go = uiHandler != null ? uiHandler.GetElement(elementId) : null;
            if (go == null)
                return;

            var graphic = go.GetComponent<Graphic>() ?? go.GetComponentInChildren<Graphic>(true);
            if (graphic != null)
                graphic.enabled = visible;

            var canvasGroup = go.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
                canvasGroup = go.AddComponent<CanvasGroup>();

            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.blocksRaycasts = visible;
            canvasGroup.interactable = visible;
        }

        private void LoadConfig()
        {
            _states.Clear();

            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
                return;

            UIStateMachineConfig parsed;
            try
            {
                parsed = JsonUtility.FromJson<UIStateMachineConfig>(configAsset.text);
            }
            catch (Exception)
            {
                parsed = null;
            }

            if (parsed?.states == null)
                return;

            foreach (var state in parsed.states)
            {
                if (state == null || string.IsNullOrWhiteSpace(state.id))
                    continue;

                _states[state.id] = state;
            }

            _currentState = string.Empty;
            if (!string.IsNullOrWhiteSpace(parsed.initialState) && _states.ContainsKey(parsed.initialState))
                _currentState = parsed.initialState;
        }

        private string ResolveInitialState()
        {
            foreach (var kv in _states)
                return kv.Key;

            return string.Empty;
        }

        private void OnExternalTransitionRequest(AppEventArg arg)
        {
            if (arg != null && arg.TryGet<string>("state", out var state))
                TryTransition(state);
        }

        private void OnLoadTemporaryScene(AppEventArg arg)
        {
            if (arg != null && arg.TryGet<string>("sceneName", out var scene))
                LoadTemporaryScene(scene);
        }

        private static void OnActiveSceneChanged(Scene previous, Scene next)
        {
            _previousScene = previous.name;
        }
    }
}
