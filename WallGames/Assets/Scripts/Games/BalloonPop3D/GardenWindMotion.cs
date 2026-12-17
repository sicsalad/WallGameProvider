using UnityEngine;

namespace WallGames.Games.BalloonPop3D
{
    public sealed class GardenWindMotion : MonoBehaviour
    {
        [SerializeField] private Transform[] _trees, _clouds, _birds;
        [SerializeField] private BalloonPop3DGame _game;
        private Quaternion[] _rotations;
        private Vector3[] _cloudPositions, _birdPositions;
        private float _time;
        private void Awake()
        {
            _rotations=new Quaternion[_trees.Length]; for(int i=0;i<_trees.Length;i++) _rotations[i]=_trees[i].localRotation;
            _cloudPositions=new Vector3[_clouds.Length]; for(int i=0;i<_clouds.Length;i++) _cloudPositions[i]=_clouds[i].localPosition;
            _birdPositions=new Vector3[_birds.Length]; for(int i=0;i<_birds.Length;i++) _birdPositions[i]=_birds[i].localPosition;
        }
        private void Update()
        {
            if(_game!=null && _game.State==BalloonRoundState.Paused) return;
            _time+=Time.deltaTime;
            for(int i=0;i<_trees.Length;i++) _trees[i].localRotation=_rotations[i]*Quaternion.Euler(0,0,Mathf.Sin(_time*.7f+i)*1.8f);
            for(int i=0;i<_clouds.Length;i++) _clouds[i].localPosition=_cloudPositions[i]+new Vector3(Mathf.Sin(_time*.035f+i)*1.5f,Mathf.Sin(_time*.12f+i)*.08f,0);
            for(int i=0;i<_birds.Length;i++) { _birds[i].localPosition=_birdPositions[i]+new Vector3(Mathf.Sin(_time*.12f+i)*3,Mathf.Sin(_time*.9f+i)*.22f,0); _birds[i].localRotation=Quaternion.Euler(0,0,Mathf.Sin(_time*2+i)*8); }
        }
    }
}
