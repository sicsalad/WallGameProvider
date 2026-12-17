using System;
using System.Collections.Generic;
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
        private readonly List<RaycastResult> _results = new List<RaycastResult>();
        private void OnEnable() { AppEvents.Subscribe("hit",OnHit); }
        private void OnDisable() { AppEvents.Unsubscribe("hit",OnHit); }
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
            if (RouteUI(position,true)) return;
            GameplayHit?.Invoke(position);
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
