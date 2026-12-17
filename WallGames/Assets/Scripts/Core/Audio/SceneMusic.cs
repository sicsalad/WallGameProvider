using UnityEngine;

namespace WallGames.Core.Audio
{
    public sealed class SceneMusic : MonoBehaviour
    {
        [SerializeField] private AudioClip _track;
        [SerializeField] private AudioSource _first, _second;
        [SerializeField, Range(0,1)] private float _volume=.18f;
        [SerializeField] private float _crossfade=.65f, _fadeIn=.8f;
        private AudioSource _current, _next;
        private float _blend=-1, _age;
        public bool Paused { get; private set; }
        public AudioClip Track => _track;
        public bool IsPlaying => _current!=null && _current.isPlaying;
        private void Awake() { _current=_first;_next=_second; }
        private void Start()
        {
            if(_track==null || _first==null || _second==null) { Debug.LogError("SceneMusic needs a track and two audio sources",this);enabled=false;return; }
            _first.clip=_second.clip=_track;_first.loop=_second.loop=false;_first.playOnAwake=_second.playOnAwake=false;
            _first.spatialBlend=_second.spatialBlend=0;_first.volume=_second.volume=0;_first.Play();
        }
        private void Update()
        {
            if(Paused)return;
            float dt=Time.unscaledDeltaTime;_age+=dt;float fade=Mathf.Clamp01(_age/Mathf.Max(.01f,_fadeIn));
            float overlap=Mathf.Min(_crossfade,_track.length*.2f);
            if(_blend<0 && _current.time>=_track.length-overlap) { _next.time=0;_next.volume=0;_next.Play();_blend=0; }
            if(_blend>=0)
            {
                _blend+=dt;float t=Mathf.Clamp01(_blend/Mathf.Max(.01f,overlap));
                _current.volume=_volume*fade*(1-t);_next.volume=_volume*fade*t;
                if(t>=1) { _current.Stop();var old=_current;_current=_next;_next=old;_blend=-1; }
            }
            else { _current.volume=_volume*fade;if(!_current.isPlaying)_current.Play(); }
        }
        public void SetPaused(bool paused)
        {
            if(Paused==paused)return;Paused=paused;
            if(_first==null||_second==null)return;
            if(paused){_first.Pause();_second.Pause();}else{_first.UnPause();_second.UnPause();}
        }
        private void OnDisable() { if(_first!=null)_first.Stop();if(_second!=null)_second.Stop(); }
    }
}
