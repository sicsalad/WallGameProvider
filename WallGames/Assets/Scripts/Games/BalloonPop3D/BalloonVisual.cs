using UnityEngine;

namespace WallGames.Games.BalloonPop3D
{
    public sealed class BalloonVisual : MonoBehaviour
    {
        [SerializeField] private Transform _body;
        [SerializeField] private MeshRenderer _renderer;
        [SerializeField] private Transform _knot;
        [SerializeField] private LineRenderer _string;
        [SerializeField] private GameObject[] _mascots;
        [SerializeField] private GameObject _bombMark;
        private readonly Vector3[] _stringPoints = new Vector3[9];
        public BalloonSpawn Data { get; private set; }
        public Vector2 LogicalCenter { get; private set; }
        private float _y, _shape;
        [SerializeField] private Material[] _paletteMaterials;
        [SerializeField] private Material _bombMaterial;
        [SerializeField] private Material _flashMaterial, _bombFlashMaterial;
        private Collider[] _colliders;
        private float _popAge, _popDiameter;
        public const float RegularTensionSeconds=.035f, BombTensionSeconds=.18f;
        public bool IsPopping { get; private set; }
        public float PopDiameter => _popDiameter;
        public float TensionSeconds=> Data.bomb?BombTensionSeconds:RegularTensionSeconds;
        public void BeginPop(float delay=0)
        {
            if(IsPopping)return;
            IsPopping=true;_popAge=-Mathf.Max(0,delay);_popDiameter=transform.localScale.x;
            foreach(var collider in _colliders)collider.enabled=false;
            AdvancePop(0);
        }
        public bool AdvancePop(float dt)
        {
            _popAge+=dt;if(_popAge<0)return false;
            float t=Mathf.Clamp01(_popAge/TensionSeconds);
            transform.localScale=Vector3.one*_popDiameter*(Data.bomb?1+.3f*Mathf.Abs(Mathf.Sin(t*Mathf.PI*3)):Mathf.Lerp(1.2f,1.15f,t));
            _renderer.sharedMaterial=Data.bomb ? ((int)(t*8)%2==0?_bombFlashMaterial:_bombMaterial) : _flashMaterial;
            if(Data.bomb)_body.localPosition=new Vector3(Mathf.Sin(t*67),Mathf.Sin(t*91),0)*.025f;
            return _popAge>=TensionSeconds;
        }
        public void Configure(BalloonSpawn data, float shape)
        {
            if(_colliders==null)_colliders=GetComponentsInChildren<Collider>(true);
            foreach(var collider in _colliders)collider.enabled=true;
            IsPopping=false;_popAge=0;_body.localPosition=Vector3.zero;
            Data=data; _y=870; _shape=shape;
            _renderer.sharedMaterial=data.bomb ? _bombMaterial : _paletteMaterials[Mathf.Clamp(data.color,0,99)];
            for(int i=0;i<_mascots.Length;i++) _mascots[i].SetActive(i==data.mascot);
            _bombMark.SetActive(data.bomb);
            gameObject.SetActive(true);
        }
        public void Pose(Camera camera, float elapsed, float dt)
        {
            if(IsPopping)return;
            _y-=Data.speed*dt;
            float x=Data.x+Mathf.Sin(elapsed*1.6f+Data.phase)*9;
            // Keep even 500% balloons centered within the reachable width.
            float half=Mathf.Min(580,Data.radius*1.22f*1.6f/Mathf.Max(.1f,camera.aspect));
            x=Mathf.Clamp(x,half+8,1280-half-8);
            LogicalCenter=new Vector2(x,_y);
            float depth=Data.depth-camera.transform.position.z;
            transform.position=camera.ViewportToWorldPoint(new Vector3(x/1280,1-_y/800,depth));
            float units=camera.orthographic ? camera.orthographicSize*2/800 : 2*depth*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)/800;
            float diameter=Data.radius*2*units;
            transform.localScale=Vector3.one*diameter;
            _body.localScale=new Vector3(1,_shape*1.22f,1);
            _body.localRotation=Quaternion.Euler(Mathf.Sin(elapsed*.55f+Data.phase)*12,elapsed*9+Data.phase*57,Mathf.Sin(elapsed*.8f+Data.phase)*8);
            _knot.localPosition=new Vector3(0,-_shape*.61f,0);
            _string.positionCount=_stringPoints.Length;
            for(int i=0;i<_stringPoints.Length;i++) { float t=i/8f; _stringPoints[i]=new Vector3(Mathf.Sin(elapsed*2.2f+Data.phase+t*4)*.065f*t,-_shape*.61f-t*.85f,.025f*Mathf.Sin(t*4+elapsed)); }
            _string.SetPositions(_stringPoints);
            if(Data.mascot>=0) { var m=_mascots[Data.mascot].transform; m.localPosition=new Vector3(Mathf.Sin(elapsed+Data.phase)*.025f,-.11f,-.46f); m.localRotation=Quaternion.Euler(0,Mathf.Sin(elapsed*.5f+Data.phase)*12,Mathf.Sin(elapsed*1.5f+Data.phase)*5); }
        }
        public bool Escaped => _y < -Data.radius*1.6f-100;
    }
}
