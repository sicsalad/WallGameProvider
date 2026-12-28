using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using WallGames.Core.Events;

namespace WallGames.Core.Input
{
    /// <summary>Single application-wide pipe listener; scene-specific main-thread hit consumers.</summary>
    public sealed class WallHitBridge : MonoBehaviour
    {
        private const string PipeName = "EasyWall.Unity.Hits.v1";
        private const int MaxQueuedHits = 128;
        private const int MaxLineLength = 128;
        private const double MaxHitAgeSeconds = .5;
        private static WallHitBridge _persistentReceiver, _sceneReceiver;
        private static bool _creatingPersistent;
        private readonly List<RaycastResult> _results = new List<RaycastResult>();
        private readonly Queue<QueuedHit> _pipeHits = new Queue<QueuedHit>();
        private readonly object _gate = new object();
        private CancellationTokenSource _stop;
        private Task _worker;
        private NamedPipeServerStream _activePipe;
        private int _epoch;
        private bool _persistent, _subscribed;
        public event Action<Vector2> GameplayHit;

        private struct QueuedHit
        {
            public Vector2 Value;
            public long Timestamp;
            public int Epoch;
        }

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

        private void OnEnable()
        {
            Application.runInBackground = true;
            _persistent = _persistent || _creatingPersistent || this == _persistentReceiver;
            if (!_persistent) { _sceneReceiver = this; DiscardPendingHits(); return; }
            if (_stop != null || WallGamesLifecycle.IsStopping) return;
            AppEvents.Subscribe("hit", OnHit);
            SceneManager.activeSceneChanged += SceneChanged;
            _subscribed = true;
            var stop = new CancellationTokenSource();
            _stop = stop;
            _worker = Task.Run(() => PipeLoopAsync(stop));
        }

        private void SceneChanged(Scene previous, Scene next) => DiscardPendingHits();

        public static void DiscardPendingHits()
        {
            var receiver = _persistentReceiver;
            if (receiver == null) return;
            lock (receiver._gate) { receiver._epoch++; receiver._pipeHits.Clear(); }
        }

        public static void Shutdown()
        {
            if (_persistentReceiver != null) _persistentReceiver.StopReceiver();
        }

        private void OnDisable()
        {
            if (!_persistent)
            {
                if (_sceneReceiver == this) { _sceneReceiver = null; DiscardPendingHits(); }
                return;
            }
            StopReceiver();
        }

        private void OnDestroy()
        {
            if (_persistent)
            {
                StopReceiver();
                if (_persistentReceiver == this) _persistentReceiver = null;
            }
            if (_sceneReceiver == this) _sceneReceiver = null;
        }

        private void OnApplicationQuit() { if (_persistent) StopReceiver(); }

