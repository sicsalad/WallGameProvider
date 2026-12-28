using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WallGames.Core.Input;
using WallGames.Core.Results;

namespace WallGames.Games.BalloonPop3D
{
    public enum BalloonRoundState { Menu, Playing, Paused, Results }
    public sealed class BalloonPop3DGame : MonoBehaviour
    {
        [Header("Authored 3D scene")]
        [SerializeField] private Camera _camera;
        [SerializeField] private BalloonVisual _prefab;
        [SerializeField] private Transform _poolRoot;
        [SerializeField] private WallHitBridge _wallInput;
        [SerializeField] private ParticleSystem _particles, _fragments;
        [SerializeField] private AudioSource _audio;
        [SerializeField] private AudioClip _popSound, _bombSound;
        [SerializeField] private BalloonPopEffects _effects;
        [SerializeField] private WallGames.Core.Audio.SceneMusic _music;
        [SerializeField] private RectTransform _markerRoot;
        [SerializeField] private UnityEngine.UI.Text _markerPrefab;
        [SerializeField] private int _poolCapacity=96;
        private readonly List<BalloonVisual> _live=new List<BalloonVisual>();
        private readonly Stack<BalloonVisual> _pool=new Stack<BalloonVisual>();
        private readonly List<BalloonVisual> _blast=new List<BalloonVisual>();
        private readonly List<UnityEngine.UI.Text> _markers=new List<UnityEngine.UI.Text>();
        private readonly float[] _markerEnd=new float[64];
        private int _markerIndex, _spawnIndex, _lastSeconds=-1;
        private double _elapsed;
        private bool _leaving;
        private float _rate;
        private BalloonSequence _sequence;
        private UnityEngine.InputSystem.InputAction _click, _pause, _exit;
        public BalloonTeamAdapter Team { get; private set; }
        public BalloonPreferences Settings { get; private set; }
        public List<BalloonPlayer> Players { get; private set; }=new List<BalloonPlayer>();
        public BalloonRoundState State { get; private set; }
        public int SharedPoints { get; private set; }
        public int SharedHits { get; private set; }
        public int SpawnCount => _spawnIndex;
        public double Elapsed => _elapsed;
        public float Remaining => Mathf.Max(0,Settings.duration-(float)_elapsed);
        public IReadOnlyList<BalloonVisual> Live => _live;
        public event Action Changed;
        private void Awake()
        {
            _camera.rect = new Rect(0, 0, 1, 1);
            Team=new BalloonTeamAdapter(); Settings=Team.Load();
            for(int i=0;i<_poolCapacity;i++) { var balloon=Instantiate(_prefab,_poolRoot); balloon.gameObject.SetActive(false); _pool.Push(balloon); }
            for(int i=0;i<64;i++) { var marker=Instantiate(_markerPrefab,_markerRoot); marker.gameObject.SetActive(false); _markers.Add(marker); }
            _markerPrefab.gameObject.SetActive(false);
            _click=new UnityEngine.InputSystem.InputAction("Balloon click",UnityEngine.InputSystem.InputActionType.Button,"<Mouse>/leftButton");
            _pause=new UnityEngine.InputSystem.InputAction("Pause",UnityEngine.InputSystem.InputActionType.Button,"<Keyboard>/space");
            _exit=new UnityEngine.InputSystem.InputAction("Exit",UnityEngine.InputSystem.InputActionType.Button,"<Keyboard>/escape");
            _click.performed+=OnClick; _pause.performed+=OnPause; _exit.performed+=OnExit;
        }
        private void OnEnable()
        {
            if(_click==null) return;
            _click.Enable(); _pause.Enable(); _exit.Enable();
            UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Enable();
            UnityEngine.InputSystem.EnhancedTouch.Touch.onFingerDown+=OnFinger;
            _wallInput.GameplayHit+=ProcessHit;
        }
        private void OnDisable()
        {
            if(_click==null) return;
            _click.Disable(); _pause.Disable(); _exit.Disable();
            UnityEngine.InputSystem.EnhancedTouch.Touch.onFingerDown-=OnFinger;
            UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Disable();
            _wallInput.GameplayHit-=ProcessHit;
        }
        private void OnDestroy() { _click?.Dispose(); _pause?.Dispose(); _exit?.Dispose(); }
        private void OnClick(UnityEngine.InputSystem.InputAction.CallbackContext _) { if(UnityEngine.InputSystem.Mouse.current!=null) PointerHit(UnityEngine.InputSystem.Mouse.current.position.ReadValue()); }
        private void OnFinger(UnityEngine.InputSystem.EnhancedTouch.Finger finger) { PointerHit(finger.currentTouch.screenPosition); }
        private void OnPause(UnityEngine.InputSystem.InputAction.CallbackContext _) { TogglePause(); }
        private void OnExit(UnityEngine.InputSystem.InputAction.CallbackContext _) { ExitToMainMenu(); }
        private void PointerHit(Vector2 point) { if(!_leaving && !_wallInput.RouteUI(point,false)) ProcessHit(point); }
        public string StartRound()
        {
            var active=Settings.players.FindAll(p=>p.active);
            string error=BalloonSequence.Validate(active,Settings.cooperative); if(error.Length>0) return error;
            Team.Save(Settings); ClearBalloons(); Players=active;
            foreach(var player in Players) { player.points=0; player.hits=0; }
            SharedHits=0; SharedPoints=0; _elapsed=0; _spawnIndex=0; _lastSeconds=-1;
            _sequence=new BalloonSequence(); _rate=BalloonSequence.Rate(Settings.duration,Players.Count,Settings.cooperative);
            _particles.Clear(); _fragments.Clear();_effects.Clear();_music.SetPaused(false);_audio.Stop(); State=BalloonRoundState.Playing; Changed?.Invoke(); return "";
        }
        public void TogglePause()
        {
            if(State!=BalloonRoundState.Playing && State!=BalloonRoundState.Paused) return;
            State=State==BalloonRoundState.Playing ? BalloonRoundState.Paused : BalloonRoundState.Playing;
            if(State==BalloonRoundState.Paused) { _particles.Pause(); _fragments.Pause(); _audio.Pause(); }
            else { _particles.Play(); _fragments.Play(); _audio.UnPause(); }
            _effects.SetPaused(State==BalloonRoundState.Paused);_music.SetPaused(State==BalloonRoundState.Paused);
            Changed?.Invoke();
        }
        public void ApplyTeam(BalloonPreferences preferences) { if(State!=BalloonRoundState.Menu) return; Settings=preferences; Changed?.Invoke(); }
        public void ReturnToSetup() { Team.Save(Settings); Setup(); }
        public void Setup() { ClearBalloons(); ClearMarkers();_effects.Clear();_music.SetPaused(false);_audio.Stop(); State=BalloonRoundState.Menu; Changed?.Invoke(); }
        private void ClearMarkers() { foreach(var marker in _markers) marker.gameObject.SetActive(false); }
        public void ExitToMainMenu()
        {
            if (_leaving) return;
            _leaving = true;
            State = BalloonRoundState.Menu;
            Team.Save(Settings);
            ClearBalloons(); ClearMarkers(); _effects.Clear(); _audio.Stop();
            // Drop old game hits but keep the application-wide pipe connection alive.
            WallHitBridge.DiscardPendingHits();
            SceneManager.LoadScene("MainMenu");
        }
        private void Update()
        {
            // Full viewport: the logical balloon positions map to all physical pixels, irrespective of aspect ratio.
            for(int i=0;i<_markers.Count;i++) if(_markers[i].gameObject.activeSelf) { float left=_markerEnd[i]-Time.unscaledTime; if(left<=0) _markers[i].gameObject.SetActive(false); else _markers[i].color=new Color(1, .9f, .04f,Mathf.Min(1,left/.4f)); }
            if(State==BalloonRoundState.Playing) Advance(Time.deltaTime);
        }
        public void Advance(float dt)
        {
            if(State!=BalloonRoundState.Playing || dt<=0) return;
            double previous=_elapsed; _elapsed=Math.Min(Settings.duration,_elapsed+dt);
            // Schedule each spawn at its exact cadence, including the final complete color cycle.
            int target=Mathf.FloorToInt((float)(_elapsed*_rate+0.0001));
            while(_spawnIndex<target)
            {
                double at=(_spawnIndex+1)/(double)_rate;
                Spawn(_sequence.Next(Players,Settings),Mathf.Max(0,(float)(_elapsed-at)));
                _spawnIndex++;
            }
            float step=(float)(_elapsed-previous);
            for(int i=_live.Count-1;i>=0;i--)
            {
                var b=_live[i];
                if(b.IsPopping) { if(b.AdvancePop(step))Rupture(b);continue; }
                // New spawns were already aged to the current frame.
                float born=(b.Data.index+1)/_rate;
                b.Pose(_camera,(float)_elapsed,born>previous ? 0 : step);
                if(b.Escaped) Recycle(b);
            }
            int seconds=Mathf.CeilToInt(Remaining); if(seconds!=_lastSeconds) { _lastSeconds=seconds; Changed?.Invoke(); }
            if(_elapsed>=Settings.duration) Finish();
        }
        public BalloonVisual Spawn(BalloonSpawn data,float age=0)
        {
            if(_pool.Count==0) { Debug.LogError("Balloon pool exhausted"); return null; }
            var balloon=_pool.Pop(); balloon.Configure(data,Settings.shape/100f); balloon.Pose(_camera,(float)_elapsed,age); _live.Add(balloon); return balloon;
        }
        public void ProcessHit(Vector2 screenPoint)
        {
            if(_leaving) return;
            if(Settings.clickTest) Mark(screenPoint);
            if(State!=BalloonRoundState.Playing || !_camera.pixelRect.Contains(screenPoint)) return;
            Physics.SyncTransforms();
            // Only the balloon layer participates; background props never block a hit.
            if(Physics.Raycast(_camera.ScreenPointToRay(screenPoint),out var hit,100,1<<2,QueryTriggerInteraction.Collide))
            {
                var balloon=hit.collider.GetComponentInParent<BalloonVisual>();
                if(balloon!=null && _live.Contains(balloon)) Pop(balloon);
            }
        }
        private void Mark(Vector2 point)
        {
            int i=_markerIndex++%_markers.Count;
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle(_markerRoot,point,null,out var local))
            { _markers[i].rectTransform.anchoredPosition=local; _markers[i].color=new Color(1,.9f,.04f); _markers[i].gameObject.SetActive(true); _markerEnd[i]=Time.unscaledTime+1.7f; }
        }
        public void Pop(BalloonVisual balloon)
        {
            if(State!=BalloonRoundState.Playing || !_live.Contains(balloon) || balloon.IsPopping) return;
            Claim(balloon,0);
            Changed?.Invoke();
        }
        // Each bomb propagates its shockwave when it actually ruptures.
        // Nearby bombs then rupture in turn, allowing a chain reaction.
        private void TriggerBombShockwave(BalloonVisual bomb)
        {
            const float radius=240f;
            _blast.Clear();
            foreach(var other in _live)
            {
                if(other==bomb || other.IsPopping) continue;
                if(Vector2.Distance(other.LogicalCenter,bomb.LogicalCenter)<=radius)
                    _blast.Add(other);
            }
            foreach(var other in _blast)
            {
                float distance=Vector2.Distance(other.LogicalCenter,bomb.LogicalCenter);
                float travel=distance/radius*BalloonPopEffects.ShockwaveTravelSeconds;
                float delay=Mathf.Max(0,travel-other.TensionSeconds);
                Claim(other,delay);
            }
            if(_blast.Count>0) Changed?.Invoke();
        }
        private void Claim(BalloonVisual balloon,float delay)
        {
            if(balloon.IsPopping)return;
            var data=balloon.Data;balloon.BeginPop(delay);
            // Credit the accepted hit immediately so a round ending during the visual tail
            // cannot lose points. Disabled target colliders prevent duplicate hits.
            if(!data.bomb)
            {
                if(Settings.cooperative || Players.Count==1) { SharedPoints+=data.Points; SharedHits++; if(Players.Count==1) { Players[0].points+=data.Points; Players[0].hits++; } }
                else { var owner=Players.Find(p=>p.color==data.color); if(owner!=null) { owner.points+=data.Points; owner.hits++; } }
            }
        }
        private int _soundFrame=-1, _soundsThisFrame;
        private void Rupture(BalloonVisual balloon)
        {
            bool bomb=balloon.Data.bomb;
            if(bomb) TriggerBombShockwave(balloon);
            _effects.Play(balloon.transform.position,balloon.PopDiameter,bomb?new Color(.035f,.04f,.06f):BalloonPalette.Color(balloon.Data.color),bomb,Settings.burst/65f);
            if(_soundFrame!=Time.frameCount){_soundFrame=Time.frameCount;_soundsThisFrame=0;}
            if(bomb || _soundsThisFrame<4){_audio.PlayOneShot(bomb?_bombSound:_popSound,bomb?.55f:.22f);_soundsThisFrame++;}
            Recycle(balloon);
        }
private void Recycle(BalloonVisual balloon) { if(!_live.Remove(balloon)) return; balloon.gameObject.SetActive(false); _pool.Push(balloon); }
        private void ClearBalloons() { for(int i=_live.Count-1;i>=0;i--) Recycle(_live[i]); }
        private void Finish()
        {
            State=BalloonRoundState.Results; ClearBalloons(); ClearMarkers();
            var result=new WallGameResult { gameName="Balloon Pop 3D", teamName=Settings.teamName, durationSeconds=Settings.duration, mode=Settings.cooperative?"Cooperative":Players.Count==1?"Single player":"Competitive", points=SharedPoints,hits=SharedHits };
            var ranked=BalloonSequence.Rank(Players);
            for(int i=0;i<ranked.Count;i++) result.players.Add(new WallGamePlayerResult { name=ranked[i].name,color=ranked[i].color,points=ranked[i].points,hits=ranked[i].hits,placement=Settings.cooperative?1:BalloonSequence.Placement(ranked,i) });
            WallGamesResults.Submit(result); Changed?.Invoke();
        }
    }
}
