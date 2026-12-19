using UnityEngine;
using UnityEngine.Rendering;

namespace Forest.Maps
{
    // One small time-sliced capture shared by the whole lake system. No per-eye render pass.
    public sealed class LakeReflection : MonoBehaviour
    {
        ReflectionProbe probe;
        float refreshAt;
        int capture=-1;
        bool pending;
        public void Refresh(Vector3 position)
        {
            if(!probe)
            {
                var node=new GameObject("Отражение озера");
                node.transform.SetParent(transform,false);
                probe=node.AddComponent<ReflectionProbe>();
                probe.mode=ReflectionProbeMode.Realtime;
                probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
                probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
                probe.resolution=128;
                probe.hdr=false;
                probe.cullingMask=~((1<<4)|(1<<MapWorld.Helpers)|(1<<30));
                probe.size=Vector3.one*2200;
                probe.farClipPlane=900;
                probe.importance=2;
                probe.renderDynamicObjects=true;
            }
            probe.enabled=true;
            probe.transform.position=position+Vector3.up*1.6f;
            refreshAt=Time.unscaledTime+(capture<0?0:.26f);
            pending=true;
            enabled=true;
        }
        void Start()
        {
            if(!probe) Refresh(transform.position);
        }
        void Update()
        {
            if(!probe || !probe.enabled || Time.unscaledTime<refreshAt)return;
            if(capture>=0 && !probe.IsFinishedRendering(capture))return;
            if(pending)
            {
                capture=probe.RenderProbe();
                pending=false;
                return;
            }
            if(probe.realtimeTexture)
            {
                var block=new MaterialPropertyBlock();
                block.SetTexture("_LakeCube",probe.realtimeTexture);
                block.SetFloat("_Captured",1);
                foreach(var r in GetComponentsInChildren<MeshRenderer>())
                    if(r.gameObject.layer==4)r.SetPropertyBlock(block);
            }
            enabled=false;
        }
    }
}
