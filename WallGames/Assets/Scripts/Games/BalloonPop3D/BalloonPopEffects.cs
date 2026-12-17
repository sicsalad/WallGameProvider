using UnityEngine;

namespace WallGames.Games.BalloonPop3D
{
    public sealed class BalloonPopEffects : MonoBehaviour
    {
        public const float ShockwaveTravelSeconds=.34f;
        [SerializeField] private Camera _camera;
        [SerializeField] private Mesh _starMesh, _ringMesh, _rubberMesh, _puffMesh;
        [SerializeField] private Material _glowMaterial, _rubberMaterial, _smokeMaterial;
        [SerializeField] private int _capacity=64;
        [SerializeField] private float _shakeAmplitude=.018f;
        private sealed class Effect
        {
            public Transform root, star, ring;
            public Transform[] rubber=new Transform[8], puffs=new Transform[8], streaks=new Transform[3];
            public Material glow, rubberColor, smoke;
            public bool active,bomb;
            public float age,diameter,blastRadius,intensity;
            public Color color;
        }
        private Effect[] _pool;
        private int _cursor;
        private bool _paused;
        private float _shakeTime;
        private Vector3 _cameraBase;
        public int ActiveCount { get; private set; }
        private void Awake()
        {
            _cameraBase=_camera.transform.localPosition;_pool=new Effect[_capacity];
            for(int i=0;i<_pool.Length;i++)
            {
                var e=new Effect();e.root=new GameObject("Pooled Pop Effect "+i).transform;e.root.SetParent(transform,false);
                e.glow=new Material(_glowMaterial);e.rubberColor=new Material(_rubberMaterial);e.smoke=new Material(_smokeMaterial);
                e.star=Part(e.root,"Sharp Burst",_starMesh,e.glow);e.ring=Part(e.root,"Shockwave",_ringMesh,e.glow);
                for(int j=0;j<8;j++){e.rubber[j]=Part(e.root,"Curved Rubber",_rubberMesh,e.rubberColor);e.puffs[j]=Part(e.root,"Smoke Puff",_puffMesh,e.smoke);}
                for(int j=0;j<3;j++)e.streaks[j]=Part(e.root,"Air Streak",_rubberMesh,e.glow);
                e.root.gameObject.SetActive(false);_pool[i]=e;
            }
        }
        private static Transform Part(Transform parent,string name,Mesh mesh,Material material)
        {
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(parent,false);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;return go.transform;
        }
        public void Play(Vector3 position,float diameter,Color color,bool bomb,float burst)
        {
            var e=_pool[_cursor++%_pool.Length];e.active=true;e.bomb=bomb;e.age=0;e.diameter=diameter;e.color=color;e.intensity=burst;
            float depth=Vector3.Dot(position-_camera.transform.position,_camera.transform.forward);
            e.blastRadius=(_camera.orthographic?_camera.orthographicSize*2:2*depth*Mathf.Tan(_camera.fieldOfView*Mathf.Deg2Rad*.5f))*240/800;
            e.root.SetPositionAndRotation(position,_camera.transform.rotation);e.root.gameObject.SetActive(true);
            e.ring.gameObject.SetActive(bomb);foreach(var puff in e.puffs)puff.gameObject.SetActive(bomb);
            foreach(var streak in e.streaks)streak.gameObject.SetActive(true);
            if(bomb)_shakeTime=.18f;
            Draw(e);RefreshCount();
        }
        public void SetPaused(bool paused) { _paused=paused; }
        public void Advance(float dt)
        {
            if(_paused||_pool==null)return;
            _shakeTime=Mathf.Max(0,_shakeTime-dt);
            foreach(var e in _pool)if(e.active)
            {
                e.age+=dt;
                if(e.age>=(e.bomb?.62f:.17f)){e.active=false;e.root.gameObject.SetActive(false);continue;}
                Draw(e);
            }
            RefreshCount();
        }
        private void Update() { Advance(Time.deltaTime); }
        private void LateUpdate()
        {
            if(_paused)return;
            float strength=_shakeTime/.18f;
            _camera.transform.localPosition=_cameraBase+new Vector3(Mathf.Sin(Time.time*137),Mathf.Sin(Time.time*173),0)*(_shakeAmplitude*strength);
        }
        private void Draw(Effect e)
        {
            float life=e.bomb?.62f:.17f,t=e.age/life,scale=e.diameter*e.intensity;
            Color glow=e.bomb?new Color(1,.8f,.25f):Color.white;glow.a=Mathf.Clamp01(1-t);
            e.glow.SetColor("_BaseColor",glow);
            var rubber=e.bomb?new Color(.035f,.04f,.06f):e.color;rubber.a=1-t;e.rubberColor.SetColor("_BaseColor",rubber);
            e.smoke.SetColor("_BaseColor",new Color(.32f,.35f,.42f,(1-t)*.45f));
            e.star.gameObject.SetActive(e.age<(e.bomb?.14f:.065f));e.star.localScale=Vector3.one*scale*(.5f+t*.5f);
            e.ring.localScale=Vector3.one*(e.blastRadius*Mathf.Clamp01(e.age/ShockwaveTravelSeconds));e.ring.gameObject.SetActive(e.bomb&&e.age<.46f);
            for(int j=0;j<8;j++)
            {
                float a=j*Mathf.PI/4+.17f;var dir=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                e.rubber[j].localPosition=dir*scale*(.15f+t*.65f)+Vector3.down*(e.bomb?1.4f:.18f)*t*t;
                e.rubber[j].localScale=new Vector3(scale*.1f,scale*.09f,scale*.07f);
                e.rubber[j].localRotation=Quaternion.Euler(t*180+j*17,t*110,j*45+t*150);
                e.puffs[j].localPosition=dir*e.blastRadius*(.12f+Mathf.Clamp01(e.age/.4f)*.63f);
                e.puffs[j].localScale=Vector3.one*e.diameter*(.2f+t*.75f);
            }
            for(int j=0;j<3;j++){float a=j*Mathf.PI*2/3;var dir=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);e.streaks[j].localPosition=dir*scale*(.25f+t*.7f);e.streaks[j].localScale=new Vector3(scale*.02f,scale*(e.bomb?.07f:.25f),scale*.01f);e.streaks[j].localRotation=Quaternion.Euler(0,0,a*Mathf.Rad2Deg-90);}
        }
        private void RefreshCount(){ ActiveCount=0;foreach(var e in _pool)if(e.active)ActiveCount++; }
        public void Clear()
        {
            if(_pool!=null)foreach(var e in _pool){e.active=false;e.root.gameObject.SetActive(false);}
            ActiveCount=0;_shakeTime=0;_paused=false;if(_camera!=null)_camera.transform.localPosition=_cameraBase;
        }
        private void OnDisable() { Clear(); }
        private void OnDestroy() { if(_pool!=null)foreach(var e in _pool){Destroy(e.glow);Destroy(e.rubberColor);Destroy(e.smoke);} }
    }
}
