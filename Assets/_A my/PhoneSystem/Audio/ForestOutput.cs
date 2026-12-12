using UnityEngine;
using System;

namespace Forest.Phone
{
    // Tap only the listener on the active XR head. Unity's default device stays silent.
    [RequireComponent(typeof(AudioListener))]
    public sealed class ForestOutput : MonoBehaviour
    {
        internal volatile AudioRelay relay;
        int rate=48000, phase;
        void OnEnable() => rate = Math.Max(8000,AudioSettings.outputSampleRate);
        void OnAudioFilterRead(float[] data, int channels)
        {
            var target=relay;
            if(target!=null && target.error==null)
            {
                for(int i=0;i<data.Length;i+=channels)
                {
                    phase+=48000;
                    while(phase>=rate)
                    {
                        phase-=rate;
                        target.forest.PushStereo(data[i],data[i+(channels>1?1:0)]);
                    }
                }
            }
            Array.Clear(data,0,data.Length);
        }
    }
}
