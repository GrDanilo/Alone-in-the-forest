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
                probe.cullingMask=~((1<<4)|(1<<MapWorld.Helpers)|(1<<30));
                probe.size=Vector3.one*2200;
                probe.farClipPlane=900;
                probe.importance=2;
                probe.renderDynamicObjects=true;
            }
            probe.transform.position=position+Vector3.up*.8f;
            refreshAt=Time.unscaledTime+.26f;
            enabled=true;
        }
        void Start()
        {
            if(!probe) Refresh(transform.position);
        }
        void Update()
        {
            if(!probe || Time.unscaledTime<refreshAt || (capture>=0 && !probe.IsFinishedRendering(capture)))return;
            capture=probe.RenderProbe();
            enabled=false;
        }
    }
}
