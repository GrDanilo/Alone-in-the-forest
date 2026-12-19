using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using Unity.XR.CoreUtils;
using Forest.Phone;

namespace Forest.Maps
{
    public sealed class Training : MonoBehaviour
    {
        internal static MapWorld pending;
        internal static MapData resume;
        internal static bool dirty;
        MapWorld world;
        XROrigin origin;
        bool leaving;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() { pending=null; resume=null; }

        internal static void Enter(Scene scene)
        {
            var w=pending;
            pending=null;
            if(!w) { SceneManager.LoadSceneAsync("Menu"); return; }
            SceneManager.MoveGameObjectToScene(w.gameObject,scene);
            w.gameObject.SetActive(true);
            var controller=w.gameObject.AddComponent<Training>();
            controller.world=w;
            w.Lighting(scene.GetRootGameObjects().Select(r=>r.GetComponent<Light>()).First(l=>l && l.type==LightType.Directional));
            w.SyncItems(true);
            var starts=w.starts;
            var point=starts[Random.Range(0,starts.Length)];
            var position=new Vector3(point.x,0,point.z);
            position.y=w.terrain.SampleHeight(position)+.12f;
            var rig=Instantiate(w.catalog.rig,position,point.Rotation);
            rig.SetActive(true);
            controller.origin=rig.GetComponentInChildren<XROrigin>();
            var origin=controller.origin;
            if(origin)
            {
                origin.MatchOriginUpCameraForward(Vector3.up,point.Rotation*Vector3.forward);
                origin.MoveCameraToWorldLocation(position+Vector3.up*origin.CameraInOriginSpaceHeight);
            }
            Physics.SyncTransforms();
            var console=Instantiate(Resources.Load<OperatorConsole>("OperatorConsole"));
            console.initialCharge=w.map.phoneCharge;
            console.initialMinute=w.map.phoneMinute;
            console.map=w.Own(w.map.chart.Texture());
        }

        void LateUpdate()
        {
            if(leaving || !origin) return;
            Vector3 p=origin.Camera.transform.position;
            if(p.x<0 || p.z<0 || p.x>world.map.width || p.z>world.map.length)
            {
                leaving=true;
                SceneManager.LoadScene("DeathScene");
                return;
            }
            float floor=world.terrain.SampleHeight(p);
            if(origin.transform.position.y<floor-.45f)
                origin.MoveCameraToWorldLocation(new Vector3(p.x,floor+.12f+origin.CameraInOriginSpaceHeight,p.z));
        }
    }

    public sealed class EndReturn : MonoBehaviour
    {
        void Start()
        {
            // Keep the existing world-space result text and the end scene's camera.
            var canvas=GameObject.Find("Canvas");
            if(!canvas) return;
            var window=PanelUI.Rect(canvas.transform,"Итог",0,0,840,384);
            window.SetAsFirstSibling();
            window.localScale=Vector3.one*.004f;
            PanelUI.Box(window,Face.Frame,0,0,840,384);
            PanelUI.Box(window,Face.Caption,0,154,840,76);
            PanelUI.Label(window,"Результат тренировки",0,154,772,60,32,Luna.Paper,true,TextAnchor.MiddleLeft);
            PanelUI.Label(window,"F2   /   Esc   /   Enter     В меню",0,-142,780,60,29,Luna.Blue);
        }

        void Update()
        {
            var key=Keyboard.current;
            if(key!=null && (key.f2Key.wasPressedThisFrame || key.escapeKey.wasPressedThisFrame ||
                key.enterKey.wasPressedThisFrame))
            {
                enabled=false;
                SceneManager.LoadSceneAsync("Menu");
            }
        }
    }
}