        private void StopReceiver()
        {
            if (_subscribed)
            {
                AppEvents.Unsubscribe("hit", OnHit);
                SceneManager.activeSceneChanged -= SceneChanged;
                _subscribed = false;
            }
            CancellationTokenSource stop;
            Task worker;
            NamedPipeServerStream pipe;
            lock (_gate)
            {
                stop = _stop;
                worker = _worker;
                _stop = null; _worker = null;
                if (stop == null) return;
                pipe = _activePipe;
                _activePipe = null;
                _epoch++;
                _pipeHits.Clear();
            }
            // Even Dispose/Cancel can block on some Windows/Mono pipe implementations.
            // Neither is called on Unity's main thread; quitting is bounded to 500 ms.
            var close = Task.Run(() =>
            {
                try { stop.Cancel(); } catch (AggregateException) { }
                try { pipe?.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
            });
            var completion = Task.WhenAll(worker ?? Task.CompletedTask, close);
            try { completion.Wait(500); } catch (AggregateException) { }
            if (completion.IsCompleted) stop.Dispose();
            else _ = completion.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
        }

        private async Task PipeLoopAsync(CancellationTokenSource source)
        {
            var stop = source.Token;
            while (!stop.IsCancellationRequested)
            {
                NamedPipeServerStream pipe = null;
                try
                {
                    pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    int epoch;
                    lock (_gate)
                    {
                        if (stop.IsCancellationRequested || !ReferenceEquals(_stop, source)) return;
                        _activePipe = pipe;
                        epoch = _epoch;
                    }
                    await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                    // Capture the current scene generation after connection, not while idle.
                    lock (_gate) epoch = _epoch;
                    using (var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
                    {
                        readTimeout.CancelAfter(300);
                        var buffer = new byte[MaxLineLength];
                        int length = 0;
                        while (length < buffer.Length)
                        {
                            int read = await pipe.ReadAsync(buffer, length, buffer.Length - length, readTimeout.Token).ConfigureAwait(false);
                            if (read == 0) break;
                            length += read;
                            int newline = Array.IndexOf(buffer, (byte)'\n', 0, length);
                            if (newline >= 0) { length = newline; break; }
                        }
                        if (length > 0 && length < MaxLineLength && TryParseHit(Encoding.UTF8.GetString(buffer, 0, length), out var hit))
                        {
                            lock (_gate)
                            {
                                if (!stop.IsCancellationRequested && ReferenceEquals(_stop, source) && epoch == _epoch)
                                {
                                    if (_pipeHits.Count >= MaxQueuedHits) _pipeHits.Dequeue();
                                    _pipeHits.Enqueue(new QueuedHit { Value = hit, Timestamp = Stopwatch.GetTimestamp(), Epoch = epoch });
                                }
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
                catch (IOException) { if (!stop.IsCancellationRequested) await DelayRetry(stop).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    if (!stop.IsCancellationRequested)
                    {
                        UnityEngine.Debug.LogWarning("EasyWall pipe: " + ex.Message);
                        await DelayRetry(stop).ConfigureAwait(false);
                    }
                }
                finally
                {
                    lock (_gate) if (ReferenceEquals(_activePipe, pipe)) _activePipe = null;
                    try { pipe?.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
                }
            }
        }

        private static async Task DelayRetry(CancellationToken stop)
        {
            try { await Task.Delay(100, stop).ConfigureAwait(false); } catch (OperationCanceledException) { }
        }

        public static bool TryParseHit(string line, out Vector2 hit)
        {
            hit = default;
            var parts = line?.Trim().TrimStart('\uFEFF').Split(';');
            if (parts == null || parts.Length != 2 ||
                !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
                float.IsNaN(x) || float.IsNaN(y) || x < 0 || x > 1 || y < 0 || y > 1) return false;
            hit = new Vector2(x, y);
            return true;
        }

        private void Update()
        {
            if (!_persistent || WallGamesLifecycle.IsStopping) return;
            if (WallDisplayController.Instance != null && WallDisplayController.Instance.IsMoving)
            { DiscardPendingHits(); return; }
            int limit = 64;
            while (limit-- > 0)
            {
                QueuedHit item;
                lock (_gate)
                {
                    if (_pipeHits.Count == 0) break;
                    item = _pipeHits.Dequeue();
                    if (item.Epoch != _epoch) continue;
                }
                if ((Stopwatch.GetTimestamp() - item.Timestamp) / (double)Stopwatch.Frequency <= MaxHitAgeSeconds)
                    SubmitNormalizedHit(item.Value);
                if (WallGamesLifecycle.IsStopping) break;
            }
        }

        private void OnHit(AppEventArg arg)
        {
            if (arg.Payload is Vector2 p) SubmitNormalizedHit(p);
            else if (arg.TryGet<float>("x", out var x) && arg.TryGet<float>("y", out var y)) SubmitNormalizedHit(new Vector2(x, y));
        }

        public static Vector2 DisplayPoint(Vector2 normalized) => DisplayPoint(normalized, Screen.width, Screen.height);
        public static Vector2 DisplayPoint(Vector2 normalized, int width, int height) =>
            new Vector2(Mathf.Clamp(normalized.x * width, 0, Mathf.Max(0, width - 1)),
                Mathf.Clamp((1 - normalized.y) * height, 0, Mathf.Max(0, height - 1)));

        public void SubmitNormalizedHit(Vector2 normalized)
        {
            if (WallGamesLifecycle.IsStopping || float.IsNaN(normalized.x) || float.IsNaN(normalized.y) ||
                normalized.x < 0 || normalized.x > 1 || normalized.y < 0 || normalized.y > 1) return;
            if (WallDisplayController.Instance != null && WallDisplayController.Instance.IsMoving) return;
            var position = DisplayPoint(normalized);
            var target = _persistent && _sceneReceiver != null ? _sceneReceiver : this;
            if (target.RouteUI(position, true)) return;
            target.GameplayHit?.Invoke(position);
        }

        public bool RouteUI(Vector2 position, bool dispatch)
        {
            var system = EventSystem.current;
            if (system == null) return false;
            var data = new PointerEventData(system) { position = position, button = PointerEventData.InputButton.Left };
            _results.Clear(); system.RaycastAll(data, _results);
            foreach (var hit in _results)
            {
                if (!(hit.module is UnityEngine.UI.GraphicRaycaster)) continue;
                if (dispatch)
                {
                    data.pointerPressRaycast = hit; data.pointerCurrentRaycast = hit;
                    ExecuteEvents.ExecuteHierarchy(hit.gameObject, data, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.ExecuteHierarchy(hit.gameObject, data, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.ExecuteHierarchy(hit.gameObject, data, ExecuteEvents.pointerClickHandler);
                }
                return true;
            }
            return false;
        }
    }
}
