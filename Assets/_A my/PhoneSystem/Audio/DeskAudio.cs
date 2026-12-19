using System;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;
using Forest.Maps;

namespace Forest.Phone
{
    // ForestOutput silences the system listener. Play desk sounds on the operator's
    // selected WinMM output, without opening a microphone or sending anything to VR.
    internal sealed class DeskAudio : IDisposable
    {
        sealed class Request
        {
            public float[] samples;
            public float gain;
            public int device;
        }
        Request next;
        volatile bool stop;
        Thread worker;
        Image last;
        float lastHover;
        float[] hover,click,confirm;
        public float volume;
        public int device;
        public void Point(Image box,bool pressed,bool accent)
        {
            if(pressed)
                Play(accent?confirm:click,.39f);
            else if(box!=last && Time.unscaledTime>lastHover+.15f)
            {
                lastHover=Time.unscaledTime;
                Play(hover,.12f);
            }
            last=box;
        }
        public DeskAudio(SceneryCatalog c)
        {
            if(!c) return;
            hover=Samples(c.hover);
            click=Samples(c.click);
            confirm=Samples(c.confirm);
        }
        public void Preview(AudioClip clip,float gain)
        {
            lastHover=Time.unscaledTime+Math.Min(10,clip.length);
            Play(Samples(clip),gain);
        }
        static float[] Samples(AudioClip clip)
        {
            if(!clip || clip.samples<1) return null;
            int n=Math.Min(clip.samples,clip.frequency*10);
            float[] data=new float[n*clip.channels];
            if(!clip.GetData(data,0)) return null;
            float[] pcm=new float[(int)((long)n*48000/clip.frequency)];
            for(int i=0;i<pcm.Length;i++)
                pcm[i]=data[(int)((long)i*clip.frequency/48000)*clip.channels];
            return pcm;
        }
        void Play(float[] pcm,float gain)
        {
            if(pcm==null || device<0 || volume<=0 || stop || Application.isBatchMode)return;
            Interlocked.Exchange(ref next,new Request{samples=pcm,device=device,gain=volume*gain});
            if(worker!=null) return;
            worker=new Thread(Pump){Name="Operator effects",IsBackground=true};
            worker.Start();
        }
        void Pump()
        {
            while(!stop)
            {
                var job=Interlocked.Exchange(ref next,null);
                if(job==null){Thread.Sleep(6);continue;}
                try
                {
                    using var output=new WavePort(false,job.device);
                    int at=0;
                    while(!stop && at<job.samples.Length+WavePort.Frames*3)
                    {
                        var pending=Volatile.Read(ref next);
                        if(pending!=null)
                        {
                            if(pending.device!=job.device)break;
                            job=Interlocked.Exchange(ref next,null);
                            at=0;
                        }
                        var dst=output.Ready;
                        if(dst==null){Thread.Sleep(2);continue;}
                        for(int i=0;i<dst.Length;i+=2,at++)
                        {
                            float sample=at<job.samples.Length?job.samples[at]*job.gain:0;
                            dst[i]=dst[i+1]=(short)(32767*Math.Clamp(sample,-1,1));
                        }
                        output.Submit();
                    }
                }
                catch(InvalidOperationException) { /* Device unplugged. Device polling refreshes the list. */ }
            }
        }
        public void Dispose()
        {
            stop=true;
            worker?.Join();
        }
    }
}
