using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using UnityEngine;
using UnityEngine.EventSystems;
using WallGames.Core.Events;

namespace WallGames.Core.Input
{
    // EasyWall host publishes 'hit' with Vector2 normalized top-left display coordinates,
    // or calls SubmitNormalizedHit. Calls must arrive on Unity's main thread.
    public sealed class WallHitBridge : MonoBehaviour
    {
        public event Action<Vector2> GameplayHit;
        private static WallHitBridge _persistentReceiver;
        private static bool _creatingPersistent;
        private static WallHitBridge _sceneReceiver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializePersistentReceiver()
        {
            if (_persistentReceiver != null) return;
            var go = new GameObject("EasyWall Persistent Named Pipe Receiver");
            DontDestroyOnLoad(go);
            _creatingPersistent = true;
            try { _persistentReceiver = go.AddComponent<WallHitBridge>(); }
            finally { _creatingPersistent = false; }
        }
        private readonly List<RaycastResult> _results = new List<RaycastResult>();
        private readonly ConcurrentQueue<Vector2> _pipeHits = new ConcurrentQueue<Vector2>();
        private Thread _pipeThread;
        private volatile bool _pipeRunning;
        private NamedPipeServerStream _activePipe;
        private const string PipeName = "EasyWall.Unity.Hits.v1";
        private void OnEnable()
        {
            Application.runInBackground = true;
            if (!_creatingPersistent && this != _persistentReceiver)
            {
                _sceneReceiver = this;
                return;
            }
            AppEvents.Subscribe("hit", OnHit);
            _pipeRunning = true;
            _pipeThread = new Thread(PipeLoop) { IsBackground = true, Name = "EasyWall Unity hit receiver" };
            _pipeThread.Start();
        }
        private void OnDisable()
        {
            if (this != _persistentReceiver)
            {
                if (_sceneReceiver == this) _sceneReceiver = null;
                return;
            }
            AppEvents.Unsubscribe("hit", OnHit);
            _pipeRunning = false;
            try { _activePipe?.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
        }
        private void Update()
        {
            // Unity API calls and event dispatch must happen on the Unity main thread.
            int limit = 64;
            while (limit-- > 0 && _pipeHits.TryDequeue(out var hit)) SubmitNormalizedHit(hit);
        }
        private void PipeLoop()
        {
            while (_pipeRunning)
            {
                try
                {
                    using (var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte))
                    {
                        _activePipe = pipe;
                        pipe.WaitForConnection();
                        using (var reader = new StreamReader(pipe))
                        {
                            var line = reader.ReadLine();
                            var parts = line?.Split(';');
                            if (parts != null && parts.Length == 2 &&
                                float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) &&
                                float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) &&
                                !float.IsNaN(x) && !float.IsNaN(y) && x >= 0 && x <= 1 && y >= 0 && y <= 1)
                                _pipeHits.Enqueue(new Vector2(x, y));
                        }
                    }
                }
                catch (IOException) { if (_pipeRunning) Thread.Sleep(100); }
                catch (ObjectDisposedException) { if (_pipeRunning) Thread.Sleep(100); }
                catch (Exception ex) { if (_pipeRunning) { Debug.LogWarning("EasyWall pipe: " + ex.Message); Thread.Sleep(250); } }
                finally { _activePipe = null; }
            }
        }
        private void OnHit(AppEventArg arg)
        {
            if(arg.Payload is Vector2 p) SubmitNormalizedHit(p);
            else if(arg.TryGet<float>("x",out var x) && arg.TryGet<float>("y",out var y)) SubmitNormalizedHit(new Vector2(x,y));
        }
        public static Vector2 DisplayPoint(Vector2 normalized) => new Vector2(normalized.x*Screen.width,(1-normalized.y)*Screen.height);
        public void SubmitNormalizedHit(Vector2 normalized)
        {
            if(normalized.x<0 || normalized.x>1 || normalized.y<0 || normalized.y>1) return;
            var position=DisplayPoint(normalized);
            var target = this == _persistentReceiver && _sceneReceiver != null ? _sceneReceiver : this;
            if (target.RouteUI(position,true)) return;
            target.GameplayHit?.Invoke(position);
        }
        public bool RouteUI(Vector2 position, bool dispatch)
        {
            var system=EventSystem.current; if(system==null) return false;
            var data=new PointerEventData(system) { position=position, button=PointerEventData.InputButton.Left };
            _results.Clear(); system.RaycastAll(data,_results);
            foreach(var hit in _results)
            {
                if(!(hit.module is UnityEngine.UI.GraphicRaycaster)) continue;
                if(dispatch)
                {
                    data.pointerPressRaycast=hit; data.pointerCurrentRaycast=hit;
                    ExecuteEvents.ExecuteHierarchy(hit.gameObject,data,ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.ExecuteHierarchy(hit.gameObject,data,ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.ExecuteHierarchy(hit.gameObject,data,ExecuteEvents.pointerClickHandler);
                }
                return true;
            }
            return false;
        }
    }
}
